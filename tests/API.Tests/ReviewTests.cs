using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Application;
using Domain;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class ReviewTests(ApiFactory factory)
{
    [Fact]
    public void Review_SpacesKnownWordsFurtherApart_AndRestartsUnknownOnes()
    {
        var now = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var word = new Word { Ukrainian = "кіт" };

        foreach (var days in new[] { 1, 2, 4, 8, 16, 32, 32 })
        {
            word.Review(true, now);
            Assert.Equal(now.Date.AddDays(days), word.DueAt);
        }

        word.Review(false, now);

        Assert.Equal(0, word.ReviewBox);
        Assert.Equal(now, word.DueAt);
    }

    [Fact]
    public async Task Due_HoldsOwnTranslatedWords_LongestWaitingFirst()
    {
        var client = ClientForNewUser();
        var first = await AddAsync(client, "пес", "dog");
        var known = await AddAsync(client, "дім", "house");
        await AddAsync(client, "ліс", null);
        await AddAsync(client, "сон", "sleep");
        await AddAsync(ClientForNewUser(), "мед", "honey");

        await client.PostAsJsonAsync($"/words/{first.Id}/review", new ReviewRequest(false));
        var response = await client.PostAsJsonAsync($"/words/{known.Id}/review", new ReviewRequest(true));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var due = await client.GetFromJsonAsync<List<WordResponse>>("/words/due");
        Assert.Equal(["сон", "пес"], due!.Select(w => w.Ukrainian));
    }

    [Fact]
    public async Task Due_IsCappedAtTheSessionSize()
    {
        var owner = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
            for (var i = 0; i < 21; i++)
            {
                await words.AddAsync(
                    new Word { OwnerId = owner, Ukrainian = $"слово {i}", Translation = "word", CreatedAt = DateTime.UtcNow },
                    CancellationToken.None);
            }
        }

        var due = await factory.CreateClient(ApiFactory.CreateToken(owner))
            .GetFromJsonAsync<List<WordResponse>>("/words/due");

        Assert.Equal(20, due!.Count);
    }

    [Fact]
    public async Task Review_OfSomeoneElsesWordOrWithoutAnAnswer_ChangesNothing()
    {
        var owner = ClientForNewUser();
        var word = await AddAsync(owner, "чай", "tea");

        var otherUser = await ClientForNewUser().PostAsJsonAsync($"/words/{word.Id}/review", new ReviewRequest(true));
        var noAnswer = await owner.PostAsJsonAsync($"/words/{word.Id}/review", new { });

        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noAnswer.StatusCode);
        Assert.Single((await owner.GetFromJsonAsync<List<WordResponse>>("/words/due"))!);
    }

    private static async Task<WordResponse> AddAsync(HttpClient client, string ukrainian, string? translation)
    {
        var response = await client.PostAsJsonAsync("/words", new AddWordRequest(ukrainian, translation));
        return (await response.Content.ReadFromJsonAsync<WordResponse>())!;
    }

    private HttpClient ClientForNewUser() => factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
}
