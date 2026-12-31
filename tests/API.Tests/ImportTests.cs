using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Application;
using Infrastructure;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class ImportTests(ApiFactory factory)
{
    [Fact]
    public async Task UploadedWords_WaitAndAreAddedInBatches()
    {
        var client = await ClientWithNothingWaitingAsync();
        await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", "cat"));
        var file = Enumerable.Range(1, ImportProcessor.BatchSize)
            .Select(i => new AddWordRequest($"слово{i}", null))
            .Prepend(new AddWordRequest("пес", "dog", Groups: ["Animals"]))
            .Append(new AddWordRequest("Кіт", "Cat"))
            .ToArray();
        var count = ImportProcessor.BatchSize + 1;

        var uploaded = await UploadAsync(client, file);
        factory.Queue.ImportDelays.Clear();
        var again = await UploadAsync(client, file);

        Assert.Equal(new ImportResponse(Waiting: count, Added: count, Skipped: 1), uploaded);
        Assert.Equal(new ImportResponse(Waiting: count, Added: 0, Skipped: count + 1), again);
        // Nothing new, but words still wait, so the worker is asked again.
        Assert.Equal([TimeSpan.Zero], factory.Queue.ImportDelays);
        Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words"))!);

        factory.Queue.ImportDelays.Clear();
        Assert.True(await ProcessNextAsync());
        Assert.Equal([ImportProcessor.Interval], factory.Queue.ImportDelays);
        Assert.Equal(new ImportResponse(Waiting: 1), await client.GetFromJsonAsync<ImportResponse>("/imports"));
        Assert.True(await ProcessNextAsync());
        factory.Queue.ImportDelays.Clear();
        Assert.False(await ProcessNextAsync());
        Assert.Empty(factory.Queue.ImportDelays);

        var words = (await client.GetFromJsonAsync<List<WordResponse>>("/words"))!;
        var dog = Assert.Single(words, w => w.Ukrainian == "пес");
        Assert.Equal("dog", dog.Translation);
        Assert.Equal(["Animals"], dog.Groups);
        Assert.Contains(dog.Id, factory.Queue.Enqueued);
        Assert.Equal("cat", Assert.Single(words, w => w.Ukrainian == "кіт").Translation);

        // A word deleted after it was added can be imported again.
        await client.DeleteAsync($"/words/{dog.Id}");
        Assert.Equal(new ImportResponse(Waiting: 1, Added: 1, Skipped: count), await UploadAsync(client, file));

        await client.DeleteAsync("/words");
        Assert.Equal(new ImportResponse(Waiting: 0), await client.GetFromJsonAsync<ImportResponse>("/imports"));
    }

    [Fact]
    public async Task ImportedWordAddedByHandMeanwhile_IsSkippedWithoutItsGroups()
    {
        var client = await ClientWithNothingWaitingAsync();
        await UploadAsync(client,
            [new AddWordRequest("кіт", null, Groups: ["Cats"]), new AddWordRequest("пес", null, Groups: ["Dogs"])]);
        await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", "cat"));

        await ProcessNextAsync();

        Assert.Equal(new ImportResponse(Waiting: 0), await client.GetFromJsonAsync<ImportResponse>("/imports"));
        var groups = await client.GetFromJsonAsync<List<GroupResponse>>("/groups");
        Assert.Equal(["Dogs"], groups!.Select(g => g.Name));
    }

    [Fact]
    public async Task UploadedGroups_AreAddedToWordsAlreadyInTheList()
    {
        var client = await ClientWithNothingWaitingAsync();
        await client.PostAsJsonAsync("/words", new AddWordRequest("кіт", "cat", Groups: ["Home"]));
        await client.PostAsJsonAsync("/words", new AddWordRequest("пес", "dog"));

        var uploaded = await UploadAsync(client,
            [new AddWordRequest("Кіт", "Cat", Groups: ["home", "Animals"]), new AddWordRequest("пес", null, Groups: ["animals"])]);

        Assert.Equal(new ImportResponse(Waiting: 0, Added: 0, Skipped: 2), uploaded);
        var words = (await client.GetFromJsonAsync<List<WordResponse>>("/words"))!;
        var cat = Assert.Single(words, w => w.Ukrainian == "кіт");
        Assert.Equal("cat", cat.Translation);
        Assert.Equal(["Animals", "Home"], cat.Groups.Order());
        Assert.Equal(["Animals"], Assert.Single(words, w => w.Ukrainian == "пес").Groups);
        Assert.Equal(2, (await client.GetFromJsonAsync<List<GroupResponse>>("/groups"))!.Count);
    }

    [Fact]
    public async Task OneSpelling_CanHaveSeveralMeanings()
    {
        var client = await ClientWithNothingWaitingAsync();
        var leaf = await client.PostAsJsonAsync("/words", new AddWordRequest("лист", "leaf"));
        var letter = await client.PostAsJsonAsync("/words", new AddWordRequest("лист", "letter"));
        var letterId = (await letter.Content.ReadFromJsonAsync<WordResponse>())!.Id;

        Assert.Equal(HttpStatusCode.Created, leaf.StatusCode);
        Assert.Equal(HttpStatusCode.Created, letter.StatusCode);
        foreach (var translation in new[] { "Leaf", null })
        {
            var again = await client.PostAsJsonAsync("/words", new AddWordRequest("лист", translation));
            var edited = await client.PutAsJsonAsync($"/words/{letterId}", new EditWordRequest("лист", translation));
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, edited.StatusCode);
        }

        // Without a translation the groups go to every meaning.
        Assert.Equal(new ImportResponse(Waiting: 0, Added: 0, Skipped: 1),
            await UploadAsync(client, [new AddWordRequest("лист", null, Groups: ["Both"])]));
        AddWordRequest[] file = [new("ключ", "key"), new("ключ", "spring"), new("лист", "sheet")];
        Assert.Equal(new ImportResponse(Waiting: 3, Added: 3, Skipped: 0), await UploadAsync(client, file));
        Assert.True(await ProcessNextAsync());
        Assert.Equal(new ImportResponse(Waiting: 0, Added: 0, Skipped: 3), await UploadAsync(client, file));

        var words = (await client.GetFromJsonAsync<List<WordResponse>>("/words"))!;
        Assert.Equal(["key", "spring"], words.Where(w => w.Ukrainian == "ключ").Select(w => w.Translation).Order());
        var sheets = words.Where(w => w.Ukrainian == "лист").ToList();
        Assert.Equal(["leaf", "letter", "sheet"], sheets.Select(w => w.Translation).Order());
        Assert.Equal(2, sheets.Count(w => w.Groups.Contains("Both")));
    }

    // A batch takes every owner's words, so those of other tests must be gone.
    private async Task<HttpClient> ClientWithNothingWaitingAsync()
    {
        var client = factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PryvitDbContext>().ImportedWords.ExecuteDeleteAsync();
        return client;
    }

    private async Task<bool> ProcessNextAsync()
    {
        using var scope = factory.Services.CreateScope();
        var processor = new ImportProcessor(scope.ServiceProvider.GetRequiredService<IWordRepository>(), factory.Queue,
            NullLogger<ImportProcessor>.Instance);
        return await processor.ProcessNextAsync(CancellationToken.None);
    }

    private static async Task<ImportResponse?> UploadAsync(HttpClient client, AddWordRequest[] words) =>
        await (await client.PostAsJsonAsync("/imports", new ImportRequest(words))).Content
            .ReadFromJsonAsync<ImportResponse>();
}
