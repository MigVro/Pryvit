namespace Domain;

// Both are stored as these numbers.
public enum VerbTense { Present = 0, Past = 1, Future = 2 }

/// <summary>Who the verb agrees with: я, ти, він, вона, воно, ми, ви, вони. He also stands for the third singular.</summary>
public enum VerbSubject { I = 0, You = 1, He = 2, She = 3, It = 4, We = 5, YouAll = 6, They = 7 }

/// <summary>A dictionary row shared by all users: one accepted form of a verb, with its stress mark when known.</summary>
public class VerbForm
{
    public const int MaxLemmaLength = 50;

    // Room for "будете " before the infinitive.
    public const int MaxLength = 60;

    public required string Lemma { get; set; }
    public VerbTense Tense { get; set; }
    public VerbSubject Subject { get; set; }
    public required string Form { get; set; }

    /// <summary>Accepted, but not the form to show.</summary>
    public bool IsAlternative { get; set; }
}
