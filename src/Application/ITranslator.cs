namespace Application;

public interface ITranslator
{
    /// <summary>Translates Ukrainian text to English.</summary>
    Task<string> TranslateAsync(string ukrainian, CancellationToken cancellationToken);
}
