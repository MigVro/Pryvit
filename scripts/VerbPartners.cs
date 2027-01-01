#:project ../src/Domain

// Builds lemma, partner, isPerfective rows from the Wiktionary extract of kaikki.org (CC BY-SA).
// StressForms.cs downloads the extract.
// dotnet run scripts/VerbPartners.cs -- <wiktionary.jsonl> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/VerbPartners.cs -- <wiktionary.jsonl> <rows.tsv>");
    return 1;
}

SelfCheck();

var verbs = new Dictionary<string, List<(string Partner, bool IsPerfective)>>();

foreach (var line in File.ReadLines(args[0]))
{
    using var entry = JsonDocument.Parse(line);
    var root = entry.RootElement;
    if (root.GetProperty("pos").GetString() != "verb" || IsOnlyTagged(root, "form-of", "historical", "obsolete", "archaic")
        || !root.TryGetProperty("head_templates", out var heads))
    {
        continue;
    }

    var lemma = Plain(Clean(root.GetProperty("word").GetString()!));
    var partners = heads.EnumerateArray()
        .SelectMany(h => h.TryGetProperty("expansion", out var text) ? Partners(text.GetString()!) : [])
        .ToList();
    if (lemma.Length > VerbForm.MaxLemmaLength || partners.Count == 0)
    {
        continue;
    }

    if (!verbs.TryGetValue(lemma, out var all))
    {
        verbs[lemma] = all = [];
    }

    all.AddRange(partners);
}

var rows = new List<string>();
var mixed = new List<string>();
foreach (var (lemma, partners) in verbs.OrderBy(v => v.Key, StringComparer.Ordinal))
{
    if (Accepted(lemma, partners) is not { } accepted)
    {
        mixed.Add(lemma);
        continue;
    }

    rows.AddRange(accepted.Select(p => $"{lemma}\t{p.Partner}\t{(p.IsPerfective ? 1 : 0)}"));
}

File.WriteAllLines(args[1], rows);
Console.WriteLine($"{verbs.Count} verbs, {rows.Count} rows written to {args[1]}");
Console.WriteLine($"Skipped, partners of both aspects: {mixed.Count}: {string.Join(", ", mixed)}");
return 0;

static bool IsOnlyTagged(JsonElement entry, params string[] wanted) =>
    entry.GetProperty("senses").EnumerateArray().All(sense => sense.TryGetProperty("tags", out var tags)
        && tags.EnumerateArray().Any(t => wanted.Contains(t.GetString())));

// From a head line such as "чита́ти • (čytáty) impf (perfective прочита́ти)".
static IEnumerable<(string Partner, bool IsPerfective)> Partners(string head) =>
    from Match match in Regex.Matches(head, @"\b(perfective|imperfective) ([^,;()]+)")
    from partner in match.Groups[2].Value.Split(" or ", StringSplitOptions.TrimEntries)
    let clean = Clean(partner)
    where clean.Length <= VerbForm.MaxLength && Regex.IsMatch(Plain(clean), @"^[а-щьюяєіїґ'\-]+$")
    select (clean, match.Groups[1].Value == "perfective");

// Null when the partners are of both aspects: a verb that is both, or two verbs spelled alike (ви́ходити, вихо́дити).
static List<(string Partner, bool IsPerfective)>? Accepted(string lemma, List<(string Partner, bool IsPerfective)> partners) =>
    partners.Select(p => p.IsPerfective).Distinct().Count() > 1
        ? null
        // A partner spelled like the verb itself differs only in stress (наси́пати), which typing can't show.
        : partners.Where(p => Plain(p.Partner) != lemma)
            .GroupBy(p => Plain(p.Partner))
            // A partner stressed two ways stays unmarked, as in StressForms.cs.
            .Select(g => (g.Select(p => p.Partner).Distinct().Count() == 1 ? g.First().Partner : g.Key, g.First().IsPerfective))
            .ToList();

static string Clean(string text) =>
    Word.UnifyApostrophes(text).ToLowerInvariant().Replace("\u0300", "").Trim().Normalize();

// Only the stress accents go: й and ї also decompose, and their marks must stay.
static string Plain(string text) =>
    text.Normalize(NormalizationForm.FormD).Replace("\u0300", "").Replace("\u0301", "").Normalize();

// A wrong partner would mark right answers wrong without any error.
static void SelfCheck()
{
    static string Run(string lemma, params string[] heads) =>
        Accepted(lemma, heads.SelectMany(Partners).ToList()) is { } partners
            ? string.Join(",", partners.Select(p => $"{p.Partner}:{(p.IsPerfective ? "pf" : "impf")}"))
            : "skip";

    var actual = string.Join(" ",
        Run("чекати", "чека́ти • (čekáty) impf (perfective почека́ти or зачека́ти)", "x impf (perfective почека́ти)"),
        Run("прочитати", "прочита́ти • (pročytáty) pf (imperfective чита́ти)"),
        Run("виходити", "x pf (imperfective вихо́джувати)", "x impf (perfective ви́йти)"),
        Run("насипати", "x impf (perfective наси́пати) (transitive)"),
        Run("бути", "бу́ти • (búty) impf"));
    if (actual != "почека\u0301ти:pf,зачека\u0301ти:pf чита\u0301ти:impf skip  ")
    {
        throw new InvalidOperationException($"Verb partner self-check failed: {actual}");
    }
}
