namespace Domain;

public class Word
{
    public const int MaxTextLength = 200;
    public const int MaxSentenceLength = 400;

    public int Id { get; set; }
    public Guid OwnerId { get; set; }
    public required string Ukrainian { get; set; }
    public string? Translation { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<WordGroup> Groups { get; set; } = [];
    public string? AudioBlobName { get; set; }
    public string? Sentence { get; set; }
    public string? SentenceTranslation { get; set; }

    /// <summary>The word as the sentence inflects it; null when unknown.</summary>
    public string? SentenceForm { get; set; }
    public string? SentenceAudioBlobName { get; set; }

    /// <summary>Null until the Worker has done all it can for the word, including what it skipped as unusable.</summary>
    public DateTime? ProcessedAt { get; set; }
    public List<WordReview> Reviews { get; set; } = [];

    /// <summary>Keyboards write the apostrophe in п'ять differently; words are stored with one of them.</summary>
    public static string UnifyApostrophes(string text) =>
        text.Replace('’', '\'').Replace('‘', '\'').Replace('ʼ', '\'').Replace('`', '\'');

    /// <summary>A changed word is a new one to learn: it loses its audio and sentence, and saving it drops the review progress. A change of case or apostrophe isn't.
    /// A changed translation, other than in case, also drops a generated sentence: it was written for the old meaning.
    /// Only a sentence with a <see cref="SentenceForm"/> is certainly generated, and not the user's own.</summary>
    /// <returns>True when it is a new word.</returns>
    public bool Edit(string ukrainian, string? translation)
    {
        var isNewWord = !string.Equals(
            UnifyApostrophes(Ukrainian), UnifyApostrophes(ukrainian), StringComparison.OrdinalIgnoreCase);
        var isNewMeaning = SentenceForm is not null
            && !string.Equals(Translation, translation, StringComparison.OrdinalIgnoreCase);
        if (isNewWord)
        {
            AudioBlobName = null;
        }

        if (isNewWord || isNewMeaning)
        {
            Sentence = null;
            SentenceTranslation = null;
            SentenceForm = null;
            SentenceAudioBlobName = null;
            ProcessedAt = null;
        }

        // An emptied translation is made again, so the word isn't done.
        if (translation is null)
        {
            ProcessedAt = null;
        }

        Ukrainian = ukrainian;
        Translation = translation;
        return isNewWord;
    }
}
