using Domain;

namespace Application;

public static class PrepositionDrill
{
    // The words before the gap and the case they call for. На takes a lead-in, which tells where to from where.
    // в, з and their variants are left out: their spelling follows the next word's sounds.
    public static readonly IReadOnlyList<(string Frame, GrammaticalCase Case)> Frames =
    [
        ("Без", GrammaticalCase.Genitive), ("Для", GrammaticalCase.Genitive), ("До", GrammaticalCase.Genitive),
        ("Біля", GrammaticalCase.Genitive), ("Після", GrammaticalCase.Genitive),
        ("Завдяки", GrammaticalCase.Dative), ("Всупереч", GrammaticalCase.Dative),
        ("Про", GrammaticalCase.Accusative), ("Через", GrammaticalCase.Accusative),
        ("Кладу це на", GrammaticalCase.Accusative),
        ("Над", GrammaticalCase.Instrumental), ("Під", GrammaticalCase.Instrumental),
        ("Перед", GrammaticalCase.Instrumental), ("За", GrammaticalCase.Instrumental),
        ("Це лежить на", GrammaticalCase.Locative), ("При", GrammaticalCase.Locative),
    ];
}
