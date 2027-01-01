using Domain;

namespace Application;

public static class AdjectiveDrill
{
    // Nouns aren't tagged with a gender, so each sentence brings its own, one per AdjectiveGender and in its order.
    // Things only: the stored accusative is the one before a thing.
    private static readonly Dictionary<GrammaticalCase, (string Frame, string[] Nouns)> Sentences = new()
    {
        [GrammaticalCase.Nominative] = ("Це", ["будинок", "місто", "книга", "речі"]),
        [GrammaticalCase.Genitive] = ("Тут немає", ["будинку", "міста", "книги", "речей"]),
        [GrammaticalCase.Dative] = ("Я радію", ["будинку", "місту", "книзі", "речам"]),
        [GrammaticalCase.Accusative] = ("Я бачу", ["будинок", "місто", "книгу", "речі"]),
        [GrammaticalCase.Instrumental] = ("Я пишаюся", ["будинком", "містом", "книгою", "речами"]),
        [GrammaticalCase.Locative] = ("Справа в", ["будинку", "місті", "книзі", "речах"]),
    };

    /// <summary>The case an adjective drill asks for; null in the other directions.</summary>
    public static GrammaticalCase? Case(ReviewDirection direction) => direction switch
    {
        ReviewDirection.AdjectiveNominative => GrammaticalCase.Nominative,
        ReviewDirection.AdjectiveGenitive => GrammaticalCase.Genitive,
        ReviewDirection.AdjectiveDative => GrammaticalCase.Dative,
        ReviewDirection.AdjectiveAccusative => GrammaticalCase.Accusative,
        ReviewDirection.AdjectiveInstrumental => GrammaticalCase.Instrumental,
        ReviewDirection.AdjectiveLocative => GrammaticalCase.Locative,
        _ => null,
    };

    /// <summary>The words before the gap.</summary>
    public static string Frame(GrammaticalCase grammaticalCase) => Sentences[grammaticalCase].Frame;

    /// <summary>The word after the gap.</summary>
    public static string Noun(GrammaticalCase grammaticalCase, AdjectiveGender gender) =>
        Sentences[grammaticalCase].Nouns[(int)gender];
}
