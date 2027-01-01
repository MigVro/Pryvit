using Domain;

namespace Application;

public static class CaseDrill
{
    // Each takes any noun in its case.
    private static readonly Dictionary<GrammaticalCase, string[]> Frames = new()
    {
        [GrammaticalCase.Nominative] = ["Це", "Ось", "Там"],
        [GrammaticalCase.Accusative] = ["Я думаю про", "Ми говоримо про", "Дякую за"],
        [GrammaticalCase.Locative] = ["Все тримається на", "Я зосереджуюся на", "Зупинімося на"],
        [GrammaticalCase.Genitive] = ["Це для", "Я не можу без", "Це залежить від"],
        [GrammaticalCase.Dative] = ["Я довіряю", "Я радію", "Завдяки"],
        [GrammaticalCase.Instrumental] = ["Я пишаюся", "Я цікавлюся", "Я стою перед"],
        [GrammaticalCase.Vocative] = ["Привіт,", "Дякую тобі,", "До побачення,"],
    };

    /// <summary>The case a case drill asks for; null in the word directions.</summary>
    public static GrammaticalCase? Case(ReviewDirection direction) => direction switch
    {
        ReviewDirection.Accusative or ReviewDirection.PluralAccusative => GrammaticalCase.Accusative,
        ReviewDirection.Locative or ReviewDirection.PluralLocative => GrammaticalCase.Locative,
        ReviewDirection.Genitive or ReviewDirection.PluralGenitive => GrammaticalCase.Genitive,
        ReviewDirection.Dative or ReviewDirection.PluralDative => GrammaticalCase.Dative,
        ReviewDirection.Instrumental or ReviewDirection.PluralInstrumental => GrammaticalCase.Instrumental,
        ReviewDirection.Vocative or ReviewDirection.PluralVocative => GrammaticalCase.Vocative,
        ReviewDirection.PluralNominative => GrammaticalCase.Nominative,
        _ => null,
    };

    /// <summary>The number a case drill asks for.</summary>
    public static GrammaticalNumber Number(ReviewDirection direction) =>
        direction is >= ReviewDirection.PluralNominative and <= ReviewDirection.PluralVocative
            ? GrammaticalNumber.Plural
            : GrammaticalNumber.Singular;

    /// <summary>The words before the gap. A word keeps its frame, so the sentence spoken is the one shown.</summary>
    public static string Frame(GrammaticalCase grammaticalCase, int wordId) =>
        Frames[grammaticalCase][wordId % Frames[grammaticalCase].Length];
}
