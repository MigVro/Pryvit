namespace Domain;

// Both are stored as these numbers.
public enum GrammaticalCase { Nominative = 0, Genitive = 1, Dative = 2, Accusative = 3, Instrumental = 4, Locative = 5, Vocative = 6 }

public enum GrammaticalNumber { Singular = 0, Plural = 1 }

/// <summary>A dictionary row shared by all users: one accepted form of a noun, with its stress mark when known.</summary>
public class NounForm
{
    public const int MaxLength = 50;

    public required string Lemma { get; set; }
    public GrammaticalCase Case { get; set; }
    public GrammaticalNumber Number { get; set; }
    public required string Form { get; set; }

    /// <summary>Accepted, but not the form to show.</summary>
    public bool IsAlternative { get; set; }
}
