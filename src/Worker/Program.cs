using System.ClientModel.Primitives;
using Azure.AI.Translation.Text;
using Azure.Core;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Azure;
using OpenAI;
using OpenAI.Chat;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Application;
using Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWordStore();
builder.Services.AddScoped<ITranslator, AzureTranslator>();
builder.Services.AddSingleton<IAudioStore, BlobAudioStore>();
builder.Services.AddOptions<SpeechOptions>().BindConfiguration("Speech")
    .Validate(o => o.Region != "" && o.ResourceId != "", "Speech:Region and Speech:ResourceId are not configured.");
builder.Services.AddHttpClient<ISpeech, AzureSpeech>();
builder.Services.AddSingleton<ISentenceGenerator, AzureSentenceGenerator>();
builder.Services.AddScoped<WordGenerators>();
builder.Services.AddScoped<WordProcessor>();
builder.Services.AddSingleton<IWordQueue, StorageWordQueue>();
builder.Services.AddScoped<ImportProcessor>();

// az login locally, the managed identity named by AZURE_CLIENT_ID in Azure.
var credential = new DefaultAzureCredential();
builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddAzureClients(clients =>
{
    clients.UseCredential(credential);
    clients.AddQueueServiceClient(builder.Configuration.GetSection("Storage:Queues"));
    clients.AddBlobServiceClient(builder.Configuration.GetSection("Storage:Blobs"));
    // Entra auth needs the resource's custom subdomain endpoint, not the global one.
    clients.AddClient<TextTranslationClient, TextTranslationClientOptions>((options, credential, _) =>
        new TextTranslationClient(credential, builder.Configuration.GetValue<Uri>("Translator:Endpoint")
            ?? throw new InvalidOperationException("Translator:Endpoint is not configured."), options: options));
});

builder.Services.AddSingleton(_ =>
{
    var endpoint = builder.Configuration.GetValue<Uri>("OpenAi:Endpoint")
        ?? throw new InvalidOperationException("OpenAi:Endpoint is not configured.");
    var model = builder.Configuration["OpenAi:SentenceModel"]
        ?? throw new InvalidOperationException("OpenAi:SentenceModel is not configured.");
#pragma warning disable OPENAI001 // The Entra token constructor is marked experimental; the other one needs an API key.
    return new ChatClient(model, new BearerTokenPolicy(credential, "https://cognitiveservices.azure.com/.default"),
        new OpenAIClientOptions { Endpoint = new Uri(endpoint, "openai/v1/") });
#pragma warning restore OPENAI001
});

// Set only in Azure, as in the API.
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    var pollPath = $"/{StorageWordQueue.QueueName}/messages";
    builder.Services.AddOpenTelemetry()
        // Logs and metrics come with the exporter; dependencies need their instrumentation named.
        .UseAzureMonitorExporter(options => options.Credential = credential)
        .WithTracing(tracing => tracing
            // Leaves out the queue poll every few seconds, which would eat the daily log cap.
            .AddHttpClientInstrumentation(http => http.FilterHttpRequestMessage = request =>
                request.Method != HttpMethod.Get || request.RequestUri?.AbsolutePath.EndsWith(pollPath) != true)
            .AddSqlClientInstrumentation());
}

builder.Services.AddHostedService<Worker.Worker>();

var host = builder.Build();
host.Run();
