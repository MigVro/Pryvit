using Domain;

namespace Application;

public static class NumeralDrill
{
    // After 2-4 these don't take their plural, and neither do nouns ending in -анин or -янин.
    public static readonly string[] LeftOut = ["ім'я", "плем'я", "тім'я", "вим'я"];

    public static int Number() => Random.Shared.Next(2, 101);

    /// <summary>The case of the plural a noun takes after the number; null when it stays the word itself.</summary>
    public static GrammaticalCase? PluralCase(int number) => (number % 100, number % 10) switch
    {
        (>= 11 and <= 14, _) => GrammaticalCase.Genitive,
        (_, 1) => null,
        (_, >= 2 and <= 4) => GrammaticalCase.Nominative,
        _ => GrammaticalCase.Genitive,
    };
}
