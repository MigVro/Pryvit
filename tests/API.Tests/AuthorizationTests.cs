using System.Net;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class AuthorizationTests(ApiFactory factory)
{
    private static readonly Guid ObjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Health_IsAnonymous()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Words_WithoutToken_Returns401()
    {
        var response = await factory.CreateClient().GetAsync("/words");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Words_WithTokenForAnotherApi_Returns401()
    {
        var response = await GetWordsAsync(ApiFactory.CreateToken(ObjectId, audience: "another-api"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Words_WithoutUserScope_Returns403()
    {
        var response = await GetWordsAsync(ApiFactory.CreateToken(ObjectId, scope: null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Words_WithTheScopeAmongOthers_Returns200()
    {
        var response = await GetWordsAsync(ApiFactory.CreateToken(ObjectId, scope: $"openid {ApiFactory.Scope}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Task<HttpResponseMessage> GetWordsAsync(string token) => factory.CreateClient(token).GetAsync("/words");
}
