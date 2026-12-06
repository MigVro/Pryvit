namespace Domain;

public class Word
{
    public const int MaxTextLength = 200;

    public int Id { get; set; }
    public Guid OwnerId { get; set; }
    public required string Ukrainian { get; set; }
    public string? Translation { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? AudioBlobName { get; set; }
}
