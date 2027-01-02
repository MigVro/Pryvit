using Application;
using Domain;

namespace API.Tests;

public class DeclensionDrillTests
{
    [Theory]
    [InlineData("книга", AdjectiveGender.Feminine, "книги", "I")]
    [InlineData("тато", AdjectiveGender.Masculine, "та́та", "II")]
    [InlineData("суддя", AdjectiveGender.Masculine, "судді", "I")]
    [InlineData("зброя", AdjectiveGender.Feminine, "збро́ї", "I")]
    [InlineData("стіл", AdjectiveGender.Masculine, "стола", "II")]
    [InlineData("вікно", AdjectiveGender.Neuter, "вікна", "II")]
    [InlineData("життя", AdjectiveGender.Neuter, "життя", "II")]
    [InlineData("ніч", AdjectiveGender.Feminine, "ночі", "III")]
    [InlineData("сіль", AdjectiveGender.Feminine, "солі", "III")]
    [InlineData("теля", AdjectiveGender.Neuter, "теля́ти", "IV")]
    [InlineData("ім'я", AdjectiveGender.Neuter, "і́мені", "IV")]
    [InlineData("набережна", AdjectiveGender.Feminine, "набережної", null)]
    [InlineData("вчений", AdjectiveGender.Masculine, "вченого", null)]
    public void Group_follows_the_ending_the_gender_and_the_genitive(
        string lemma, AdjectiveGender gender, string genitive, string? group) =>
        Assert.Equal(group, DeclensionDrill.Group(lemma, gender, [genitive]));
}
