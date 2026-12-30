namespace Domain;

/// <summary>A dictionary row shared by all users: a lowercase word and its spelling with the stress mark.</summary>
public class StressForm
{
    public const int MaxLength = 50;

    public required string Plain { get; set; }
    public required string Stressed { get; set; }
}
