#:project ../src/Domain

// Builds lemma, case, number, form, isAlternative rows from the Wiktionary extract of kaikki.org (CC BY-SA).
// StressForms.cs downloads the extract.
// dotnet run scripts/NounForms.cs -- <wiktionary.jsonl> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

const int MaxLength = 50;
const string Ukrainian = @"^[а-щьюяєіїґ'\-]+$";

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/NounForms.cs -- <wiktionary.jsonl> <rows.tsv>");
    return 1;
}

SelfCheck();

var nouns = new Dictionary<string, List<Noun>>();
var verbs = new HashSet<string>();
var token = new Regex(Ukrainian);

foreach (var line in File.ReadLines(args[0]))
{
    using var entry = JsonDocument.Parse(line);
    var root = entry.RootElement;
    var pos = root.GetProperty("pos").GetString();
    var lemma = Plain(Clean(root.GetProperty("word").GetString()!));
    // Inflected forms don't count: ніс "carried" must not cost the noun ніс.
    if (pos == "verb" && !IsOnlyTagged(root, "form-of"))
    {
        verbs.Add(lemma);
    }

    if (pos != "noun" || lemma.Length > MaxLength || !token.IsMatch(lemma) || IsOnlyTagged(root, "historical", "obsolete", "archaic") || Read(root) is not { } noun)
    {
        continue;
    }

    if (!nouns.TryGetValue(lemma, out var entries))
    {
        nouns[lemma] = entries = [];
    }

    entries.Add(noun);
}

var rows = new List<string>();
var asVerb = 0;
GrammaticalCase[] cases =
[
    GrammaticalCase.Accusative, GrammaticalCase.Locative, GrammaticalCase.Genitive, GrammaticalCase.Dative,
    GrammaticalCase.Instrumental, GrammaticalCase.Vocative,
];
// The nominative singular is the word itself, so only its plural is drilled.
var slots = cases.Select(c => (Case: c, Number: GrammaticalNumber.Singular))
    .Concat(cases.Prepend(GrammaticalCase.Nominative).Select(c => (Case: c, Number: GrammaticalNumber.Plural)))
    .ToArray();
var conflicting = slots.ToDictionary(c => c, _ => new List<string>());
foreach (var (lemma, entries) in nouns.OrderBy(n => n.Key, StringComparer.Ordinal))
{
    // A word is matched by its spelling, so мати "to have" would be drilled as a noun.
    if (verbs.Contains(lemma))
    {
        asVerb++;
        continue;
    }

    foreach (var slot in slots)
    {
        if (Accepted(entries, slot) is not { } forms)
        {
            conflicting[slot].Add(lemma);
            continue;
        }

        var name = $"{slot.Case}\t{slot.Number}".ToLowerInvariant();
        rows.AddRange(forms.Where(f => f.Form.Length <= NounForm.MaxLength)
            .Select(f => $"{lemma}\t{name}\t{f.Form}\t{(f.IsAlternative ? 1 : 0)}"));
    }
}

File.WriteAllLines(args[1], rows);
Console.WriteLine($"{nouns.Count} nouns, {rows.Count} rows written to {args[1]}");
Console.WriteLine($"Skipped, also a verb: {asVerb}");
foreach (var ((grammaticalCase, number), lemmas) in conflicting)
{
    Console.WriteLine($"Skipped {grammaticalCase} {number}, conflicting forms: {lemmas.Count}: {string.Join(", ", lemmas)}");
}

return 0;

static bool IsOnlyTagged(JsonElement entry, params string[] wanted) =>
    entry.GetProperty("senses").EnumerateArray().All(sense => sense.TryGetProperty("tags", out var tags)
        && tags.EnumerateArray().Any(t => wanted.Contains(t.GetString())));

// Null when the entry has no singular forms: indeclinable and plural-only nouns.
static Noun? Read(JsonElement entry)
{
    if (!entry.TryGetProperty("forms", out var forms))
    {
        return null;
    }

    var cases = new Dictionary<(GrammaticalCase Case, GrammaticalNumber Number), List<string>>();
    foreach (var form in forms.EnumerateArray())
    {
        if (!form.TryGetProperty("source", out var source) || source.GetString() != "declension"
            || !form.TryGetProperty("tags", out var tags))
        {
            continue;
        }

        var names = tags.EnumerateArray().Select(t => t.GetString()).ToList();
        var value = Clean(form.GetProperty("form").GetString()!);
        GrammaticalNumber? number = names.Contains("singular") ? GrammaticalNumber.Singular
            // Old plurals (лю́де) are listed beside the current ones.
            : names.Contains("plural") && !names.Contains("archaic") ? GrammaticalNumber.Plural
            : null;
        // The extract has a few forms in Latin letters (філм → film).
        if (number is null || value == "-" || !Regex.IsMatch(Plain(value), Ukrainian))
        {
            continue;
        }

        foreach (var grammaticalCase in Enum.GetValues<GrammaticalCase>())
        {
            if (!names.Contains(grammaticalCase.ToString().ToLowerInvariant()))
            {
                continue;
            }

            if (!cases.TryGetValue((grammaticalCase, number.Value), out var values))
            {
                cases[(grammaticalCase, number.Value)] = values = [];
            }

            values.Add(value);
        }
    }

    var isInanimateMasculine = entry.TryGetProperty("head_templates", out var heads)
        && heads.EnumerateArray().Any(h => h.TryGetProperty("expansion", out var text)
            && text.GetString()!.Contains(" m inan "));
    return !cases.Keys.Any(k => k.Number == GrammaticalNumber.Singular && k.Case != GrammaticalCase.Nominative) ? null : new Noun(cases, isInanimateMasculine);
}

