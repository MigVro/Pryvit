using Azure.AI.Translation.Text;
using Application;

namespace Infrastructure;

public class AzureTranslator(TextTranslationClient client) : ITranslator
{
    public async Task<string> TranslateAsync(string ukrainian, CancellationToken cancellationToken)
    {
        var response = await client.TranslateAsync("en", ukrainian, "uk", cancellationToken);
        return response.Value.FirstOrDefault()?.Translations.FirstOrDefault()?.Text
            ?? throw new InvalidOperationException("Translator returned no translation.");
    }
}
