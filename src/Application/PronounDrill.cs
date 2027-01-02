using Domain;

namespace Application;

public static class PronounDrill
{
    // The words before the gap. AfterPreposition: a third person pronoun then starts with н (без нього).
    // No first or second person subject, which would clash with its own pronoun (я бачу мене).
    // Перед, над, під and з are left out: before мною they change their spelling.
    public static readonly IReadOnlyDictionary<GrammaticalCase, (string Text, bool AfterPreposition)[]> Frames =
        new Dictionary<GrammaticalCase, (string, bool)[]>
        {
            [GrammaticalCase.Genitive] = [("Без", true), ("Для", true), ("Це залежить від", true)],
            // Завдяки takes no н.
            [GrammaticalCase.Dative] = [("Мама дзвонить", false), ("Тато дякує", false), ("Це завдяки", false)],
            [GrammaticalCase.Accusative] = [("Мама бачить", false), ("Тато чекає на", true), ("Це пісня про", true)],
            [GrammaticalCase.Instrumental] = [("Тато пишається", false), ("Мама стоїть за", true)],
            [GrammaticalCase.Locative] = [("Пальто на", true), ("Все тримається на", true), ("Не кажи цього при", true)],
        };

    public static readonly IReadOnlyList<string> Pronouns =
        ["я", "ти", "він", "вона", "воно", "ми", "ви", "вони"];

    /// <summary>The pronoun as it is written after the frame.</summary>
    public static string Form(string pronoun, GrammaticalCase grammaticalCase, bool afterPreposition)
    {
        // Genitive, dative, accusative, instrumental, locative.
        string[] forms = pronoun switch
        {
            "я" => ["мене", "мені", "мене", "мною", "мені"],
            "ти" => ["тебе", "тобі", "тебе", "тобою", "тобі"],
            "він" or "воно" => afterPreposition
                ? ["нього", "йому", "нього", "ним", "ньому"]
                : ["його", "йому", "його", "ним", "ньому"],
            "вона" => afterPreposition ? ["неї", "їй", "неї", "нею", "ній"] : ["її", "їй", "її", "нею", "ній"],
            "ми" => ["нас", "нам", "нас", "нами", "нас"],
            "ви" => ["вас", "вам", "вас", "вами", "вас"],
            "вони" => afterPreposition ? ["них", "їм", "них", "ними", "них"] : ["їх", "їм", "їх", "ними", "них"],
            _ => throw new ArgumentOutOfRangeException(nameof(pronoun), pronoun, "Not a personal pronoun."),
        };
        return forms[grammaticalCase switch
        {
            GrammaticalCase.Genitive => 0,
            GrammaticalCase.Dative => 1,
            GrammaticalCase.Accusative => 2,
            GrammaticalCase.Instrumental => 3,
            GrammaticalCase.Locative => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(grammaticalCase), grammaticalCase, "Not drilled."),
        }];
    }
}
