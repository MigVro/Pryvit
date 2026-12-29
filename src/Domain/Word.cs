namespace Domain;

public class Word
{
    public const int MaxTextLength = 200;
    public const int MaxSentenceLength = 400;

    // Leitner: the days until the next review after reaching box 1, 2, ...
    private static readonly int[] IntervalDays = [1, 2, 4, 8, 16, 32];

    public int Id { get; set; }
    public Guid OwnerId { get; set; }
    public required string Ukrainian { get; set; }
    public string? Translation { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<WordGroup> Groups { get; set; } = [];
    public string? AudioBlobName { get; set; }
    public string? Sentence { get; set; }
    public string? SentenceTranslation { get; set; }
    public string? SentenceAudioBlobName { get; set; }

    /// <summary>Null until the Worker has done all it can for the word, including what it skipped as unusable.</summary>
    public DateTime? ProcessedAt { get; set; }
    public int ReviewBox { get; set; }

    /// <summary>Null until the first review: a new word is due at once.</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>A changed word is a new one to learn: it loses its audio, sentence and review progress. A change of case isn't.</summary>
    /// <returns>True when it is a new word.</returns>
    public bool Edit(string ukrainian, string? translation)
    {
        var isNewWord = !string.Equals(Ukrainian, ukrainian, StringComparison.OrdinalIgnoreCase);
        if (isNewWord)
        {
            AudioBlobName = null;
            Sentence = null;
            SentenceTranslation = null;
            SentenceAudioBlobName = null;
            ProcessedAt = null;
            ReviewBox = 0;
            DueAt = null;
        }

        Ukrainian = ukrainian;
        Translation = translation;
        return isNewWord;
    }

    public void Review(bool knewIt, DateTime now)
    {
        ReviewBox = knewIt ? Math.Min(ReviewBox + 1, IntervalDays.Length) : 0;
        // From the start of the due day (UTC), so reviewing earlier in the day than last time still finds the word.
        DueAt = knewIt ? now.Date.AddDays(IntervalDays[ReviewBox - 1]) : now;
    }
}
