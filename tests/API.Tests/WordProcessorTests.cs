using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Application;
using Domain;

namespace API.Tests;

// The worker's processing, run against the same test database the API tests use.
[Collection(ApiCollection.Name)]
public class WordProcessorTests(ApiFactory factory)
{
    [Fact]
    public async Task EmptyTranslation_IsFilledIn()
    {
        var word = await AddWordAsync("кіт", translation: null);

        var translator = await ProcessAsync(word.Id, "cat");

        Assert.Equal(["кіт"], translator.Translated);
        Assert.Equal("cat", (await GetAsync(word.Id))?.Translation);
    }

    [Fact]
    public async Task ExistingTranslation_IsKeptAndNotTranslated()
    {
        var word = await AddWordAsync("пес", translation: "doggo");

        var translator = await ProcessAsync(word.Id, "dog");

        Assert.Empty(translator.Translated);
        Assert.Equal("doggo", (await GetAsync(word.Id))?.Translation);
    }

    [Fact]
    public async Task NewWord_GetsAudioStoredAndLinked()
    {
        var word = await AddWordAsync("сир", translation: "cheese");

        await ProcessAsync(word.Id, "cheese");

        var blobName = (await GetAsync(word.Id))?.AudioBlobName;
        Assert.Equal($"{word.Id}.mp3", blobName);
        Assert.Equal(FakeSpeech.Audio, factory.Audio.Blobs[blobName!]);
    }

    [Fact]
    public async Task NewWord_GetsASentenceInTheTranslatedSenseWithAudio()
    {
        var word = await AddWordAsync("ключ", translation: null);
        var sentences = new FakeSentences(new("Ось мій ключ.", "Here is my key."));

        await ProcessAsync(word.Id, "key", sentences);

        Assert.Equal("key", sentences.Meaning);
        var saved = await GetAsync(word.Id);
        Assert.Equal(("Ось мій ключ.", "Here is my key."), (saved!.Sentence, saved.SentenceTranslation));
        Assert.Equal($"{word.Id}-sentence.mp3", saved.SentenceAudioBlobName);
        Assert.Contains(saved.SentenceAudioBlobName!, factory.Audio.Blobs.Keys);
        Assert.NotNull(saved.ProcessedAt);
    }

    [Theory]
    [InlineData("кота", "кота")]
    [InlineData("пса", null)]
    [InlineData("", null)]
    public async Task SentenceForm_IsKeptOnlyWhenTheSentenceHasIt(string form, string? expected)
    {
        var word = await AddWordAsync("кіт", translation: "cat");

        await ProcessAsync(word.Id, "cat", new(new("Я бачу кота.", "I see a cat.", form)));

        var saved = await GetAsync(word.Id);
        Assert.Equal(("Я бачу кота.", expected), (saved!.Sentence, saved.SentenceForm));
    }

    [Fact]
    public async Task SentenceTheWordCameWith_IsKeptTranslatedAndVoiced()
    {
        var word = await AddWordAsync("луг", translation: "meadow", sentence: "Тут луг.");

        var translator = await ProcessAsync(word.Id, "A meadow is here.", new(new("Інше речення.", "Another one.")));

        Assert.Equal(["Тут луг."], translator.Translated);
        var saved = await GetAsync(word.Id);
        Assert.Equal(("Тут луг.", "A meadow is here."), (saved!.Sentence, saved.SentenceTranslation));
        Assert.Equal($"{word.Id}-sentence.mp3", saved.SentenceAudioBlobName);
    }

    [Fact]
    public async Task TooLongSentence_IsSkippedAndTheRestIsKept()
    {
        var word = await AddWordAsync("ліс", translation: "forest");

        await ProcessAsync(word.Id, "forest", new(new(new string('а', Word.MaxSentenceLength + 1), "Long.")));

        var saved = await GetAsync(word.Id);
        Assert.NotNull(saved!.AudioBlobName);
        Assert.Null(saved.Sentence);
        Assert.Null(saved.SentenceAudioBlobName);
        Assert.NotNull(saved.ProcessedAt);
    }

