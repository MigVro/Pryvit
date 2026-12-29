using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Application;
using Domain;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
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
    public async Task Add_KeepsTheSourceSentenceUnlessTooLong()
    {
        var client = ClientForNewUser();

        await client.PostAsJsonAsync("/words", new AddWordRequest("гай", null, " Тут гай. "));
        var response = await client.PostAsJsonAsync("/words",
            new AddWordRequest("яр", null, new string('а', Word.MaxSentenceLength + 1)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var words = await client.GetFromJsonAsync<List<WordResponse>>("/words");
        Assert.Equal([null, "Тут гай."], words!.Select(w => w.Sentence));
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
                .SetAudioAsync(word.Id, word.Ukrainian, $"{word.Id}.mp3", CancellationToken.None);
        }

        var response = await owner.GetAsync($"/words/{word.Id}/audio");
        var otherUser = await ClientForNewUser().GetAsync($"/words/{word.Id}/audio");

        Assert.Equal("audio/mpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal([4, 5, 6], await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);
        Assert.True((await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!.Single().HasAudio);
    }

    [Fact]
    public async Task Sentence_IsReturnedAndItsAudioServedToTheOwnerOnly()
    {
        var owner = ClientForNewUser();
        var word = await (await owner.PostAsJsonAsync("/words", new AddWordRequest("дім", "house")))
            .Content.ReadFromJsonAsync<WordResponse>();
        using var scope = factory.Services.CreateScope();
        var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
        await words.SetAudioAsync(word!.Id, "дім", $"{word.Id}.mp3", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/words/{word.Id}/sentence-audio")).StatusCode);

        // A word without a sentence is queued again when saved.
        await owner.PutAsJsonAsync($"/words/{word.Id}", new AddWordRequest("дім", "house"));
        Assert.Equal(2, factory.Queue.Enqueued.Count(id => id == word.Id));

        await words.SetSentenceAsync(word.Id, "дім", new("Це мій дім.", "This is my house."), CancellationToken.None);
        await words.SetSentenceAudioAsync(word.Id, "Це мій дім.", $"{word.Id}-sentence.mp3", CancellationToken.None);
        factory.Audio.Blobs[$"{word.Id}-sentence.mp3"] = [7, 8];

        Assert.Equal([7, 8], await owner.GetByteArrayAsync($"/words/{word.Id}/sentence-audio"));
        var otherUser = await ClientForNewUser().GetAsync($"/words/{word.Id}/sentence-audio");
        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);
        var listed = (await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!.Single();
        Assert.Equal(("Це мій дім.", "This is my house.", true),
            (listed.Sentence, listed.SentenceTranslation, listed.HasSentenceAudio));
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
    public async Task Audio_BlobMissing_Returns404()
    {
        var client = ClientForNewUser();
        var word = await (await client.PostAsJsonAsync("/words", new AddWordRequest("мак", null)))
            .Content.ReadFromJsonAsync<WordResponse>();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IWordRepository>()
                .SetAudioAsync(word!.Id, word.Ukrainian, $"{word.Id}-gone.mp3", CancellationToken.None);
        }

        var response = await client.GetAsync($"/words/{word.Id}/audio");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Groups_AreCreatedOnceReplacedOnlyWhenSentAndSurviveANewText()
    {
        var client = ClientForNewUser();
        var first = await ReadAsync(await client.PostAsJsonAsync("/words",
            new AddWordRequest("суп", null, Groups: [" Food ", "food", " "])));
        var second = await ReadAsync(await client.PostAsJsonAsync("/words",
            new AddWordRequest("сік", null, Groups: ["FOOD", "Drinks"])));
        Assert.Equal(["Food"], first.Groups);
        Assert.Equal(["Drinks", "Food"], second.Groups);

        var url = $"/words/{second.Id}";
        var renamed = await ReadAsync(await client.PutAsJsonAsync(url, new EditWordRequest("вода", null)));
        Assert.Equal(["Drinks", "Food"], renamed.Groups);

        var swapped = await ReadAsync(await client.PutAsJsonAsync(url,
            new EditWordRequest("вода", null, ["food", "Home"])));
        Assert.Equal(["Food", "Home"], swapped.Groups);

        var cleared = await ReadAsync(await client.PutAsJsonAsync(url, new EditWordRequest("вода", null, [])));
        Assert.Empty(cleared.Groups);
        var listed = await client.GetFromJsonAsync<List<WordResponse>>("/words");
        Assert.Equal(["Food"], listed!.Single(w => w.Id == first.Id).Groups);
    }

    [Fact]
    public async Task Groups_BelongToOneOwnerAndHaveALimitedName()
    {
        var owner = ClientForNewUser();
        await owner.PostAsJsonAsync("/words", new AddWordRequest("дуб", null, Groups: ["Nature"]));
        var other = await ReadAsync(await ClientForNewUser().PostAsJsonAsync("/words",
            new AddWordRequest("дуб", null, Groups: ["nature"])));
        Assert.Equal(["nature"], other.Groups);

        var tooLong = await owner.PostAsJsonAsync("/words",
            new AddWordRequest("клен", null, Groups: [new string('a', WordGroup.MaxNameLength + 1)]));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Single((await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!);
    }

    [Fact]
    public async Task Groups_RenameAndDeleteOnlyTheOwnersAndKeepTheWords()
    {
        var owner = ClientForNewUser();
        await owner.PostAsJsonAsync("/words", new AddWordRequest("лев", null, Groups: ["Zoo", "Pets"]));
        var zoo = (await owner.GetFromJsonAsync<List<GroupResponse>>("/groups"))!.Single(g => g.Name == "Zoo");
        var url = $"/groups/{zoo.Id}";

        var other = ClientForNewUser();
        Assert.Empty((await other.GetFromJsonAsync<List<GroupResponse>>("/groups"))!);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.PutAsJsonAsync(url, new RenameGroupRequest("Mine"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(url)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict,
            (await owner.PutAsJsonAsync(url, new RenameGroupRequest("pets"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await owner.PutAsJsonAsync(url, new RenameGroupRequest(" "))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await owner.PutAsJsonAsync(url, new RenameGroupRequest(" Animals "))).StatusCode);
        Assert.Equal(["Animals", "Pets"], (await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!.Single().Groups);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(url)).StatusCode);
        Assert.Equal(["Pets"], (await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!.Single().Groups);
    }

    [Fact]
    public async Task Due_CanBeLimitedToOneOfTheOwnersGroups()
    {
        var owner = ClientForNewUser();
        await owner.PostAsJsonAsync("/words", new AddWordRequest("ніс", "nose", Groups: ["Body"]));
        await owner.PostAsJsonAsync("/words", new AddWordRequest("вухо", "ear"));
        var body = (await owner.GetFromJsonAsync<List<GroupResponse>>("/groups"))!.Single();
        var url = $"/words/due?direction=forward&groupId={body.Id}";

        Assert.Equal("ніс", (await owner.GetFromJsonAsync<List<WordResponse>>(url))!.Single().Ukrainian);
        Assert.Equal(2, (await owner.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=forward"))!.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await ClientForNewUser().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task ReviewAgain_KeepsTheBoxAndGroupResetClearsItForTheGroupOnly()
    {
        var owner = ClientForNewUser();
        var grouped = await ReadAsync(await owner.PostAsJsonAsync("/words",
            new AddWordRequest("око", "eye", Groups: ["Face"])));
        var loose = await ReadAsync(await owner.PostAsJsonAsync("/words", new AddWordRequest("лоб", "forehead")));
        foreach (var id in new[] { grouped.Id, loose.Id })
        {
            await owner.PostAsJsonAsync($"/words/{id}/review", new ReviewRequest(true, ReviewDirection.Forward));
        }

        var face = (await owner.GetFromJsonAsync<List<GroupResponse>>("/groups"))!.Single();
        var other = ClientForNewUser();
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.PostAsync($"/words/{grouped.Id}/review-again", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/groups/{face.Id}/reset", null)).StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=forward"))!);

        (await owner.PostAsync($"/words/{loose.Id}/review-again", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/groups/{face.Id}/reset", null)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await owner.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=forward"))!.Count);

        using var scope = factory.Services.CreateScope();
        var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
        Assert.Null(await words.GetReviewAsync(grouped.Id, ReviewDirection.Forward, CancellationToken.None));
        Assert.Equal(1, (await words.GetReviewAsync(loose.Id, ReviewDirection.Forward, CancellationToken.None))!.Box);
    }

    [Fact]
    public async Task DeleteAll_RemovesOnlyTheOwnersWordsGroupsAndAudio()
    {
        var owner = ClientForNewUser();
        var other = ClientForNewUser();
        var mine = await ReadAsync(await owner.PostAsJsonAsync("/words",
            new AddWordRequest("шия", "neck", Groups: ["Body"])));
        var theirs = await ReadAsync(await other.PostAsJsonAsync("/words",
            new AddWordRequest("шия", "neck", Groups: ["Body"])));
        using (var scope = factory.Services.CreateScope())
        {
            var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
            foreach (var id in new[] { mine.Id, theirs.Id })
            {
                factory.Audio.Blobs[$"{id}.mp3"] = [1];
                await words.SetAudioAsync(id, "шия", $"{id}.mp3", CancellationToken.None);
            }
        }

        (await owner.DeleteAsync("/words")).EnsureSuccessStatusCode();

        Assert.Empty((await owner.GetFromJsonAsync<List<WordResponse>>("/words"))!);
        Assert.Empty((await owner.GetFromJsonAsync<List<GroupResponse>>("/groups"))!);
        Assert.DoesNotContain($"{mine.Id}.mp3", factory.Audio.Blobs.Keys);
        Assert.Single((await other.GetFromJsonAsync<List<WordResponse>>("/words"))!);
        Assert.Single((await other.GetFromJsonAsync<List<GroupResponse>>("/groups"))!);
        Assert.Contains($"{theirs.Id}.mp3", factory.Audio.Blobs.Keys);
    }

    private static async Task<WordResponse> ReadAsync(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<WordResponse>())!;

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

    [Fact]
    public async Task Delete_RemovesTheWordsAudioBlobsButOnlyForTheOwner()
    {
        var owner = ClientForNewUser();
        var word = await (await owner.PostAsJsonAsync("/words", new AddWordRequest("хліб", "bread")))
            .Content.ReadFromJsonAsync<WordResponse>();
        var audioName = $"{word!.Id}.mp3";
        var sentenceAudioName = $"{word.Id}-sentence.mp3";
        factory.Audio.Blobs[audioName] = [1];
        factory.Audio.Blobs[sentenceAudioName] = [2];
        using (var scope = factory.Services.CreateScope())
        {
            var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
            await words.SetAudioAsync(word.Id, "хліб", audioName, CancellationToken.None);
            await words.SetSentenceAsync(word.Id, "хліб", new("Я їм хліб.", "I eat bread."), CancellationToken.None);
            await words.SetSentenceAudioAsync(word.Id, "Я їм хліб.", sentenceAudioName, CancellationToken.None);
        }

        await ClientForNewUser().DeleteAsync($"/words/{word.Id}");
        Assert.Contains(audioName, factory.Audio.Blobs.Keys);
        Assert.Contains(sentenceAudioName, factory.Audio.Blobs.Keys);

        await owner.DeleteAsync($"/words/{word.Id}");
        Assert.DoesNotContain(audioName, factory.Audio.Blobs.Keys);
        Assert.DoesNotContain(sentenceAudioName, factory.Audio.Blobs.Keys);
    }

    [Fact]
    public async Task Edit_ChangedWord_LosesAudioSentenceAndProgressAndIsQueuedAgain()
    {
        var owner = Guid.NewGuid();
        var client = factory.CreateClient(ApiFactory.CreateToken(owner));
        var word = await (await client.PostAsJsonAsync("/words", new AddWordRequest("рік", "year")))
            .Content.ReadFromJsonAsync<WordResponse>();
        using var scope = factory.Services.CreateScope();
        var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
        await words.SetAudioAsync(word!.Id, "рік", $"{word.Id}.mp3", CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<PryvitDbContext>().Words
            .Where(w => w.Id == word.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(w => w.Sentence, "Минув рік.")
                .SetProperty(w => w.SentenceTranslation, "A year passed.")
                .SetProperty(w => w.SentenceForm, "рік")
                .SetProperty(w => w.SentenceAudioBlobName, $"{word.Id}-sentence.mp3"));
        await client.PostAsJsonAsync($"/words/{word.Id}/review", new ReviewRequest(true, ReviewDirection.Forward));

        // A change of case keeps all of them.
        await client.PutAsJsonAsync($"/words/{word.Id}", new AddWordRequest("Рік", "Year"));
        var kept = await words.GetAsync(word.Id, CancellationToken.None);
        Assert.Equal(("Рік", "Year"), (kept!.Ukrainian, kept.Translation));
        Assert.Equal(1, (await words.GetReviewAsync(word.Id, ReviewDirection.Forward, CancellationToken.None))!.Box);
        Assert.NotNull(kept.AudioBlobName);
        Assert.NotNull(kept.Sentence);
        Assert.Single(factory.Queue.Enqueued, id => id == word.Id);

        var response = await client.PutAsJsonAsync($"/words/{word.Id}", new AddWordRequest(" ріка ", "  "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await words.GetAsync(word.Id, CancellationToken.None);
        Assert.Equal(("ріка", null), (changed!.Ukrainian, changed.Translation));
        Assert.Null(await words.GetReviewAsync(word.Id, ReviewDirection.Forward, CancellationToken.None));
        Assert.Null(changed.AudioBlobName);
        Assert.Null(changed.Sentence);
        Assert.Null(changed.SentenceTranslation);
        Assert.Null(changed.SentenceForm);
        Assert.Null(changed.SentenceAudioBlobName);
        Assert.Equal(2, factory.Queue.Enqueued.Count(id => id == word.Id));
    }

    [Fact]
    public async Task Edit_SomeoneElsesWordOrIntoADuplicate_ChangesNothing()
    {
        var owner = ClientForNewUser();
        await owner.PostAsJsonAsync("/words", new AddWordRequest("сад", null));
        var word = await (await owner.PostAsJsonAsync("/words", new AddWordRequest("сил", null)))
            .Content.ReadFromJsonAsync<WordResponse>();

        var otherUser = await ClientForNewUser().PutAsJsonAsync($"/words/{word!.Id}", new AddWordRequest("сіль", null));
        var duplicate = await owner.PutAsJsonAsync($"/words/{word.Id}", new AddWordRequest("Сад", null));

        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var words = await owner.GetFromJsonAsync<List<WordResponse>>("/words");
        Assert.Equal(["сил", "сад"], words!.Select(w => w.Ukrainian));
    }

    [Fact]
    public async Task Edit_EmptiedTranslation_LeavesTheWordUnfinished()
    {
        var client = ClientForNewUser();
        var word = await ReadAsync(await client.PostAsJsonAsync("/words", new AddWordRequest("гора", "mountain")));
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IWordRepository>()
                .SetProcessedAsync(word.Id, "гора", DateTime.UtcNow, CancellationToken.None);
        }

        var url = $"/words/{word.Id}";
        var kept = await ReadAsync(await client.PutAsJsonAsync(url, new EditWordRequest("гора", "a mountain")));
        var emptied = await ReadAsync(await client.PutAsJsonAsync(url, new EditWordRequest("гора", null)));

        Assert.True(kept.IsProcessed);
        Assert.False(emptied.IsProcessed);
        Assert.False((await client.GetFromJsonAsync<List<WordResponse>>("/words"))!.Single().IsProcessed);
    }

    [Fact]
    public async Task ApostropheVariants_AreOneWord()
    {
        var client = ClientForNewUser();
        var word = await ReadAsync(await client.PostAsJsonAsync("/words", new AddWordRequest("п’ять", "five")));

        var again = await client.PostAsJsonAsync("/words", new AddWordRequest("пʼять", "five"));

        Assert.Equal("п'ять", word.Ukrainian);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        // A word stored before apostrophes were unified keeps its progress and audio when saved.
        Assert.False(new Word { Ukrainian = "п’ять" }.Edit("п'ять", "five"));
    }

    [Fact]
    public async Task Edit_ChangedTranslation_DropsOnlyAGeneratedSentence()
    {
        var client = ClientForNewUser();
        var generated = await ReadAsync(await client.PostAsJsonAsync("/words", new AddWordRequest("ключ", "spring")));
        var own = await ReadAsync(await client.PostAsJsonAsync("/words",
            new AddWordRequest("коса", "braid", "Гостра коса.")));
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IWordRepository>().SetSentenceAsync(
                generated.Id, "ключ", new("Б'є ключ.", "A spring gushes.", "ключ"), CancellationToken.None);
        }

        var changed = await ReadAsync(await client.PutAsJsonAsync($"/words/{generated.Id}",
            new EditWordRequest("ключ", "key")));
        var kept = await ReadAsync(await client.PutAsJsonAsync($"/words/{own.Id}",
            new EditWordRequest("коса", "scythe")));

        Assert.Null(changed.Sentence);
        Assert.False(changed.IsProcessed);
        Assert.Equal("Гостра коса.", kept.Sentence);
        var listed = await client.GetFromJsonAsync<List<WordResponse>>("/words");
        Assert.Null(listed!.Single(w => w.Id == generated.Id).Sentence);
    }

    private HttpClient ClientForNewUser() => factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
}
