using Azure.AI.Translation.Text;
using Azure.Core;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Azure;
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
builder.Services.AddScoped<WordProcessor>();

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
