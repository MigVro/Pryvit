namespace Domain;

/// <summary>A dictionary row shared by all users: a verb of the other aspect that goes with this one.</summary>
public class VerbPartner
{
    public required string Lemma { get; set; }

    /// <summary>With its stress mark when known.</summary>
    public required string Partner { get; set; }

    /// <summary>The partner's aspect; the lemma has the other one.</summary>
    public bool IsPerfective { get; set; }
}
