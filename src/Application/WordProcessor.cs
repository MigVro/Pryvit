using Microsoft.Extensions.Logging;
using Domain;

namespace Application;

/// <summary>Fills in what a new word is missing: translation and audio. Safe to run twice for the same word.</summary>
public class WordProcessor(
    IWordRepository words, ITranslator translator, ISpeech speech, IAudioStore audio, ILogger<WordProcessor> logger)
{
    public async Task ProcessAsync(int wordId, CancellationToken cancellationToken)
    {
        var word = await words.GetAsync(wordId, cancellationToken);
        if (word is null)
        {
            logger.LogWarning("Word {WordId} no longer exists; nothing to process", wordId);
            return;
        }

        if (word.Translation is null)
        {
            var translation = (await translator.TranslateAsync(word.Ukrainian, cancellationToken)).Trim();
            // Retrying won't make it shorter; leave the word untranslated rather than failing it into the poison queue.
            if (translation.Length is 0 or > Word.MaxTextLength)
            {
                logger.LogWarning("Translation of word {WordId} is empty or too long ({Length} chars); skipped",
                    wordId, translation.Length);
            }
            else
            {
                await words.SetTranslationAsync(wordId, translation, cancellationToken);
                logger.LogInformation("Translated word {WordId}", wordId);
            }
        }

        if (word.AudioBlobName is null)
        {
            var blobName = $"{wordId}.mp3";
            await audio.SaveAsync(blobName, await speech.SynthesizeAsync(word.Ukrainian, cancellationToken), cancellationToken);
            await words.SetAudioAsync(wordId, blobName, cancellationToken);
            logger.LogInformation("Generated audio for word {WordId}", wordId);
        }
    }
}
