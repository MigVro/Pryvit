namespace Domain;

/// <summary>A dictionary row shared by all users: the gender of a noun that has exactly one.</summary>
public class NounGender
{
    public required string Lemma { get; set; }

    /// <summary>Never Plural: plural-only nouns have no gender to ask.</summary>
    public AdjectiveGender Gender { get; set; }
}
