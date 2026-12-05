using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Pryvit.Api.Tests;

public class MeEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Issuer = "https://test-issuer/v2.0";
    private const string Audience = "test-api";
    private const string Scope = "test_scope";
    private static readonly SymmetricSecurityKey SigningKey = new(new byte[32]);

    private readonly WebApplicationFactory<Program> _factory;

    public MeEndpointTests(WebApplicationFactory<Program> factory)
    {
        // Replace Entra with a local issuer and key, so tokens can be minted without a network call.
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Audience"] = Audience,
                ["Authentication:Scope"] = Scope,
            }));
            builder.ConfigureServices(services =>
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                    configuration.SigningKeys.Add(SigningKey);
                    var manager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                    options.ConfigurationManager = manager;
                    options.TokenValidationParameters.ConfigurationManager = manager;
                }));
        });
    }

    [Fact]
    public async Task Health_IsAnonymous()
    {
        var response = await _factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401()
    {
        var response = await _factory.CreateClient().GetAsync("/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTokenForAnotherApi_Returns401()
    {
        var response = await GetMeAsync(CreateToken(audience: "another-api", scope: Scope));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutUserScope_Returns403()
    {
        var response = await GetMeAsync(CreateToken(audience: Audience, scope: null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithValidToken_ReturnsNameAndObjectId()
    {
        var response = await GetMeAsync(CreateToken(audience: Audience, scope: $"openid {Scope}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.Equal("Test User", me!["name"]);
        Assert.Equal("11111111-1111-1111-1111-111111111111", me["objectId"]);
    }

    private async Task<HttpResponseMessage> GetMeAsync(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.GetAsync("/me");
    }

    private static string CreateToken(string audience, string? scope)
    {
        var claims = new ClaimsIdentity([
            new Claim("name", "Test User"),
            new Claim("oid", "11111111-1111-1111-1111-111111111111"),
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
}
