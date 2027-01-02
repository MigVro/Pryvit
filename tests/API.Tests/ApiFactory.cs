using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Application;
using Infrastructure;

namespace API.Tests;

// One factory for all test classes: they share the test database, so they must not reset it in parallel.
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}

/// <summary>
/// The API with Entra replaced by a local issuer and key, so tokens can be minted without a network call,
/// and with the database switched to Pryvit_Test.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Audience = "test-api";
    public const string Scope = "test_scope";
    private const string Issuer = "https://test-issuer/v2.0";
    private const string TestDatabase = "Pryvit_Test";
    private static readonly SymmetricSecurityKey SigningKey = new(new byte[32]);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Audience"] = Audience,
            ["Authentication:Scope"] = Scope,
            ["ConnectionStrings:Pryvit"] = TestConnectionString(),
        }));
        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                configuration.SigningKeys.Add(SigningKey);
                var manager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                options.ConfigurationManager = manager;
                options.TokenValidationParameters.ConfigurationManager = manager;
            });
            services.AddSingleton<IWordQueue>(Queue);
            services.AddSingleton<IAudioStore>(Audio);
            services.AddSingleton<ISpeech>(Speech);
            services.AddSingleton<ITranslator>(new FakeTranslator());
        });
    }

    public FakeWordQueue Queue { get; } = new();

    public FakeAudioStore Audio { get; } = new();

    public FakeSpeech Speech { get; } = new();

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
        // The test login may not create databases, so Pryvit_Test must exist; it's emptied, not dropped.
        await db.Database.MigrateAsync();
        await db.Words.ExecuteDeleteAsync();
        await db.WordGroups.ExecuteDeleteAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    public HttpClient CreateClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static string CreateToken(Guid objectId, string? scope = Scope, string audience = Audience)
    {
        var claims = new ClaimsIdentity([
            new Claim("name", "Test User"),
            new Claim("oid", objectId.ToString()),
        ]);
        if (scope is not null)
        {
            claims.AddClaim(new Claim("scp", scope));
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = claims,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        });
    }

    // Same server and login as the API (user secrets locally, environment variable in CI), but always the test database.
    private static string TestConnectionString()
    {
        var configured = new ConfigurationBuilder()
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build()
            .GetConnectionString("Pryvit")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Pryvit is not set: add it to the API's user secrets or set ConnectionStrings__Pryvit.");
        return new SqlConnectionStringBuilder(configured) { InitialCatalog = TestDatabase }.ConnectionString;
    }
}
