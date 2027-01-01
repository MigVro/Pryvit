#:project ../src/Domain

// Builds lemma, case, gender, form, isAlternative rows from the Wiktionary extract of kaikki.org (CC BY-SA).
// StressForms.cs downloads the extract.
// dotnet run scripts/AdjectiveForms.cs -- <wiktionary.jsonl> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

const string Ukrainian = @"^[а-щьюяєіїґ'\-]+$";

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/AdjectiveForms.cs -- <wiktionary.jsonl> <rows.tsv>");
    return 1;
}

SelfCheck();

var adjectives = new Dictionary<string, List<Adjective>>();
var token = new Regex(Ukrainian);

foreach (var line in File.ReadLines(args[0]))
{
    using var entry = JsonDocument.Parse(line);
    var root = entry.RootElement;
    if (root.GetProperty("pos").GetString() != "adj" || IsOnlyTagged(root, "form-of", "historical", "obsolete", "archaic"))
    {
        continue;
    }

    var lemma = Plain(Clean(root.GetProperty("word").GetString()!));
    if (lemma.Length > AdjectiveForm.MaxLength || !token.IsMatch(lemma) || Read(root) is not { } adjective)
    {
        continue;
    }

    if (!adjectives.TryGetValue(lemma, out var entries))
    {
        adjectives[lemma] = entries = [];
    }

    entries.Add(adjective);
}

var rows = new List<string>();
// The vocative of an adjective is its nominative, so it isn't drilled.
var slots = Enum.GetValues<GrammaticalCase>()
    .Where(c => c != GrammaticalCase.Vocative)
    .SelectMany(c => Enum.GetValues<AdjectiveGender>().Select(g => (Case: c, Gender: g)))
    .ToArray();
var conflicting = new SortedSet<string>(StringComparer.Ordinal);
foreach (var (lemma, entries) in adjectives.OrderBy(a => a.Key, StringComparer.Ordinal))
{
    foreach (var slot in slots)
    {
        if (Accepted(entries, slot) is not { } forms)
        {
            conflicting.Add(lemma);
            continue;
        }

        var name = $"{slot.Case}\t{slot.Gender}".ToLowerInvariant();
        rows.AddRange(forms.Where(f => f.Form.Length <= AdjectiveForm.MaxLength)
            .Select(f => $"{lemma}\t{name}\t{f.Form}\t{(f.IsAlternative ? 1 : 0)}"));
    }
}

File.WriteAllLines(args[1], rows);
Console.WriteLine($"{adjectives.Count} adjectives, {rows.Count} rows written to {args[1]}");
Console.WriteLine($"Skipped some slot, conflicting forms: {conflicting.Count}: {string.Join(", ", conflicting)}");

return 0;

static bool IsOnlyTagged(JsonElement entry, params string[] wanted) =>
    entry.GetProperty("senses").EnumerateArray().All(sense => sense.TryGetProperty("tags", out var tags)
        && tags.EnumerateArray().Any(t => wanted.Contains(t.GetString())));

// Null when the entry has no declension.
static Adjective? Read(JsonElement entry)
{
    if (!entry.TryGetProperty("forms", out var forms))
    {
        return null;
    }

    var slots = new Dictionary<(GrammaticalCase, AdjectiveGender), List<string>>();
    foreach (var form in forms.EnumerateArray())
    {
        if (!form.TryGetProperty("source", out var source) || source.GetString() != "declension"
            || !form.TryGetProperty("tags", out var tags))
        {
            continue;
        }

        var names = tags.EnumerateArray().Select(t => t.GetString()!).ToHashSet();
        var value = Clean(form.GetProperty("form").GetString()!);
        if (names.Overlaps(["archaic", "obsolete"]) || !Regex.IsMatch(Plain(value), Ukrainian))
        {
            continue;
        }

        foreach (var slot in Slots(names))
        {
            if (!slots.TryGetValue(slot, out var values))
            {
                slots[slot] = values = [];
            }

            values.Add(value);
        }
    }

    return slots.Count == 0 ? null : new Adjective(slots);
}

// One form can stand for several genders (ново́го, masculine and neuter).
static IEnumerable<(GrammaticalCase, AdjectiveGender)> Slots(HashSet<string> names) =>
    from grammaticalCase in Enum.GetValues<GrammaticalCase>()
    where names.Contains(grammaticalCase.ToString().ToLowerInvariant())
        // The accusative before a person or animal isn't drilled.
        && !(grammaticalCase == GrammaticalCase.Accusative && names.Contains("animate"))
    from gender in Enum.GetValues<AdjectiveGender>()
    where names.Contains(gender.ToString().ToLowerInvariant())
    select (grammaticalCase, gender);

// Null when two adjectives spelled alike share no form here.
static List<(string Form, bool IsAlternative)>? Accepted(List<Adjective> adjectives, (GrammaticalCase, AdjectiveGender) slot)
{
    List<string> FormsOf(Adjective adjective) => adjective.Slots.GetValueOrDefault(slot) ?? [];

    var entries = adjectives.Where(a => FormsOf(a).Count > 0).ToList();
    if (entries.Count == 0)
    {
        return [];
    }

    var shared = FormsOf(entries[0]).Select(Plain).ToHashSet();
    foreach (var adjective in entries.Skip(1))
    {
        shared.IntersectWith(FormsOf(adjective).Select(Plain));
    }

    if (shared.Count == 0)
    {
        return null;
    }

    // The first listed is the usual one (новому, not новім).
    return entries.SelectMany(FormsOf)
        .GroupBy(Plain)
        // A form stressed two ways stays unmarked, as in StressForms.cs.
        .Select((g, i) => (g.Distinct().Count() == 1 ? g.First() : g.Key, i > 0))
        .ToList();
}

static string Clean(string text) =>
    Word.UnifyApostrophes(text).ToLowerInvariant().Replace("\u0300", "").Normalize();

// Only the stress accents go: й and ї also decompose, and their marks must stay.
static string Plain(string text) =>
    text.Normalize(NormalizationForm.FormD).Replace("\u0300", "").Replace("\u0301", "").Normalize();

// A wrong form would mark right answers wrong without any error.
static void SelfCheck()
{
    static Adjective Of(params string[] forms) =>
        new(new() { [(GrammaticalCase.Locative, AdjectiveGender.Neuter)] = [.. forms] });
    static string Run(params Adjective[] entries) =>
        Accepted([.. entries], (GrammaticalCase.Locative, AdjectiveGender.Neuter)) is { } forms
            ? string.Join(",", forms.Select(f => f.IsAlternative ? $"({f.Form})" : f.Form))
            : "skip";

    var actual = string.Join(" ", Run(Of("ново\u0301му", "нові\u0301м")), Run(Of("а"), Of("б")));
    var slots = string.Join(" ",
        Slots(["genitive", "masculine", "neuter", "singular"]).Count(),
        Slots(["accusative", "animate", "masculine", "singular"]).Count(),
        Slots(["nominative", "plural"]).Single());
    if (actual != "ново\u0301му,(нові\u0301м) skip" || slots != "2 0 (Nominative, Plural)")
    {
        throw new InvalidOperationException($"Adjective form self-check failed: {actual} | {slots}");
    }
}

record Adjective(Dictionary<(GrammaticalCase, AdjectiveGender), List<string>> Slots);
