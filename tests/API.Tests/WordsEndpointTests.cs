using System.Net;
using System.Net.Http.Json;
using Domain;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class WordsEndpointTests(ApiFactory factory)
{
    [Fact]
    public async Task AddedWord_IsListedNewestFirst()
    {
        var client = ClientForNewUser();

        await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", "cat"));
        var response = await client.PostAsJsonAsync("/words", new AddWordRequest("  пес  ", null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var words = await client.GetFromJsonAsync<List<WordResponse>>("/words");
        Assert.NotNull(words);
        Assert.Equal(["пес", "кіт"], words.Select(w => w.Ukrainian));
        Assert.Equal([null, "cat"], words.Select(w => w.Translation));
    }

    [Fact]
    public async Task List_ShowsOnlyOwnWords()
    {
        await ClientForNewUser().PostAsJsonAsync("/words", new AddWordRequest("дім", null));

        var words = await ClientForNewUser().GetFromJsonAsync<List<WordResponse>>("/words");

        Assert.Empty(words!);
    }

    [Fact]
    public async Task Add_SameWordInOtherCase_Returns409()
    {
        var client = ClientForNewUser();
        await client.PostAsJsonAsync("/words", new AddWordRequest("Кіт", null));

        var response = await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Add_QueuesTheWordOnce()
    {
        var client = ClientForNewUser();

        var response = await client.PostAsJsonAsync("/words", new AddWordRequest("сон", null));
        await client.PostAsJsonAsync("/words", new AddWordRequest("сон", null));

        var word = await response.Content.ReadFromJsonAsync<WordResponse>();
        Assert.Single(factory.Queue.Enqueued, id => id == word!.Id);
    }

    [Fact]
    public async Task Add_WhenQueueFails_StillSavesTheWord()
    {
        var client = ClientForNewUser();
        factory.Queue.Fail = true;
        try
        {
            var response = await client.PostAsJsonAsync("/words", new AddWordRequest("ліс", null));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var words = await client.GetFromJsonAsync<List<WordResponse>>("/words");
            Assert.Equal(["ліс"], words!.Select(w => w.Ukrainian));
        }
        finally
        {
            factory.Queue.Fail = false;
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Add_WithoutUkrainian_Returns400(string? ukrainian)
    {
        var response = await ClientForNewUser().PostAsJsonAsync("/words", new AddWordRequest(ukrainian!, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Add_TooLong_Returns400()
    {
        var tooLong = new string('а', Word.MaxTextLength + 1);

        var response = await ClientForNewUser().PostAsJsonAsync("/words", new AddWordRequest("кіт", tooLong));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private HttpClient ClientForNewUser() => factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
}
