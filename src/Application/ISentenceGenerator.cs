namespace Application;

public record ExampleSentence(string Ukrainian, string English, string? Form = null);

public interface ISentenceGenerator
{
    /// <summary>Writes a short Ukrainian sentence using the word in the sense of <paramref name="translation"/>.</summary>
    /// <returns>Null when the model gave nothing usable.</returns>
    Task<ExampleSentence?> GenerateAsync(string ukrainian, string? translation, CancellationToken cancellationToken);
}
