#:project ../src/Domain

// Builds lemma, case, number, form, isAlternative rows from the Wiktionary extract of kaikki.org (CC BY-SA).
// Accusative singular only, for now. StressForms.cs downloads the extract.
// dotnet run scripts/NounForms.cs -- <wiktionary.jsonl> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

const int MaxLength = 50;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/NounForms.cs -- <wiktionary.jsonl> <rows.tsv>");
    return 1;
}

SelfCheck();

var nouns = new Dictionary<string, List<Noun>>();
var verbs = new HashSet<string>();
var token = new Regex(@"^[а-щьюяєіїґ'\-]+$");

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
var conflicting = new List<string>();
foreach (var (lemma, entries) in nouns.OrderBy(n => n.Key, StringComparer.Ordinal))
{
    // A word is matched by its spelling, so мати "to have" would be drilled as a noun.
    if (verbs.Contains(lemma))
    {
        asVerb++;
        continue;
    }

    if (Accepted(entries) is not { } forms)
    {
        conflicting.Add(lemma);
        continue;
    }

    rows.AddRange(forms.Select(f => $"{lemma}\taccusative\tsingular\t{f.Form}\t{(f.IsAlternative ? 1 : 0)}"));
}

File.WriteAllLines(args[1], rows);
Console.WriteLine($"{nouns.Count} nouns with an accusative singular, {rows.Count} rows written to {args[1]}");
Console.WriteLine($"Skipped, also a verb: {asVerb}");
Console.WriteLine($"Skipped, conflicting forms: {conflicting.Count}: {string.Join(", ", conflicting)}");
return 0;

static bool IsOnlyTagged(JsonElement entry, params string[] wanted) =>
    entry.GetProperty("senses").EnumerateArray().All(sense => sense.TryGetProperty("tags", out var tags)
        && tags.EnumerateArray().Any(t => wanted.Contains(t.GetString())));

// Null when the entry has no accusative singular: indeclinable and plural-only nouns.
static Noun? Read(JsonElement entry)
{
    if (!entry.TryGetProperty("forms", out var forms))
    {
        return null;
    }

    var accusative = new List<string>();
    var genitive = new List<string>();
    foreach (var form in forms.EnumerateArray())
    {
        if (!form.TryGetProperty("source", out var source) || source.GetString() != "declension"
            || !form.TryGetProperty("tags", out var tags))
        {
            continue;
        }

        var names = tags.EnumerateArray().Select(t => t.GetString()).ToList();
        var value = Clean(form.GetProperty("form").GetString()!);
        if (!names.Contains("singular") || value == "-")
        {
            continue;
        }

        if (names.Contains("accusative"))
        {
            accusative.Add(value);
        }

        if (names.Contains("genitive"))
        {
            genitive.Add(value);
        }
    }

    var isInanimateMasculine = entry.TryGetProperty("head_templates", out var heads)
        && heads.EnumerateArray().Any(h => h.TryGetProperty("expansion", out var text)
            && text.GetString()!.Contains(" m inan "));
    return accusative.Count == 0 ? null : new Noun(accusative, genitive, isInanimateMasculine);
}

// Null when two nouns spelled alike share no accusative (лев, the lion and the coin).
static List<(string Form, bool IsAlternative)>? Accepted(List<Noun> entries)
{
    var shared = entries[0].Accusative.Select(Plain).ToHashSet();
    foreach (var noun in entries.Skip(1))
    {
        shared.IntersectWith(noun.Accusative.Select(Plain));
    }

    if (shared.Count == 0)
    {
        return null;
    }

    var usual = entries.SelectMany(n => n.Accusative).ToList();
    // Inanimate masculines in -а/-я also take the genitive as an object: написати листа.
    var alternative = entries.Where(n => n.IsInanimateMasculine)
        .SelectMany(n => n.Genitive)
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
    static string Run(params Noun[] entries) =>
        Accepted([.. entries]) is { } forms
            ? string.Join(",", forms.Select(f => f.IsAlternative ? $"({f.Form})" : f.Form))
            : "skip";

    var actual = string.Join(" ",
        Run(new Noun(["лист"], ["листа\u0301", "ли\u0301сту"], true)),
        Run(new Noun(["кота\u0301"], ["кота\u0301"], false)),
        Run(new Noun(["лев"], [], true), new Noun(["ле\u0301ва"], [], false)),
        Run(new Noun(["за\u0301мок"], [], false), new Noun(["замо\u0301к"], [], false)));
    if (actual != "лист,(листа\u0301) кота\u0301 skip замок")
    {
        throw new InvalidOperationException($"Noun form self-check failed: {actual}");
    }
}

record Noun(List<string> Accusative, List<string> Genitive, bool IsInanimateMasculine);
