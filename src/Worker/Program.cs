using Azure.AI.Translation.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Azure;
using Application;
using Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDbContext<PryvitDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<IConfiguration>().GetConnectionString("Pryvit")));
builder.Services.AddScoped<IWordRepository, WordRepository>();
builder.Services.AddScoped<ITranslator, AzureTranslator>();
builder.Services.AddScoped<WordProcessor>();

// Credentials default to DefaultAzureCredential: az login locally, the managed identity named by AZURE_CLIENT_ID in Azure.
builder.Services.AddAzureClients(clients =>
{
    clients.AddQueueServiceClient(builder.Configuration.GetSection("Storage"));
    // Entra auth needs the resource's custom subdomain endpoint, not the global one.
    clients.AddClient<TextTranslationClient, TextTranslationClientOptions>((options, credential, _) =>
        new TextTranslationClient(credential, builder.Configuration.GetValue<Uri>("Translator:Endpoint")
            ?? throw new InvalidOperationException("Translator:Endpoint is not configured."), options: options));
});

builder.Services.AddHostedService<Worker.Worker>();

var host = builder.Build();
host.Run();
