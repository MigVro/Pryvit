using Microsoft.Extensions.Logging;
using Domain;

namespace Application;

/// <summary>The external services that produce a word's missing content.</summary>
public record WordGenerators(ITranslator Translator, ISpeech Speech, ISentenceGenerator Sentences);

/// <summary>Fills in what a new word is missing: translation, audio and an example sentence with its translation. Safe to run twice for the same word.</summary>
public class WordProcessor(
    IWordRepository words, WordGenerators generators, IAudioStore audio, ILogger<WordProcessor> logger)
{
    public async Task ProcessAsync(int wordId, CancellationToken cancellationToken)
    {
        var word = await words.GetAsync(wordId, cancellationToken);
        if (word is null)
        {
            logger.LogWarning("Word {WordId} no longer exists; nothing to process", wordId);
            return;
        }

        var meaning = word.Translation;
        if (word.Translation is null)
        {
            var translation = (await generators.Translator.TranslateAsync(word.Ukrainian, cancellationToken)).Trim();
            // Retrying won't make it shorter; leave the word untranslated rather than failing it into the poison queue.
            if (translation.Length is 0 or > Word.MaxTextLength)
            {
                logger.LogWarning("Translation of word {WordId} is empty or too long ({Length} chars); skipped",
                    wordId, translation.Length);
            }
            else
            {
                await words.SetTranslationAsync(wordId, word.Ukrainian, translation, cancellationToken);
                meaning = translation;
                logger.LogInformation("Translated word {WordId}", wordId);
            }
        }

        if (word.AudioBlobName is null)
        {
            // shortcut: the name ignores the text, so two workers on one edited word could overwrite new audio
            // with old; name the blob by text too before allowing more than one worker replica.
            var blobName = $"{wordId}.mp3";
            await audio.SaveAsync(blobName, await generators.Speech.SynthesizeWordAsync(word.Ukrainian, cancellationToken), cancellationToken);
            await words.SetAudioAsync(wordId, word.Ukrainian, blobName, cancellationToken);
            logger.LogInformation("Generated audio for word {WordId}", wordId);
        }

        // Last, so a failing sentence never holds back the translation or the word's audio.
        var sentence = word.Sentence;
        if (sentence is null)
        {
            var example = await generators.Sentences.GenerateAsync(word.Ukrainian, meaning, cancellationToken);
            if (example is null
                || example.Ukrainian.Length is 0 or > Word.MaxSentenceLength
                || example.English.Length is 0 or > Word.MaxSentenceLength)
            {
                logger.LogWarning("No usable sentence for word {WordId} (lengths {Length}, {TranslationLength}); skipped",
                    wordId, example?.Ukrainian.Length, example?.English.Length);
                await words.SetProcessedAsync(wordId, word.Ukrainian, DateTime.UtcNow, cancellationToken);
                return;
            }

            // An unusable form costs only the gap for inflected words, so the sentence is kept.
            if (example.Form is { } form
                && (form.Length is 0 or > Word.MaxTextLength
                    || !example.Ukrainian.Contains(form, StringComparison.OrdinalIgnoreCase)))
            {
                logger.LogWarning("Word form of word {WordId} is not usable ({Length} chars); skipped", wordId, form.Length);
                example = example with { Form = null };
            }

            await words.SetSentenceAsync(wordId, word.Ukrainian, example, cancellationToken);
            sentence = example.Ukrainian;
            logger.LogInformation("Generated sentence for word {WordId}", wordId);
        }
        // A sentence the word was added with has no translation yet.
        else if (word.SentenceTranslation is null)
        {
            var translation = (await generators.Translator.TranslateAsync(sentence, cancellationToken)).Trim();
            if (translation.Length is 0 or > Word.MaxSentenceLength)
            {
                logger.LogWarning("Sentence translation of word {WordId} is empty or too long ({Length} chars); skipped",
                    wordId, translation.Length);
            }
            else
            {
                await words.SetSentenceTranslationAsync(wordId, sentence, translation, cancellationToken);
                logger.LogInformation("Translated sentence of word {WordId}", wordId);
            }
        }

        if (word.SentenceAudioBlobName is null)
        {
            // shortcut: like the word's audio, the name ignores the text; see above.
            var blobName = $"{wordId}-sentence.mp3";
            await audio.SaveAsync(blobName, await generators.Speech.SynthesizeSentenceAsync(sentence, cancellationToken), cancellationToken);
            await words.SetSentenceAudioAsync(wordId, sentence, blobName, cancellationToken);
            logger.LogInformation("Generated sentence audio for word {WordId}", wordId);
        }

        await words.SetProcessedAsync(wordId, word.Ukrainian, DateTime.UtcNow, cancellationToken);
    }
}
