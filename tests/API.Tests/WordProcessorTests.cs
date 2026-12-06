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

    private async Task<Word> AddWordAsync(string ukrainian, string? translation)
    {
        using var scope = factory.Services.CreateScope();
        var word = new Word { OwnerId = Guid.NewGuid(), Ukrainian = ukrainian, Translation = translation, CreatedAt = DateTime.UtcNow };
        await scope.ServiceProvider.GetRequiredService<IWordRepository>().AddAsync(word, CancellationToken.None);
        return word;
    }

    private async Task<FakeTranslator> ProcessAsync(int wordId, string translation)
    {
        using var scope = factory.Services.CreateScope();
        var translator = new FakeTranslator(translation);
        var processor = new WordProcessor(
            scope.ServiceProvider.GetRequiredService<IWordRepository>(), translator, new FakeSpeech(), factory.Audio,
            NullLogger<WordProcessor>.Instance);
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

    private class FakeSpeech : ISpeech
    {
        public static readonly byte[] Audio = [1, 2, 3];

        public Task<byte[]> SynthesizeAsync(string ukrainian, CancellationToken cancellationToken) => Task.FromResult(Audio);
    }
}
