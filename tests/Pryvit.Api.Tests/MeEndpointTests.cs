using System.Net;
using System.Net.Http.Json;

namespace Pryvit.Api.Tests;

[Collection(ApiCollection.Name)]
public class MeEndpointTests(ApiFactory factory)
{
    private static readonly Guid ObjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Health_IsAnonymous()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401()
    {
        var response = await factory.CreateClient().GetAsync("/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTokenForAnotherApi_Returns401()
    {
        var response = await GetMeAsync(ApiFactory.CreateToken(ObjectId, audience: "another-api"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutUserScope_Returns403()
    {
        var response = await GetMeAsync(ApiFactory.CreateToken(ObjectId, scope: null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithValidToken_ReturnsNameAndObjectId()
    {
        var response = await GetMeAsync(ApiFactory.CreateToken(ObjectId, scope: $"openid {ApiFactory.Scope}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.Equal("Test User", me!["name"]);
        Assert.Equal(ObjectId.ToString(), me["objectId"]);
    }

    private Task<HttpResponseMessage> GetMeAsync(string token) => factory.CreateClient(token).GetAsync("/me");
}