    [Fact]
    public async Task WordEditedWhileProcessing_DoesNotGetTheOldResults()
    {
        var word = await AddWordAsync("дуб", translation: null);
        using var scope = factory.Services.CreateScope();
        var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
        word.Edit("зуб", null);
        await words.UpdateAsync(word, true, CancellationToken.None);

        // What a worker that read the word before the edit would still write.
        await words.SetTranslationAsync(word.Id, "дуб", "oak", CancellationToken.None);
        await words.SetAudioAsync(word.Id, "дуб", $"{word.Id}.mp3", CancellationToken.None);
        await words.SetSentenceAsync(word.Id, "дуб", new("Росте дуб.", "An oak grows."), CancellationToken.None);
        await words.SetSentenceAudioAsync(word.Id, "Росте дуб.", $"{word.Id}-sentence.mp3", CancellationToken.None);
        await words.SetProcessedAsync(word.Id, "дуб", DateTime.UtcNow, CancellationToken.None);

        var saved = await GetAsync(word.Id);
        Assert.Null(saved!.Translation);
        Assert.Null(saved.AudioBlobName);
        Assert.Null(saved.Sentence);
        Assert.Null(saved.SentenceAudioBlobName);
        Assert.Null(saved.ProcessedAt);
    }

    [Fact]
    public async Task EditOfSameWord_KeepsAReviewSavedSinceItWasRead()
    {
        var word = await AddWordAsync("мак", translation: "poppy");
        using var scope = factory.Services.CreateScope();
        var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
        var stale = (await words.GetAsync(word.Id, CancellationToken.None))!;
        await words.SaveReviewAsync(
            new WordReview { WordId = word.Id, Direction = ReviewDirection.Forward, Box = 1 }, CancellationToken.None);

        await words.UpdateAsync(stale, stale.Edit("мак", "a poppy"), CancellationToken.None);
        Assert.Equal(1, (await words.GetReviewAsync(word.Id, ReviewDirection.Forward, CancellationToken.None))!.Box);

        await words.DeleteAsync(word.Id, word.OwnerId, CancellationToken.None);
        Assert.Equal(UpdateResult.NotFound, await words.UpdateAsync(stale, false, CancellationToken.None));
    }

    private async Task<Word> AddWordAsync(string ukrainian, string? translation, string? sentence = null)
    {
        using var scope = factory.Services.CreateScope();
        var word = new Word { OwnerId = Guid.NewGuid(), Ukrainian = ukrainian, Translation = translation, Sentence = sentence, CreatedAt = DateTime.UtcNow };
        await scope.ServiceProvider.GetRequiredService<IWordRepository>().AddAsync(word, CancellationToken.None);
        return word;
    }

    private async Task<FakeTranslator> ProcessAsync(int wordId, string translation, FakeSentences? sentences = null)
    {
        using var scope = factory.Services.CreateScope();
        var translator = new FakeTranslator(translation);
        var processor = new WordProcessor(
            scope.ServiceProvider.GetRequiredService<IWordRepository>(),
            new WordGenerators(translator, new FakeSpeech(), sentences ?? new FakeSentences(null)),
            factory.Audio, NullLogger<WordProcessor>.Instance);
        await processor.ProcessAsync(wordId, CancellationToken.None);
        return translator;
    }

    private async Task<Word?> GetAsync(int wordId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IWordRepository>().GetAsync(wordId, CancellationToken.None);
    }

    private class FakeTranslator(string translation) : ITranslator
    {
        public List<string> Translated { get; } = [];

        public Task<string> TranslateAsync(string ukrainian, CancellationToken cancellationToken)
        {
            Translated.Add(ukrainian);
            return Task.FromResult(translation);
        }
    }

    private class FakeSentences(ExampleSentence? sentence) : ISentenceGenerator
    {
        public string? Meaning { get; private set; }

        public Task<ExampleSentence?> GenerateAsync(string ukrainian, string? translation, CancellationToken cancellationToken)
        {
            Meaning = translation;
            return Task.FromResult(sentence);
        }
    }

    private class FakeSpeech : ISpeech
    {
        public static readonly byte[] Audio = [1, 2, 3];

        public Task<byte[]> SynthesizeWordAsync(string ukrainian, CancellationToken cancellationToken) => Task.FromResult(Audio);
        public Task<byte[]> SynthesizeSentenceAsync(string ukrainian, CancellationToken cancellationToken) => Task.FromResult(Audio);
    }
}
