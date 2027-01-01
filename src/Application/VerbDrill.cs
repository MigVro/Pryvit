using Domain;

namespace Application;

public static class VerbDrill
{
    // In the order of VerbSubject.
    private static readonly string[] Pronouns = ["Я", "Ти", "Він", "Вона", "Воно", "Ми", "Ви", "Вони"];

    /// <summary>The tense a verb drill asks for; null in the other directions.</summary>
    public static VerbTense? Tense(ReviewDirection direction) => direction switch
    {
        ReviewDirection.VerbPresent => VerbTense.Present,
        ReviewDirection.VerbPast => VerbTense.Past,
        ReviewDirection.VerbFuture => VerbTense.Future,
        _ => null,
    };

    public static string Pronoun(VerbSubject subject) => Pronouns[(int)subject];
}
