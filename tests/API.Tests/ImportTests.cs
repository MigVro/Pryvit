using System.Net.Http.Json;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class ImportTests(ApiFactory factory)
{
    [Fact]
    public async Task UploadedWords_WaitAndAreAddedInBatches()
    {
        var client = factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
        await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", "cat"));
        var file = Enumerable.Range(1, 20)
            .Select(i => new AddWordRequest($"слово{i}", null))
            .Prepend(new AddWordRequest("пес", "dog", Groups: ["Animals"]))
            .Append(new AddWordRequest("Кіт", "tomcat"))
            .ToArray();

        var uploaded = await UploadAsync(client, file);
        var again = await UploadAsync(client, file);

        Assert.Equal(new ImportResponse(Waiting: 21, Added: 21, Skipped: 1), uploaded);
        Assert.Equal(new ImportResponse(Waiting: 21, Added: 0, Skipped: 22), again);
        Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words"))!);

        Assert.Equal(new ImportResponse(Waiting: 1, Added: 20), await AddNextAsync(client));
        Assert.Equal(new ImportResponse(Waiting: 0, Added: 1), await AddNextAsync(client));

        var words = (await client.GetFromJsonAsync<List<WordResponse>>("/words"))!;
        var dog = Assert.Single(words, w => w.Ukrainian == "пес");
        Assert.Equal("dog", dog.Translation);
        Assert.Equal(["Animals"], dog.Groups);
        Assert.Equal("cat", Assert.Single(words, w => w.Ukrainian == "кіт").Translation);

        // A word deleted after it was added can be imported again.
        await client.DeleteAsync($"/words/{dog.Id}");
        Assert.Equal(new ImportResponse(Waiting: 1, Added: 1, Skipped: 21), await UploadAsync(client, file));

        await client.DeleteAsync("/words");
        Assert.Equal(new ImportResponse(Waiting: 0), await client.GetFromJsonAsync<ImportResponse>("/imports"));
    }

    [Fact]
    public async Task ImportedWordAddedByHandMeanwhile_IsSkippedWithoutItsGroups()
    {
        var client = factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
        await UploadAsync(client,
            [new AddWordRequest("кіт", null, Groups: ["Cats"]), new AddWordRequest("пес", null, Groups: ["Dogs"])]);
        await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", "cat"));

        Assert.Equal(new ImportResponse(Waiting: 0, Added: 1, Skipped: 1), await AddNextAsync(client));
        var groups = await client.GetFromJsonAsync<List<GroupResponse>>("/groups");
        Assert.Equal(["Dogs"], groups!.Select(g => g.Name));
    }

    private static async Task<ImportResponse?> UploadAsync(HttpClient client, AddWordRequest[] words) =>
        await (await client.PostAsJsonAsync("/imports", new ImportRequest(words))).Content
            .ReadFromJsonAsync<ImportResponse>();

    private static async Task<ImportResponse?> AddNextAsync(HttpClient client) =>
        await (await client.PostAsync("/imports/next", null)).Content.ReadFromJsonAsync<ImportResponse>();
}
