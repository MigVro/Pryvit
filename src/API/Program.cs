using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Azure;
using Application;
using Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// The (services, options) overload reads the connection string when the context is first created, so test overrides apply.
builder.Services.AddDbContext<PryvitDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<IConfiguration>().GetConnectionString("Pryvit")));
builder.Services.AddScoped<IWordRepository, WordRepository>();
// Storage: connectionString locally (Azurite); in Azure serviceUri + credential/clientId for the managed identity.
builder.Services.AddAzureClients(clients => clients.AddQueueServiceClient(builder.Configuration.GetSection("Storage")));
builder.Services.AddSingleton<IWordQueue, StorageWordQueue>();
builder.Services.AddSingleton(TimeProvider.System);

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
