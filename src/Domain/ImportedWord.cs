namespace Domain;

/// <summary>A word from an uploaded file, waiting to be added to the owner's words in a batch.</summary>
public class ImportedWord
{
    public int Id { get; set; }
    public Guid OwnerId { get; set; }
    public required string Ukrainian { get; set; }
    public string? Translation { get; set; }
    public List<string> Groups { get; set; } = [];
    public DateTime CreatedAt { get; set; }

    /// <summary>Null while the word is waiting.</summary>
    public DateTime? AddedAt { get; set; }
}
