#:project ../src/Domain

// Builds lemma, tense, subject, form, isAlternative rows from the Wiktionary extract of kaikki.org (CC BY-SA).
// StressForms.cs downloads the extract.
// dotnet run scripts/VerbForms.cs -- <wiktionary.jsonl> <rows.tsv>

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Domain;

const string Ukrainian = @"^[а-щьюяєіїґ'\-]+$";

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/VerbForms.cs -- <wiktionary.jsonl> <rows.tsv>");
    return 1;
}

SelfCheck();

var verbs = new Dictionary<string, List<Verb>>();
var token = new Regex(Ukrainian);

foreach (var line in File.ReadLines(args[0]))
{
    using var entry = JsonDocument.Parse(line);
    var root = entry.RootElement;
    if (root.GetProperty("pos").GetString() != "verb" || IsOnlyTagged(root, "form-of", "historical", "obsolete", "archaic"))
    {
        continue;
    }

    var lemma = Plain(Clean(root.GetProperty("word").GetString()!));
    if (lemma.Length > VerbForm.MaxLemmaLength || !token.IsMatch(lemma) || Read(root) is not { } verb)
    {
        continue;
    }

    if (!verbs.TryGetValue(lemma, out var entries))
    {
        verbs[lemma] = entries = [];
    }

    entries.Add(verb);
}

var rows = new List<string>();
var slots = Enum.GetValues<VerbTense>()
    .SelectMany(t => Enum.GetValues<VerbSubject>().Select(s => (Tense: t, Subject: s)))
    .ToArray();
var conflicting = Enum.GetValues<VerbTense>().ToDictionary(t => t, _ => new SortedSet<string>(StringComparer.Ordinal));
foreach (var (lemma, entries) in verbs.OrderBy(v => v.Key, StringComparer.Ordinal))
{
    foreach (var slot in slots)
    {
        if (Accepted(lemma, entries, slot) is not { } forms)
        {
            conflicting[slot.Tense].Add(lemma);
            continue;
        }

        var name = $"{slot.Tense}\t{slot.Subject}".ToLowerInvariant();
        rows.AddRange(forms.Where(f => f.Form.Length <= VerbForm.MaxLength)
            .Select(f => $"{lemma}\t{name}\t{f.Form}\t{(f.IsAlternative ? 1 : 0)}"));
    }
}

File.WriteAllLines(args[1], rows);
Console.WriteLine($"{verbs.Count} verbs, {rows.Count} rows written to {args[1]}");
foreach (var (tense, lemmas) in conflicting)
{
    Console.WriteLine($"Skipped {tense}, conflicting forms: {lemmas.Count}: {string.Join(", ", lemmas)}");
}

return 0;

static bool IsOnlyTagged(JsonElement entry, params string[] wanted) =>
    entry.GetProperty("senses").EnumerateArray().All(sense => sense.TryGetProperty("tags", out var tags)
        && tags.EnumerateArray().Any(t => wanted.Contains(t.GetString())));

// Null when the entry has no conjugation.
static Verb? Read(JsonElement entry)
{
    if (!entry.TryGetProperty("forms", out var forms))
    {
        return null;
    }

    var slots = new Dictionary<(VerbTense, VerbSubject), List<string>>();
    var isImperfective = false;
    foreach (var form in forms.EnumerateArray())
    {
        if (!form.TryGetProperty("source", out var source) || source.GetString() != "conjugation"
            || !form.TryGetProperty("tags", out var tags))
        {
            continue;
        }

        var names = tags.EnumerateArray().Select(t => t.GetString()!).ToHashSet();
        var value = Clean(form.GetProperty("form").GetString()!);
        // "-" stands for a missing form; participles, the conditional and the table's notes aren't drilled.
        if (names.Overlaps(["active", "passive", "adverbial", "conditional", "perfect", "archaic", "obsolete", "error-unrecognized-form"])
            || value == "-" || !Regex.IsMatch(Plain(value), Ukrainian) || Slot(names) is not { } slot)
        {
            continue;
        }

        isImperfective |= slot.Tense == VerbTense.Future && names.Contains("imperfective");
        if (!slots.TryGetValue(slot, out var values))
        {
            slots[slot] = values = [];
        }

        // The past plural is listed once for each gender.
        if (!values.Contains(value))
        {
            values.Add(value);
        }
    }

    return slots.Count == 0 ? null : new Verb(slots, isImperfective);
}

