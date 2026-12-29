namespace Domain;

public class WordGroup
{
    public const int MaxNameLength = 50;

    public int Id { get; set; }
    public Guid OwnerId { get; set; }
    public required string Name { get; set; }
}
