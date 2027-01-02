using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using System.Text;
using Application;
using Domain;

namespace API.Controllers;

// No [Authorize] needed: the fallback policy in Program.cs protects it.
[ApiController]
[Route("words")]
public class WordsController(
    IWordRepository words, IWordQueue queue, IAudioStore audio, TimeProvider clock, ILogger<WordsController> logger)
    : ControllerBase
{
    private const int ReviewSessionSize = 20;
    private const int MaxImportSize = 5000;

    // Sentence is where the user found the word. It has no length limit here: a too long one is dropped, not refused.
    public record AddWordRequest(
        [Required, MaxLength(Word.MaxTextLength)] string Ukrainian,
        [MaxLength(Word.MaxTextLength)] string? Translation,
        string? Sentence = null,
        string[]? Groups = null);

    public record EditWordRequest(
        [Required, MaxLength(Word.MaxTextLength)] string Ukrainian,
        [MaxLength(Word.MaxTextLength)] string? Translation,
        // Null leaves the word's groups as they are.
        string[]? Groups = null);

    // A word's Sentence is ignored: a file holds only words, translations and groups.
    public record ImportRequest([Required, MaxLength(MaxImportSize)] AddWordRequest[] Words);

    // Added: the words an upload stored; the worker adds them to the list later.
    public record ImportResponse(int Waiting, int Added = 0, int Skipped = 0);

    public record RenameGroupRequest([Required, MaxLength(WordGroup.MaxNameLength)] string Name);

    public record GroupResponse(int Id, string Name);

    // Nullable so a missing value is a 400 instead of "didn't know it".
    public record ReviewRequest(
        [Required] bool? KnewIt,
        // EnumDataType refuses numbers that name no direction.
        [property: JsonConverter(typeof(JsonStringEnumConverter))]
        [Required, EnumDataType(typeof(ReviewDirection))] ReviewDirection? Direction);

    public record WordResponse(int Id, string Ukrainian, string? Translation, DateTime CreatedAt, bool HasAudio,
        string? Sentence, string? SentenceTranslation, bool HasSentenceAudio, bool IsProcessed, string[] Groups,
        string? SentenceForm, string? Stressed,
        // Only in a case drill: the accepted answers, the one to show first.
        string[]? Forms = null,
        // Only in a case or verb drill: the words before the gap.
        string? Frame = null,
        // Only in a verb drill: who the form asked for agrees with.
        [property: JsonConverter(typeof(JsonStringEnumConverter))] VerbSubject? Subject = null,
        // Only in the aspect drill: the word's own aspect, "perfective" or "imperfective".
        string? Aspect = null,
        // Only in an adjective drill: the word after the gap, and the gender it was chosen for.
        string? Noun = null,
        [property: JsonConverter(typeof(JsonStringEnumConverter))] AdjectiveGender? Gender = null);

    public record DrillSentenceResponse(string Sentence, string Translation);

    // Subject is needed in a verb drill only, Gender in an adjective drill only, Frame in the preposition drill only:
    // the card says which was asked.
    public record DrillAudioRequest(
        [Required, EnumDataType(typeof(ReviewDirection))] ReviewDirection? Direction,
        [EnumDataType(typeof(VerbSubject))] VerbSubject? Subject,
        [EnumDataType(typeof(AdjectiveGender))] AdjectiveGender? Gender = null,
        // Must be one of the drill's own, so no other text gets spoken.
        string? Frame = null);

    [HttpGet]
    public async Task<IEnumerable<WordResponse>> List(CancellationToken cancellationToken) =>
        await ToResponsesAsync(await words.ListAsync(OwnerId, cancellationToken), cancellationToken);

    [HttpGet("due")]
    public async Task<ActionResult<IEnumerable<WordResponse>>> Due(
        [Required, EnumDataType(typeof(ReviewDirection))] ReviewDirection? direction, int? groupId,
        CancellationToken cancellationToken)
    {
        // A 404 tells the client that the group it remembered is gone.
        if (groupId is not null
            && (await words.ListGroupsAsync(OwnerId, cancellationToken)).All(g => g.Id != groupId))
        {
            return NotFound();
        }

        var query = new DueWordsQuery(OwnerId, clock.GetUtcNow().UtcDateTime, ReviewSessionSize, groupId, direction!.Value);
        var due = await words.ListDueAsync(query, cancellationToken);
        var responses = await ToResponsesAsync(due, cancellationToken);
        if (query.Tense is { } tense)
        {
            var verbs = (await words.GetVerbFormsAsync(due.Select(w => w.Ukrainian).ToList(), tense, cancellationToken))
                .ToLookup(f => f.Lemma, StringComparer.OrdinalIgnoreCase);
            return Ok(responses.Where(r => Drillable(verbs, r)).Select(r =>
            {
                var subjects = verbs[r.Ukrainian].Select(f => f.Subject).Distinct().ToList();
                var subject = subjects[Random.Shared.Next(subjects.Count)];
                return r with
                {
                    Forms = verbs[r.Ukrainian].Where(f => f.Subject == subject).Select(f => f.Form).ToArray(),
                    Frame = VerbDrill.Pronoun(subject),
                    Subject = subject,
                };
            }));
        }

        if (query.Partner)
        {
            var partners = (await words.GetVerbPartnersAsync(due.Select(w => w.Ukrainian).ToList(), cancellationToken))
                .ToLookup(p => p.Lemma, StringComparer.OrdinalIgnoreCase);
            return Ok(responses.Where(r => Drillable(partners, r)).Select(r => r with
            {
                Forms = partners[r.Ukrainian].Select(p => p.Partner).ToArray(),
                Aspect = partners[r.Ukrainian].First().IsPerfective ? "imperfective" : "perfective",
            }));
        }

        if (query.AdjectiveCase is { } adjectiveCase)
        {
            var adjectives = (await words.GetAdjectiveFormsAsync(
                    due.Select(w => w.Ukrainian).ToList(), adjectiveCase, cancellationToken))
                .ToLookup(f => f.Lemma, StringComparer.OrdinalIgnoreCase);
            return Ok(responses.Where(r => Drillable(adjectives, r)).Select(r =>
            {
                var genders = adjectives[r.Ukrainian].Select(f => f.Gender).Distinct().ToList();
                var gender = genders[Random.Shared.Next(genders.Count)];
                return r with
                {
                    Forms = adjectives[r.Ukrainian].Where(f => f.Gender == gender).Select(f => f.Form).ToArray(),
                    Frame = AdjectiveDrill.Frame(adjectiveCase),
                    Noun = AdjectiveDrill.Noun(adjectiveCase, gender),
                    Gender = gender,
                };
            }));
        }

        if (query.Gender)
        {
            var genders = (await words.GetNounGendersAsync(due.Select(w => w.Ukrainian).ToList(), cancellationToken))
                .ToLookup(n => n.Lemma, n => n.Gender, StringComparer.OrdinalIgnoreCase);
            return Ok(responses.Where(r => Drillable(genders, r))
                .Select(r => r with { Forms = [GenderDrill.Possessive(genders[r.Ukrainian].First())] }));
        }

        if (query.Declension)
        {
            var lemmas = due.Select(w => w.Ukrainian).ToList();
            var genders = (await words.GetNounGendersAsync(lemmas, cancellationToken))
                .ToLookup(n => n.Lemma, n => n.Gender, StringComparer.OrdinalIgnoreCase);
            var genitives = (await words.GetNounFormsAsync(
                    lemmas, GrammaticalCase.Genitive, GrammaticalNumber.Singular, cancellationToken))
                .ToLookup(f => f.Lemma, f => f.Form, StringComparer.OrdinalIgnoreCase);
            // shortcut: a noun without a group (декотрі, declined like adjectives) still takes a place among the due
            // ones; filter in the query if someone's list holds many.
            return Ok(responses.Where(r => Drillable(genders, r) && Drillable(genitives, r))
                .Select(r => (Card: r, Group: DeclensionDrill.Group(
                    r.Ukrainian, genders[r.Ukrainian].First(), genitives[r.Ukrainian].ToList())))
                .Where(c => c.Group is not null)
                .Select(c => c.Card with { Forms = [c.Group!] }));
        }

        if (query.Preposition)
        {
            var singulars = (await words.GetSingularNounFormsAsync(
                    due.Select(w => w.Ukrainian).ToList(), cancellationToken))
                .ToLookup(f => f.Lemma, StringComparer.OrdinalIgnoreCase);
            return Ok(responses.Where(r => Drillable(singulars, r)).Select(r =>
            {
                var askable = PrepositionDrill.Frames.Where(p => singulars[r.Ukrainian].Any(f => f.Case == p.Case)).ToList();
                var (frame, asked) = askable[Random.Shared.Next(askable.Count)];
                return r with
                {
                    Forms = singulars[r.Ukrainian].Where(f => f.Case == asked).Select(f => f.Form).ToArray(),
                    Frame = frame,
                };
            }));
        }

        if (query.Numeral)
        {
            var lemmas = due.Select(w => w.Ukrainian).ToList();
            var nominatives = (await words.GetNounFormsAsync(
                    lemmas, GrammaticalCase.Nominative, GrammaticalNumber.Plural, cancellationToken))
                .ToLookup(f => f.Lemma, f => f.Form, StringComparer.OrdinalIgnoreCase);
            var genitives = (await words.GetNounFormsAsync(
                    lemmas, GrammaticalCase.Genitive, GrammaticalNumber.Plural, cancellationToken))
                .ToLookup(f => f.Lemma, f => f.Form, StringComparer.OrdinalIgnoreCase);
            return Ok(responses.Where(r => Drillable(nominatives, r) && Drillable(genitives, r)).Select(r =>
            {
                var number = NumeralDrill.Number();
                var forms = NumeralDrill.PluralCase(number) switch
                {
                    // The stress after 2-4 can differ from the plural's (сестри), so none is shown.
                    GrammaticalCase.Nominative => nominatives[r.Ukrainian].Select(f => f.Replace("\u0301", "")),
                    GrammaticalCase.Genitive => genitives[r.Ukrainian],
                    _ => [r.Ukrainian],
                };
                return r with { Forms = forms.ToArray(), Frame = number.ToString() };
            }));
        }

        if (query.Case is not { } grammaticalCase)
        {
            return Ok(responses);
        }

        var forms = (await words.GetNounFormsAsync(
                due.Select(w => w.Ukrainian).ToList(), grammaticalCase, query.Number, cancellationToken))
            // Ignoring case, as the database matched them.
            .ToLookup(f => f.Lemma, f => f.Form, StringComparer.OrdinalIgnoreCase);
        return Ok(responses.Select(r => r with
        {
            Forms = forms[r.Ukrainian].ToArray(),
            Frame = CaseDrill.Frame(grammaticalCase, r.Id),
        }));
    }

    [HttpPost("{id:int}/review")]
    public async Task<IActionResult> Review(int id, ReviewRequest request, CancellationToken cancellationToken)
    {
        var word = await words.GetAsync(id, cancellationToken);
        if (word is null || word.OwnerId != OwnerId)
        {
            return NotFound();
        }

        var direction = request.Direction!.Value;
        var review = await words.GetReviewAsync(id, direction, cancellationToken)
            ?? new WordReview { WordId = id, Direction = direction };
        review.Review(request.KnewIt!.Value, clock.GetUtcNow().UtcDateTime);
        await words.SaveReviewAsync(review, cancellationToken);
        logger.LogInformation("Word {WordId} reviewed {Direction}, now in box {ReviewBox}", id, direction, review.Box);
        return NoContent();
    }

    [HttpPost("{id:int}/review-again")]
    public async Task<IActionResult> ReviewAgain(int id, CancellationToken cancellationToken)
    {
        if (!await words.MakeDueAsync(id, OwnerId, cancellationToken))
        {
            return NotFound();
        }

        logger.LogInformation("Word {WordId} made due again", id);
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> Add(AddWordRequest request, CancellationToken cancellationToken)
    {
        var sentence = string.IsNullOrWhiteSpace(request.Sentence) ? null : request.Sentence.Trim();
        if (sentence?.Length > Word.MaxSentenceLength)
        {
            logger.LogInformation("Source sentence of {Length} chars is too long; one will be generated", sentence.Length);
            sentence = null;
        }

        var groups = CleanGroupNames(request.Groups ?? []);
        if (groups is null)
        {
            return GroupNameTooLong();
        }

        var word = new Word
        {
            OwnerId = OwnerId,
            Ukrainian = Word.UnifyApostrophes(request.Ukrainian.Trim()),
            Translation = string.IsNullOrWhiteSpace(request.Translation) ? null : request.Translation.Trim(),
            Sentence = sentence,
            Groups = groups.Select(name => new WordGroup { OwnerId = OwnerId, Name = name }).ToList(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };

        if (!await words.AddAsync(word, cancellationToken))
        {
            logger.LogInformation("Word {Ukrainian} already exists for owner {OwnerId}", word.Ukrainian, word.OwnerId);
            return Conflict();
        }

        await TryEnqueueAsync(word.Id, CancellationToken.None);

        return StatusCode(StatusCodes.Status201Created, (await ToResponsesAsync([word], CancellationToken.None))[0]);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Edit(int id, EditWordRequest request, CancellationToken cancellationToken)
    {
        var word = await words.GetAsync(id, cancellationToken);
        if (word is null || word.OwnerId != OwnerId)
        {
            return NotFound();
        }

        var groups = request.Groups is null ? null : CleanGroupNames(request.Groups);
        if (request.Groups is not null && groups is null)
        {
            return GroupNameTooLong();
        }

        var isNewWord = word.Edit(Word.UnifyApostrophes(request.Ukrainian.Trim()),
            string.IsNullOrWhiteSpace(request.Translation) ? null : request.Translation.Trim());

        var result = await words.UpdateAsync(word, isNewWord, cancellationToken);
        if (result == UpdateResult.NotFound)
        {
            return NotFound();
        }

        if (result == UpdateResult.Duplicate)
        {
            logger.LogInformation("Word {Ukrainian} already exists for owner {OwnerId}", word.Ukrainian, word.OwnerId);
            return Conflict();
        }

        if (groups is not null && !await words.SetGroupsAsync(word, groups, cancellationToken))
        {
            logger.LogWarning("Word {WordId} was deleted while it was edited; its groups were not saved", word.Id);
            return NotFound();
        }

        logger.LogInformation("Word {WordId} edited", word.Id);

        // Also retries a word whose earlier processing failed.
        if (word.Translation is null || word.AudioBlobName is null || word.SentenceTranslation is null
            || word.SentenceAudioBlobName is null)
        {
            await TryEnqueueAsync(word.Id, CancellationToken.None);
        }

        return Ok((await ToResponsesAsync([word], CancellationToken.None))[0]);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        // Someone else's word is a 404 too, so IDs don't reveal which words exist.
        var word = await words.GetAsync(id, cancellationToken);
        if (word is null || word.OwnerId != OwnerId || !await words.DeleteAsync(id, OwnerId, cancellationToken))
        {
            return NotFound();
        }

        logger.LogInformation("Word {WordId} deleted", id);

        // The row goes first: a failed blob delete leaves an orphan blob, never a word pointing at nothing.
        await TryDeleteAudioAsync(
            new[] { word.AudioBlobName, word.SentenceAudioBlobName }.OfType<string>(), CancellationToken.None);
        return NoContent();
    }

    [HttpDelete]
    public async Task<IActionResult> DeleteAll(CancellationToken cancellationToken)
    {
        var blobNames = await words.DeleteAllAsync(OwnerId, cancellationToken);
        logger.LogInformation("All words and groups of owner {OwnerId} deleted", OwnerId);
        // shortcut: one blob at a time inside the request; queue it if a list grows to thousands of words.
        // Not cancelled with the request: the rows are gone, so nothing else would find these blobs.
        await TryDeleteAudioAsync(blobNames, CancellationToken.None);
        return NoContent();
    }

    [HttpPost("/imports")]
    public async Task<ActionResult<ImportResponse>> Import(ImportRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var imports = new List<ImportedWord>();
        foreach (var word in request.Words)
        {
            var groups = CleanGroupNames(word.Groups ?? []);
            if (groups is null)
            {
                return GroupNameTooLong();
            }

            imports.Add(new ImportedWord
            {
                OwnerId = OwnerId,
                Ukrainian = Word.UnifyApostrophes(word.Ukrainian.Trim()),
                Translation = string.IsNullOrWhiteSpace(word.Translation) ? null : word.Translation.Trim(),
                Groups = groups,
                CreatedAt = now,
            });
        }

        var stored = await words.SaveImportsAsync(OwnerId, imports, cancellationToken);
        logger.LogInformation("Owner {OwnerId} uploaded {Count} words, {Stored} now waiting", OwnerId, imports.Count, stored);
        var waiting = await words.CountWaitingImportsAsync(OwnerId, cancellationToken);
        // Also when nothing new was stored, so uploading again restarts an import that stalled.
        if (waiting > 0)
        {
            try
            {
                await queue.EnqueueImportAsync(TimeSpan.Zero, CancellationToken.None);
            }
            catch (Exception e)
            {
                logger.LogError(e, "The imported words of owner {OwnerId} were saved but could not be queued", OwnerId);
            }
        }

        return new ImportResponse(waiting, stored, imports.Count - stored);
    }

    [HttpGet("/imports")]
    public async Task<ImportResponse> Imports(CancellationToken cancellationToken) =>
        new(await words.CountWaitingImportsAsync(OwnerId, cancellationToken));

    [HttpGet("/groups")]
    public async Task<IEnumerable<GroupResponse>> ListGroups(CancellationToken cancellationToken) =>
        (await words.ListGroupsAsync(OwnerId, cancellationToken)).Select(g => new GroupResponse(g.Id, g.Name));

    [HttpPut("/groups/{id:int}")]
    public async Task<IActionResult> RenameGroup(
        int id, RenameGroupRequest request, CancellationToken cancellationToken)
    {
        var group = new WordGroup { Id = id, OwnerId = OwnerId, Name = request.Name.Trim() };
        var result = await words.RenameGroupAsync(group, cancellationToken);
        if (result == UpdateResult.NotFound)
        {
            return NotFound();
        }

        if (result == UpdateResult.Duplicate)
        {
            logger.LogInformation("Group {Name} already exists for owner {OwnerId}", group.Name, group.OwnerId);
            return Conflict();
        }

        logger.LogInformation("Group {GroupId} renamed", id);
        return NoContent();
    }

    [HttpDelete("/groups/{id:int}")]
    public async Task<IActionResult> DeleteGroup(int id, CancellationToken cancellationToken)
    {
        if (!await words.DeleteGroupAsync(id, OwnerId, cancellationToken))
        {
            return NotFound();
        }

        logger.LogInformation("Group {GroupId} deleted", id);
        return NoContent();
    }

    [HttpPost("/groups/{id:int}/reset")]
    public async Task<IActionResult> ResetGroup(int id, CancellationToken cancellationToken)
    {
        if ((await words.ListGroupsAsync(OwnerId, cancellationToken)).All(g => g.Id != id))
        {
            return NotFound();
        }

        var count = await words.ResetGroupAsync(id, OwnerId, cancellationToken);
        logger.LogInformation("Group {GroupId} reset, {Count} words back to box 0", id, count);
        return NoContent();
    }

    [HttpGet("{id:int}/audio")]
    public Task<IActionResult> Audio(int id, CancellationToken cancellationToken) =>
        StreamAudioAsync(id, word => word.AudioBlobName, cancellationToken);

    [HttpGet("{id:int}/sentence-audio")]
    public Task<IActionResult> SentenceAudio(int id, CancellationToken cancellationToken) =>
        StreamAudioAsync(id, word => word.SentenceAudioBlobName, cancellationToken);

    // For the card once it is answered: the whole sentence and its English.
    [HttpGet("{id:int}/drill-sentence")]
    public async Task<IActionResult> DrillSentence(
        int id, [FromQuery] DrillAudioRequest request, [FromServices] ITranslator translator,
        CancellationToken cancellationToken)
    {
        // The aspect drill asks for a lone verb, not a sentence.
        if (request.Direction == ReviewDirection.VerbAspect)
        {
            return BadRequest();
        }

        var (sentence, error) = await DrillSentenceAsync(id, request, cancellationToken);
        if (sentence is null)
        {
            return error!;
        }

        try
        {
            return Ok(new DrillSentenceResponse(sentence, await translator.TranslateAsync(sentence, cancellationToken)));
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Translating the drill sentence of word {WordId} failed", id);
            return Problem("The sentence couldn't be translated; try again in a minute.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // The sentence is built here, not sent by the client, so nobody can have any text spoken on our quota.
    [HttpGet("{id:int}/drill-audio")]
    public async Task<IActionResult> DrillAudio(
        int id, [FromQuery] DrillAudioRequest request, [FromServices] ISpeech speech,
        CancellationToken cancellationToken)
    {
        var partner = request.Direction == ReviewDirection.VerbAspect;
        var (sentence, error) = await DrillSentenceAsync(id, request, cancellationToken);
        if (sentence is null)
        {
            return error!;
        }

        // Named by the text, so words and users share a recording and a changed frame never plays an old one.
        var blobName = $"drill/{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sentence)))}.mp3";
        if (await audio.OpenAsync(blobName, cancellationToken) is { } stored)
        {
            return File(stored, "audio/mpeg");
        }

        byte[] spoken;
        try
        {
            // A lone word takes the word voice, which reads it right more often.
            spoken = partner
                ? await speech.SynthesizeWordAsync(sentence, cancellationToken)
                : await speech.SynthesizeSentenceAsync(sentence, cancellationToken);
        }
        // Also a token failure or HttpClient's timeout; only the caller giving up is not an error.
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Speaking the drill sentence of word {WordId} failed", id);
            return Problem("The sentence couldn't be spoken; try again in a minute.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        await audio.SaveAsync(blobName, spoken, cancellationToken);
        return File(spoken, "audio/mpeg");
    }

    // Built here from the drill's own parts, for the audio and the text alike.
    private async Task<(string? Sentence, IActionResult? Error)> DrillSentenceAsync(
        int id, DrillAudioRequest request, CancellationToken cancellationToken)
    {
        var direction = request.Direction!.Value;
        var grammaticalCase = CaseDrill.Case(direction);
        var tense = VerbDrill.Tense(direction);
        var partner = direction == ReviewDirection.VerbAspect;
        var adjectiveCase = request.Gender is null ? null : AdjectiveDrill.Case(direction);
        GrammaticalCase? governed = direction == ReviewDirection.Preposition
            ? PrepositionDrill.Frames.Where(p => p.Frame == request.Frame).Select(p => (GrammaticalCase?)p.Case).FirstOrDefault()
            : null;
        var gender = direction == ReviewDirection.Gender;
        if (grammaticalCase is null && adjectiveCase is null && governed is null && !partner && !gender
            && (tense is null || request.Subject is null))
        {
            return (null, BadRequest());
        }

        var word = await words.GetAsync(id, cancellationToken);
        if (word is null || word.OwnerId != OwnerId)
        {
            return (null, NotFound());
        }

        string? frame = null;
        string? noun = null;
        string? form;
        if (partner)
        {
            form = (await words.GetVerbPartnersAsync([word.Ukrainian], cancellationToken)).FirstOrDefault()?.Partner;
        }
        else if (gender)
        {
            frame = "Це";
            noun = word.Ukrainian;
            form = (await words.GetNounGendersAsync([word.Ukrainian], cancellationToken))
                .Select(n => GenderDrill.Possessive(n.Gender)).FirstOrDefault();
        }
        else if (adjectiveCase is { } agreed)
        {
            frame = AdjectiveDrill.Frame(agreed);
            noun = AdjectiveDrill.Noun(agreed, request.Gender!.Value);
            form = (await words.GetAdjectiveFormsAsync([word.Ukrainian], agreed, cancellationToken))
                .FirstOrDefault(f => f.Gender == request.Gender)?.Form;
        }
        else if (governed is { } governedCase)
        {
            frame = request.Frame;
            form = (await words.GetNounFormsAsync(
                [word.Ukrainian], governedCase, GrammaticalNumber.Singular, cancellationToken)).FirstOrDefault()?.Form;
        }
        else if (grammaticalCase is { } askedCase)
        {
            frame = CaseDrill.Frame(askedCase, id);
            form = (await words.GetNounFormsAsync(
                [word.Ukrainian], askedCase, CaseDrill.Number(direction), cancellationToken)).FirstOrDefault()?.Form;
        }
        else
        {
            frame = VerbDrill.Pronoun(request.Subject!.Value);
            form = (await words.GetVerbFormsAsync([word.Ukrainian], tense!.Value, cancellationToken))
                .FirstOrDefault(f => f.Subject == request.Subject)?.Form;
        }

        if (form is null)
        {
            return (null, NotFound());
        }

        // Without the stress mark: how the voice reads it is unchecked.
        var plain = form.Replace("\u0301", "");
        var sentence = partner ? plain : noun is null ? $"{frame} {plain}." : $"{frame} {plain} {noun}.";
        return (sentence, null);
    }

    // SQL's collation may match a lemma that the ordinal lookup doesn't; such a word is left out of the drill.
    private bool Drillable<T>(ILookup<string, T> forms, WordResponse word)
    {
        if (forms.Contains(word.Ukrainian))
        {
            return true;
        }

        logger.LogWarning("Word {WordId} is due but has no drill forms", word.Id);
        return false;
    }

    // Streamed through the API so the storage account stays private and the owner check applies.
    private async Task<IActionResult> StreamAudioAsync(
        int id, Func<Word, string?> blobNameOf, CancellationToken cancellationToken)
    {
        var word = await words.GetAsync(id, cancellationToken);
        // Someone else's word is a 404 too, so IDs don't reveal which words exist.
        if (word is null || word.OwnerId != OwnerId || blobNameOf(word) is not { } blobName)
        {
            return NotFound();
        }

        var stream = await audio.OpenAsync(blobName, cancellationToken);
        if (stream is null)
        {
            logger.LogWarning("Word {WordId} points to audio blob {BlobName} that does not exist", id, blobName);
            return NotFound();
        }

        return File(stream, "audio/mpeg");
    }

    // Trimmed, without blanks and repeats; null when a name is too long.
    private static List<string>? CleanGroupNames(string[] names)
    {
        var cleaned = names
            .Select(name => name?.Trim() ?? "")
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return cleaned.Any(name => name.Length > WordGroup.MaxNameLength) ? null : cleaned;
    }

    private ActionResult GroupNameTooLong()
    {
        ModelState.AddModelError("Groups", $"A group name is at most {WordGroup.MaxNameLength} characters.");
        return ValidationProblem(ModelState);
    }

    private async Task TryDeleteAudioAsync(IEnumerable<string> blobNames, CancellationToken cancellationToken)
    {
        foreach (var blobName in blobNames)
        {
            try
            {
                await audio.DeleteAsync(blobName, cancellationToken);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Audio blob {BlobName} of a deleted word could not be deleted", blobName);
            }
        }
    }

    // The word is saved either way; if the queue fails it just stays without translation and audio.
    private async Task TryEnqueueAsync(int wordId, CancellationToken cancellationToken)
    {
        try
        {
            await queue.EnqueueAsync(wordId, cancellationToken);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Queueing word {WordId} for processing failed", wordId);
        }
    }

    // Entra puts the user's object ID in every access token; without it the token isn't a user token.
    private Guid OwnerId => Guid.Parse(User.FindFirst("oid")?.Value
        ?? throw new InvalidOperationException("Access token has no oid claim."));

    private async Task<List<WordResponse>> ToResponsesAsync(
        IReadOnlyList<Word> list, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string> forms = new Dictionary<string, string>();
        try
        {
            // One lookup for the whole list.
            var keys = list.SelectMany(w => StressForm.Keys(w.Ukrainian)).Distinct().ToList();
            forms = await words.GetStressFormsAsync(keys, cancellationToken);
        }
        // Marks are a bonus: without them the words are still served, and a save isn't reported as failed.
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Looking up stress marks failed");
        }

        return list.Select(word => new WordResponse(word.Id, word.Ukrainian, word.Translation, word.CreatedAt,
                word.AudioBlobName is not null, word.Sentence, word.SentenceTranslation,
                word.SentenceAudioBlobName is not null, word.ProcessedAt is not null,
                word.Groups.Select(g => g.Name).Order().ToArray(), word.SentenceForm,
                StressForm.Mark(word.Ukrainian, forms)))
            .ToList();
    }
}