static (VerbTense Tense, VerbSubject Subject)? Slot(HashSet<string> names)
{
    var isPlural = names.Contains("plural");
    if (names.Contains("past"))
    {
        VerbSubject? subject = isPlural ? VerbSubject.They
            : names.Contains("masculine") ? VerbSubject.He
            : names.Contains("feminine") ? VerbSubject.She
            : names.Contains("neuter") ? VerbSubject.It
            : null;
        return subject is { } s ? (VerbTense.Past, s) : null;
    }

    VerbTense? tense = names.Contains("present") ? VerbTense.Present : names.Contains("future") ? VerbTense.Future : null;
    VerbSubject? person = names.Contains("first-person") ? (isPlural ? VerbSubject.We : VerbSubject.I)
        : names.Contains("second-person") ? (isPlural ? VerbSubject.YouAll : VerbSubject.You)
        : names.Contains("third-person") ? (isPlural ? VerbSubject.They : VerbSubject.He)
        : null;
    return tense is { } t && person is { } p ? (t, p) : null;
}

// Null when two verbs spelled alike share no form here (наси́пати and насипа́ти in the future).
static List<(string Form, bool IsAlternative)>? Accepted(string lemma, List<Verb> verbs, (VerbTense Tense, VerbSubject Subject) slot)
{
    List<string> FormsOf(Verb verb) => verb.Slots.GetValueOrDefault(slot) ?? [];

    var entries = verbs.Where(v => FormsOf(v).Count > 0).ToList();
    if (entries.Count == 0)
    {
        return [];
    }

    var shared = FormsOf(entries[0]).Select(Plain).ToHashSet();
    foreach (var verb in entries.Skip(1))
    {
        shared.IntersectWith(FormsOf(verb).Select(Plain));
    }

    if (shared.Count == 0)
    {
        return null;
    }

    var listed = entries.SelectMany(FormsOf)
        .GroupBy(Plain)
        // A form stressed two ways stays unmarked, as in StressForms.cs.
        .Select(g => g.Distinct().Count() == 1 ? g.First() : g.Key)
        .ToList();
    // The source lists є beside forms nobody says today (єсть, суть).
    if (lemma == "бути" && slot.Tense == VerbTense.Present)
    {
        listed = listed.Where(f => f == "є").ToList();
    }

    // The full ending is the one to show (дивлюся, not дивлюсь; читаємо, not читаєм); the first listed on a tie.
    var shown = listed.OrderByDescending(f => Plain(f).EndsWith("ся")).ThenByDescending(f => Plain(f).Length).FirstOrDefault();
    var accepted = listed.Select(f => (Form: f, IsAlternative: f != shown)).ToList();
    if (slot.Tense == VerbTense.Future && lemma != "бути" && entries.Any(v => v.IsImperfective))
    {
        string[] auxiliary = ["буду", "будеш", "буде", "буде", "буде", "будемо", "будете", "будуть"];
        accepted.Add(($"{auxiliary[(int)slot.Subject]} {lemma}", true));
    }

    return accepted;
}

static string Clean(string text) =>
    Word.UnifyApostrophes(text).ToLowerInvariant().Replace("\u0300", "").Normalize();

// Only the stress accents go: й and ї also decompose, and their marks must stay.
static string Plain(string text) =>
    text.Normalize(NormalizationForm.FormD).Replace("\u0300", "").Replace("\u0301", "").Normalize();

// A wrong form would mark right answers wrong without any error.
static void SelfCheck()
{
    static Verb Of(bool isImperfective, VerbTense tense, params string[] forms) =>
        new(new() { [(tense, VerbSubject.I)] = [.. forms] }, isImperfective);
    static string Run(string lemma, VerbTense tense, params Verb[] entries) =>
        Accepted(lemma, [.. entries], (tense, VerbSubject.I)) is { } forms
            ? string.Join(",", forms.Select(f => f.IsAlternative ? $"({f.Form})" : f.Form))
            : "skip";

    var actual = string.Join(" ",
        Run("дивитися", VerbTense.Present, Of(true, VerbTense.Present, "дивлю\u0301сь", "дивлю\u0301ся")),
        Run("читати", VerbTense.Future, Of(true, VerbTense.Future, "чита\u0301тиму")),
        Run("дати", VerbTense.Future, Of(false, VerbTense.Future, "дам")),
        Run("бути", VerbTense.Present, Of(true, VerbTense.Present, "є", "єсть")),
        Run("бути", VerbTense.Future, Of(true, VerbTense.Future, "бу\u0301ду")),
        Run("насипати", VerbTense.Future, Of(true, VerbTense.Future, "насипа\u0301тиму"), Of(false, VerbTense.Future, "наси\u0301плю")));
    var slots = string.Join(" ",
        Slot(["past", "plural", "neuter"]), Slot(["present", "third-person", "singular"]), Slot(["present"]) is null);
    if (actual != "(дивлю\u0301сь),дивлю\u0301ся чита\u0301тиму,(буду читати) дам є бу\u0301ду skip"
        || slots != "(Past, They) (Present, He) True")
    {
        throw new InvalidOperationException($"Verb form self-check failed: {actual} | {slots}");
    }
}

record Verb(Dictionary<(VerbTense, VerbSubject), List<string>> Slots, bool IsImperfective);
