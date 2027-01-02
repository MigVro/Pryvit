using Domain;

namespace Application;

public static class DeclensionDrill
{
    /// <summary>The declension group (відміна), I to IV; null for a noun that has none, such as one declined like an adjective.</summary>
    /// <param name="genitives">The genitive singular forms: they tell ім'я and теля (IV) from життя (II).</param>
    public static string? Group(string lemma, AdjectiveGender gender, IReadOnlyCollection<string> genitives)
    {
        var word = lemma.ToLowerInvariant();
        var plain = genitives.Select(f => f.Replace("\u0301", "")).ToList();
        var stem = word[..^1];
        // набережна, набережної; вчений, вченого. Not зброя, зброї.
        if (plain.Any(g => g == stem + "ої" || g == stem + "ьої" || g == stem + "єї" && word.EndsWith('я'))
            || (word.EndsWith("ий") || word.EndsWith("ій") || word.EndsWith('е') || word.EndsWith('є'))
                && plain.Any(g => g.EndsWith("ого")))
        {
            return null;
        }

        var vowelA = word.EndsWith('а') || word.EndsWith('я');
        return gender switch
        {
            AdjectiveGender.Masculine => vowelA ? "I" : "II",
            AdjectiveGender.Feminine when vowelA => "I",
            // A consonant or ь: ніч, сіль.
            AdjectiveGender.Feminine when !"еєиіїоуюь".Contains(word[^1]) || word.EndsWith('ь') => "III",
            AdjectiveGender.Neuter when vowelA && plain.Any(g => g.EndsWith("ати") || g.EndsWith("яти") || g.EndsWith("ені")) => "IV",
            AdjectiveGender.Neuter when word.EndsWith('о') || word.EndsWith('е') || word.EndsWith('є') || word.EndsWith('я') => "II",
            _ => null,
        };
    }
}