// Null when two nouns spelled alike share no form in this case (лев, the lion and the coin).
static List<(string Form, bool IsAlternative)>? Accepted(List<Noun> nouns, (GrammaticalCase Case, GrammaticalNumber Number) slot)
{
    var hasAlternative = slot == (GrammaticalCase.Accusative, GrammaticalNumber.Singular);
    List<string> FormsOf(Noun noun) => noun.Cases.GetValueOrDefault(slot) ?? [];

    var entries = nouns.Where(n => FormsOf(n).Count > 0).ToList();
    if (entries.Count == 0)
    {
        return [];
    }

    var shared = FormsOf(entries[0]).Select(Plain).ToHashSet();
    foreach (var noun in entries.Skip(1))
    {
        shared.IntersectWith(FormsOf(noun).Select(Plain));
    }

    if (shared.Count == 0)
    {
        return null;
    }

    var usual = entries.SelectMany(FormsOf).ToList();
    // Inanimate masculines in -а/-я also take the genitive as an object: написати листа.
    var alternative = entries.Where(n => hasAlternative && n.IsInanimateMasculine)
        .SelectMany(n => n.Cases.GetValueOrDefault((GrammaticalCase.Genitive, GrammaticalNumber.Singular)) ?? [])
        .Where(f => Plain(f).EndsWith('а') || Plain(f).EndsWith('я'));

    return usual.Select(f => (Form: f, IsAlternative: false))
        .Concat(alternative.Select(f => (Form: f, IsAlternative: true)))
        .GroupBy(f => Plain(f.Form))
        // A form stressed two ways stays unmarked, as in StressForms.cs.
        .Select(g => (g.Select(f => f.Form).Distinct().Count() == 1 ? g.First().Form : g.Key, g.All(f => f.IsAlternative)))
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
    static string Run(GrammaticalCase grammaticalCase, params Noun[] entries) =>
        RunSlot((grammaticalCase, GrammaticalNumber.Singular), entries);
    static string RunSlot((GrammaticalCase, GrammaticalNumber) slot, params Noun[] entries) =>
        Accepted([.. entries], slot) is { } forms
            ? string.Join(",", forms.Select(f => f.IsAlternative ? $"({f.Form})" : f.Form))
            : "skip";

    const GrammaticalCase Accusative = GrammaticalCase.Accusative;
    const GrammaticalCase Locative = GrammaticalCase.Locative;
    const GrammaticalCase Genitive = GrammaticalCase.Genitive;
    static Noun Of(bool isInanimateMasculine, params (GrammaticalCase Case, string[] Forms)[] cases) =>
        new(cases.ToDictionary(c => (c.Case, GrammaticalNumber.Singular), c => c.Forms.ToList()), isInanimateMasculine);

    var actual = string.Join(" ",
        Run(Accusative, Of(true, (Accusative, ["лист"]), (Genitive, ["листа\u0301", "ли\u0301сту"]))),
        Run(Accusative, Of(false, (Accusative, ["кота\u0301"]), (Genitive, ["кота\u0301"]))),
        Run(Accusative, Of(true, (Accusative, ["лев"])), Of(false, (Accusative, ["ле\u0301ва"]))),
        Run(Accusative, Of(false, (Accusative, ["за\u0301мок"])), Of(false, (Accusative, ["замо\u0301к"]))),
        // No genitive alternative, and a conflict in one case leaves the other.
        Run(Locative, Of(true, (Genitive, ["стола\u0301"]), (Locative, ["столі\u0301", "столу\u0301"]))),
        Run(Locative, Of(true, (Locative, ["ле\u0301ву"])), Of(false, (Locative, ["ле\u0301вові"]))),
        Run(Accusative, Of(false, (Accusative, ["дім"]), (Locative, ["до\u0301мі"])), Of(false, (Accusative, ["дім"]), (Locative, ["ді\u0301мі"]))),
        Run(Genitive, Of(true, (Genitive, ["стола\u0301", "сто\u0301лу"]))),
        // The object alternative is singular only.
        RunSlot((Accusative, GrammaticalNumber.Plural), new Noun(new()
        {
            [(Accusative, GrammaticalNumber.Plural)] = ["столи\u0301"],
            [(Genitive, GrammaticalNumber.Singular)] = ["стола\u0301"],
        }, true)));
    if (actual != "лист,(листа\u0301) кота\u0301 skip замок столі\u0301,столу\u0301 skip дім стола\u0301,сто\u0301лу столи\u0301")
    {
        throw new InvalidOperationException($"Noun form self-check failed: {actual}");
    }
}

record Noun(Dictionary<(GrammaticalCase Case, GrammaticalNumber Number), List<string>> Cases, bool IsInanimateMasculine);
