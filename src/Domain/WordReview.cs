namespace Domain;

// Stored as these numbers, and the AddWordReviews backfill writes them.
public enum ReviewDirection { Forward = 0, Reverse = 1, Listening = 2, Fill = 3, Accusative = 4, Locative = 5, Genitive = 6, Dative = 7, Instrumental = 8, Vocative = 9, PluralNominative = 10, PluralGenitive = 11, PluralDative = 12, PluralAccusative = 13, PluralInstrumental = 14, PluralLocative = 15, PluralVocative = 16, VerbPresent = 17, VerbPast = 18, VerbFuture = 19, VerbAspect = 20, Numeral = 21, AdjectiveNominative = 22, AdjectiveGenitive = 23, AdjectiveDative = 24, AdjectiveAccusative = 25, AdjectiveInstrumental = 26, AdjectiveLocative = 27, Preposition = 28, Gender = 29, Declension = 30 }

/// <summary>A word's progress in one direction. A word without one hasn't been reviewed that way and is due.</summary>
public class WordReview
{
    // Leitner: the days until the next review after reaching box 1, 2, ...
    private static readonly int[] IntervalDays = [1, 2, 4, 8, 16, 32];

    public int WordId { get; set; }
    public ReviewDirection Direction { get; set; }
    public int Box { get; set; }

    /// <summary>Null when the word was made due again.</summary>
    public DateTime? DueAt { get; set; }

    public void Review(bool knewIt, DateTime now)
    {
        Box = knewIt ? Math.Min(Box + 1, IntervalDays.Length) : 0;
        // From the start of the due day (UTC), so reviewing earlier in the day than last time still finds the word.
        DueAt = knewIt ? now.Date.AddDays(IntervalDays[Box - 1]) : now;
    }
}
