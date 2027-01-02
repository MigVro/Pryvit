using Azure.AI.Translation.Text;
using Azure.Core;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Azure;
using Application;
using Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// Set only in Azure: local runs, tests and CI send no telemetry.
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    // Ingestion is Entra-only, so the exporter needs a credential: the managed identity named by AZURE_CLIENT_ID.
    builder.Services.AddOpenTelemetry().UseAzureMonitor(options => options.Credential = new DefaultAzureCredential());
}

builder.Services.AddWordStore();
// Storage: connectionString locally (Azurite); in Azure serviceUri, with DefaultAzureCredential using AZURE_CLIENT_ID.
builder.Services.AddAzureClients(clients =>
{
    clients.AddQueueServiceClient(builder.Configuration.GetSection("Storage:Queues"));
    clients.AddBlobServiceClient(builder.Configuration.GetSection("Storage:Blobs"));
    // Only the drill sentences are translated here, so the endpoint is read when first used.
    clients.AddClient<TextTranslationClient, TextTranslationClientOptions>((options, credential, _) =>
        new TextTranslationClient(credential, builder.Configuration.GetValue<Uri>("Translator:Endpoint")
            ?? throw new InvalidOperationException("Translator:Endpoint is not configured."), options: options));
});
builder.Services.AddSingleton<IWordQueue, StorageWordQueue>();
builder.Services.AddSingleton<IAudioStore, BlobAudioStore>();
builder.Services.AddSingleton(TimeProvider.System);
// Only the drill audio speaks, so a local run without these settings still starts.
builder.Services.AddOptions<SpeechOptions>().BindConfiguration("Speech")
    .Validate(o => o.Region != "" && o.ResourceId != "", "Speech:Region and Speech:ResourceId are not configured.");
builder.Services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
builder.Services.AddHttpClient<ISpeech, AzureSpeech>();
builder.Services.AddScoped<ITranslator, AzureTranslator>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = builder.Configuration["Authentication:Authority"];
        options.Audience = builder.Configuration["Authentication:Audience"];
        // Keep claim names as Entra sends them (oid, name) instead of the long SOAP-era URIs.
        options.MapInboundClaims = false;
    });

// Every endpoint needs a user token for this API unless it opts out with AllowAnonymous.
// Both policies are set: [Authorize] uses the default one, endpoints without an attribute the fallback.
// Scope is read per request, not here: configuration added at Build() (like test overrides) isn't there yet.
var requireUserScope = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser()
    .RequireAssertion(context => context.User.FindFirst("scp")?.Value.Split(' ')
        .Contains(builder.Configuration["Authentication:Scope"]) == true)
    .Build();
builder.Services.AddAuthorizationBuilder()
    .SetDefaultPolicy(requireUserScope)
    .SetFallbackPolicy(requireUserScope);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(allowedOrigins)
        .WithHeaders("Authorization", "Content-Type")
        .AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseHttpsRedirection();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();
