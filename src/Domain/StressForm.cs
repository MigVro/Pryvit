using System.Text.RegularExpressions;

namespace Domain;

/// <summary>A dictionary row shared by all users: a lowercase word and its spelling with the stress mark.</summary>
public partial class StressForm
{
    public const int MaxLength = 50;
    private const char Acute = '\u0301';

    public required string Plain { get; set; }
    public required string Stressed { get; set; }

    /// <summary>The <see cref="Plain"/> values to look up for the words in a text.</summary>
    public static IEnumerable<string> Keys(string text) =>
        Token().Matches(text.Normalize()).Select(m => Key(m.Value)).Where(k => k.Length <= MaxLength);

    /// <returns>The text as written, with stress marks added; null when none can be.</returns>
    public static string? Mark(string text, IReadOnlyDictionary<string, string> forms)
    {
        var normalized = text.Normalize();
        var marked = Token().Replace(normalized, match =>
        {
            if (!forms.TryGetValue(Key(match.Value), out var stressed))
            {
                return match.Value;
            }

            // Only the marks are copied, so capitals and the kind of apostrophe stay as written.
            var word = match.Value;
            for (var i = 0; i < stressed.Length; i++)
            {
                if (stressed[i] == Acute)
                {
                    word = word.Insert(i, Acute.ToString());
                }
            }

            return word;
        });
        return marked == normalized ? null : marked;
    }

    private static string Key(string word) => Domain.Word.UnifyApostrophes(word).ToLowerInvariant();

    // A word with a mark already typed stays one token, so it matches no key and is left alone.
    [GeneratedRegex(@"[\p{L}\p{M}'’‘ʼ`\-]+")]
    private static partial Regex Token();
}
