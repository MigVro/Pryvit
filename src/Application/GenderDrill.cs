using Domain;

namespace Application;

public static class GenderDrill
{
    /// <summary>"My" in the gender of the noun; NounGenders never holds Plural.</summary>
    public static string Possessive(AdjectiveGender gender) => gender switch
    {
        AdjectiveGender.Masculine => "мій",
        AdjectiveGender.Feminine => "моя",
        AdjectiveGender.Neuter => "моє",
        _ => throw new ArgumentOutOfRangeException(nameof(gender), gender, "Not a noun gender."),
    };
}
