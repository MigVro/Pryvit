#:project ../src/Domain

// Builds lemma, gender rows from the Wiktionary extract of kaikki.org (CC BY-SA).
// StressForms.cs downloads the extract.
// dotnet run scripts/NounGenders.cs -- <wiktionary.jsonl> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/NounGenders.cs -- <wiktionary.jsonl> <rows.tsv>");
    return 1;
}

SelfCheck();

var nouns = new Dictionary<string, HashSet<AdjectiveGender>>();
var verbs = new HashSet<string>();
var token = new Regex(@"^[а-щьюяєіїґ'\-]+$");

foreach (var line in File.ReadLines(args[0]))
{
    using var entry = JsonDocument.Parse(line);
    var root = entry.RootElement;
    var pos = root.GetProperty("pos").GetString();
    var lemma = Plain(Word.UnifyApostrophes(root.GetProperty("word").GetString()!).ToLowerInvariant());
    // As in NounForms.cs: inflected forms don't count, and a word is matched by its spelling.
    if (pos == "verb" && !IsOnlyTagged(root, "form-of"))
    {
        verbs.Add(lemma);
    }

    if (pos != "noun" || lemma.Length > NounForm.MaxLength || !token.IsMatch(lemma)
        || IsOnlyTagged(root, "historical", "obsolete", "archaic")
        || !root.TryGetProperty("head_templates", out var heads))
    {
        continue;
    }

    foreach (var head in heads.EnumerateArray())
    {
        if (head.GetProperty("name").GetString() == "uk-noun" && head.TryGetProperty("expansion", out var expansion) && Genders(expansion.GetString()!) is { Length: > 0 } genders)
        {
            if (!nouns.TryGetValue(lemma, out var known))
            {
                nouns[lemma] = known = [];
            }

            known.UnionWith(genders);
        }
    }
}

// Common gender (суддя), and two nouns spelled alike (біль, pain and white thread), have no one answer.
var rows = nouns.Where(n => n.Value.Count == 1 && !verbs.Contains(n.Key))
    .OrderBy(n => n.Key, StringComparer.Ordinal)
    .Select(n => $"{n.Key}\t{n.Value.Single().ToString().ToLowerInvariant()}")
    .ToList();
File.WriteAllLines(args[1], rows);
Console.WriteLine($"{rows.Count} rows written to {args[1]}");
Console.WriteLine($"Skipped, more than one gender: {nouns.Count(n => n.Value.Count > 1)}");
Console.WriteLine($"Skipped, also a verb: {nouns.Count(n => n.Value.Count == 1 && verbs.Contains(n.Key))}");
return 0;

static bool IsOnlyTagged(JsonElement entry, params string[] wanted) =>
    entry.GetProperty("senses").EnumerateArray().All(sense => sense.TryGetProperty("tags", out var tags)
        && tags.EnumerateArray().Any(t => wanted.Contains(t.GetString())));

// The codes after the transliteration: "стіл • (stil) m inan (genitive …)". None for indeclinable and plural-only nouns.
static AdjectiveGender[] Genders(string headword)
{
    var codes = Regex.Match(headword, @"• \([^)]*\) ([^(,]+)");
    if (!codes.Success || headword.Contains("indeclinable"))
    {
        return [];
    }

    return codes.Groups[1].Value.Split(" or ")
        .Select(alternative => alternative.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(parts => parts.Length > 0 && !parts.Contains("pl"))
        .SelectMany(parts => parts[0] switch
        {
            "m" => [AdjectiveGender.Masculine],
            "n" => [AdjectiveGender.Neuter],
            "f" => [AdjectiveGender.Feminine],
            _ => Array.Empty<AdjectiveGender>(),
        })
        .Distinct()
        .ToArray();
}

// Only the stress accents go: й and ї also decompose, and their marks must stay.
static string Plain(string text) =>
    text.Normalize(NormalizationForm.FormD).Replace("\u0300", "").Replace("\u0301", "").Normalize();

// A wrong gender would mark right answers wrong without any error.
static void SelfCheck()
{
    static string Run(string headword) => string.Join(",", Genders(headword));

    var actual = string.Join(";",
        Run("стіл • (stil) m inan (genitive стола́)"),
        Run("вікно́ • (viknó) n inan (genitive вікна́)"),
        Run("соба́ка • (sobáka) m animal or f animal (genitive соба́ки)"),
        Run("две́рі • (dvéri) f inan pl (genitive двере́й)"),
        Run("степ • (step) f inan or f inan pl"),
        Run("кафе́ • (kafé) n inan (indeclinable)"));
    if (actual != "Masculine;Neuter;Masculine,Feminine;;Feminine;")
    {
        throw new InvalidOperationException($"Noun gender self-check failed: {actual}");
    }
}
