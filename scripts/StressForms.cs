#:project ../src/Domain

// Builds plain -> stressed rows from the Wiktionary extract of kaikki.org (CC BY-SA) and reports how many words they cover.
// dotnet run scripts/StressForms.cs -- <wiktionary.jsonl> <words.txt> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

const string Source = "https://kaikki.org/dictionary/Ukrainian/kaikki.org-dictionary-Ukrainian.jsonl";
const char Acute = '\u0301';

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/StressForms.cs -- <wiktionary.jsonl> <words.txt> <rows.tsv>");
    return 1;
}

// Self-check: a wrong key or choice would mark words wrongly without any error.
if (Plain("ї\u0301жа") != "їжа" || Plain("ча\u0301й") != "чай"
    || Single(["за\u0301мок", "замо\u0301к"]) is not null || Single(["по\u0301ми\u0301лка"]) is not null
    || Single(["кни\u0301га"]) is null)
{
    throw new InvalidOperationException("Stress self-check failed");
}

var (jsonlPath, wordsPath, rowsPath) = (args[0], args[1], args[2]);
if (!File.Exists(jsonlPath))
{
    Console.WriteLine($"Downloading {Source}");
    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
    using var response = await http.GetAsync(Source, HttpCompletionOption.ResponseHeadersRead);
    response.EnsureSuccessStatusCode();
    // A broken download must not pass for the whole file next time.
    await using (var file = File.Create(jsonlPath + ".part"))
    {
        await response.Content.CopyToAsync(file);
    }

    File.Move(jsonlPath + ".part", jsonlPath);
}

var all = new Dictionary<string, HashSet<string>>();
var canonical = new Dictionary<string, HashSet<string>>();
var token = new Regex(@"^[а-щьюяєіїґ'\-\u0301]+$");

foreach (var line in File.ReadLines(jsonlPath))
{
    using var entry = JsonDocument.Parse(line);
    // A town or surname stressed its own way would leave an everyday word unmarked (Новий Буг, новий).
    if (entry.RootElement.TryGetProperty("pos", out var pos) && pos.GetString() == "name"
        || !entry.RootElement.TryGetProperty("forms", out var forms))
    {
        continue;
    }

    foreach (var form in forms.EnumerateArray())
    {
        var isCanonical = form.TryGetProperty("tags", out var tags)
            && tags.EnumerateArray().Any(t => t.GetString() == "canonical");

        foreach (var part in form.GetProperty("form").GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var stressed = Word.UnifyApostrophes(part).ToLowerInvariant().Replace("\u0300", "").Normalize();
            if (!token.IsMatch(stressed) || !stressed.Contains(Acute))
            {
                continue;
            }

            var plain = Plain(stressed);
            Add(all, plain, stressed);
            if (isCanonical)
            {
                Add(canonical, plain, stressed);
            }
        }
    }
}

var rows = all
    .Where(p => Single(p.Value) is not null)
    .OrderBy(p => p.Key, StringComparer.Ordinal)
    .Select(p => $"{p.Key}\t{Single(p.Value)}")
    .ToList();
File.WriteAllLines(rowsPath, rows);
Console.WriteLine($"{all.Count} forms, {rows.Count} unambiguous rows written to {rowsPath}");

var words = File.ReadLines(wordsPath)
    .SelectMany(l => Regex.Matches(Word.UnifyApostrophes(l.Normalize()), @"[\p{L}\p{M}'\-]+"))
    .Select(m => Plain(m.Value.ToLowerInvariant()))
    .Distinct()
    .ToList();

var groups = words.ToLookup(w =>
    w.Count("аеєиіїоуюя".Contains) < 2 ? "one vowel, no mark needed"
    : !all.TryGetValue(w, out var variants) ? "unknown"
    : Single(variants) is null ? "ambiguous"
    : "marked");

Console.WriteLine($"\n{words.Count} distinct words in {wordsPath}");
foreach (var group in groups.OrderByDescending(g => g.Count()))
{
    Console.WriteLine($"  {group.Count(),5}  {group.Key}");
}

Console.WriteLine($"\nUnknown: {string.Join(", ", groups["unknown"])}");
Console.WriteLine($"Ambiguous: {string.Join(", ", groups["ambiguous"].Select(w => $"{w} ({string.Join(" / ", all[w])})"))}");
var byHeadword = groups["ambiguous"].Count(w => canonical.TryGetValue(w, out var v) && Single(v) is not null);
Console.WriteLine($"Ambiguous words that headwords alone would settle: {byHeadword}");
return 0;

// Only the stress accents go: й and ї also decompose, and their marks must stay.
static string Plain(string text) =>
    text.Normalize(NormalizationForm.FormD).Replace("\u0300", "").Replace("\u0301", "").Normalize();

static void Add(Dictionary<string, HashSet<string>> map, string plain, string stressed)
{
    if (!map.TryGetValue(plain, out var variants))
    {
        map[plain] = variants = [];
    }

    variants.Add(stressed);
}

// Two marks in one word means either stress will do, so it stays unmarked too; a hyphenated word has one per part.
static string? Single(HashSet<string> variants) =>
    variants.Count == 1 && variants.First() is var v && (v.Contains('-') || v.Count(c => c == Acute) == 1) ? v : null;
