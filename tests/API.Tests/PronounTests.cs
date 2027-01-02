using System.Net;
using System.Net.Http.Json;
using static API.Controllers.PronounsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class PronounTests(ApiFactory factory)
{
    [Fact]
    public async Task Pronoun_drill_adds_n_after_a_preposition_and_speaks_only_its_own_sentences()
    {
        var client = factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));

        var cards = await client.GetFromJsonAsync<List<PronounCard>>("/pronouns/drill?case=genitive");
        Assert.Equal(8, cards!.Select(c => c.Pronoun).Distinct().Count());
        // Every genitive frame ends in a preposition.
        Assert.Equal("нього", cards!.Single(c => c.Pronoun == "він").Form);

        Assert.Equal(new("Мама бачить її.", "English: Мама бачить її."),
            await client.GetFromJsonAsync<SentenceResponse>(Url("sentence", "accusative", "вона", "Мама бачить")));
        (await client.GetAsync(Url("audio", "accusative", "вона", "Це пісня про"))).EnsureSuccessStatusCode();
        Assert.Contains("Це пісня про неї.", factory.Speech.Sentences);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync(Url("audio", "accusative", "вона", "anything"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync(Url("sentence", "accusative", "anything", "Мама бачить"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync("/pronouns/drill?case=vocative")).StatusCode);
    }

    private static string Url(string endpoint, string grammaticalCase, string pronoun, string frame) =>
        $"/pronouns/{endpoint}?case={grammaticalCase}&pronoun={Uri.EscapeDataString(pronoun)}&frame={Uri.EscapeDataString(frame)}";
}
