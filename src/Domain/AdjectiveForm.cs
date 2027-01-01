namespace Domain;

// Stored as these numbers. The plural has one form for all genders.
public enum AdjectiveGender { Masculine = 0, Neuter = 1, Feminine = 2, Plural = 3 }

/// <summary>A dictionary row shared by all users: one accepted form of an adjective, with its stress mark when known.</summary>
public class AdjectiveForm
{
    public const int MaxLength = 50;

    public required string Lemma { get; set; }
    public GrammaticalCase Case { get; set; }
    public AdjectiveGender Gender { get; set; }

    /// <summary>The accusative is the one before a thing, not a person or animal.</summary>
    public required string Form { get; set; }

    /// <summary>Accepted, but not the form to show.</summary>
    public bool IsAlternative { get; set; }
}
