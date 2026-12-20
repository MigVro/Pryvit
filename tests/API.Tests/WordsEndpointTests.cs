using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Application;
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

    [Fact]
    public async Task Audio_IsServedToTheOwnerOnly()
    {
        var owner = ClientForNewUser();
        var word = await (await owner.PostAsJsonAsync("/words", new AddWordRequest("мед", null)))
            .Content.ReadFromJsonAsync<WordResponse>();
        factory.Audio.Blobs[$"{word!.Id}.mp3"] = [4, 5, 6];
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IWordRepository>()
                .SetAudioAsync(word.Id, $"{word.Id}.mp3", CancellationToken.None);
        }

        var response = await owner.GetAsync($"/words/{word.Id}/audio");
        var otherUser = await ClientForNewUser().GetAsync($"/words/{word.Id}/audio");

        Assert.Equal("audio/mpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal([4, 5, 6], await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);
        Assert.True((await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!.Single().HasAudio);
    }

    [Fact]
    public async Task Audio_NotGeneratedYet_Returns404()
    {
        var client = ClientForNewUser();
        var word = await (await client.PostAsJsonAsync("/words", new AddWordRequest("чай", null)))
            .Content.ReadFromJsonAsync<WordResponse>();

        var response = await client.GetAsync($"/words/{word!.Id}/audio");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(word.HasAudio);
    }

    [Fact]
    public async Task Delete_RemovesOnlyTheOwnersWord()
    {
        var owner = ClientForNewUser();
        var word = await (await owner.PostAsJsonAsync("/words", new AddWordRequest("сир", null)))
            .Content.ReadFromJsonAsync<WordResponse>();

        var byOtherUser = await ClientForNewUser().DeleteAsync($"/words/{word!.Id}");
        Assert.Equal(HttpStatusCode.NotFound, byOtherUser.StatusCode);
        Assert.Single((await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!);

        var byOwner = await owner.DeleteAsync($"/words/{word.Id}");
        Assert.Equal(HttpStatusCode.NoContent, byOwner.StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync($"/words/{word.Id}")).StatusCode);
    }

    private HttpClient ClientForNewUser() => factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
}
