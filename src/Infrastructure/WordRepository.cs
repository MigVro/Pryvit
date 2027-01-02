using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Application;
using Domain;

namespace Infrastructure;

public class WordRepository(PryvitDbContext db) : IWordRepository
{
    // SQL Server errors for a duplicate key in a unique index or constraint.
    private static readonly int[] DuplicateKeyErrors = [2601, 2627];

    public async Task<IReadOnlyList<Word>> ListAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Words
            .AsNoTracking()
            .Include(w => w.Groups)
            .Where(w => w.OwnerId == ownerId)
            .OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Word>> ListDueAsync(DueWordsQuery query, CancellationToken cancellationToken)
    {
        var due = db.Words
            .AsNoTracking()
            .Include(w => w.Groups)
            .Where(w => w.OwnerId == query.OwnerId && w.Translation != null
                && !w.Reviews.Any(r => r.Direction == query.Direction && r.DueAt > query.Now));
        if (query.GroupId is { } groupId)
        {
            due = due.Where(w => w.Groups.Any(g => g.Id == groupId));
        }

        // Before the limit, so words that can't be drilled don't fill the session.
        if (query.Case is { } grammaticalCase)
        {
            due = due.Where(w => db.NounForms.Any(f => f.Lemma == w.Ukrainian
                && f.Case == grammaticalCase && f.Number == query.Number));
        }

        if (query.Tense is { } tense)
        {
            due = due.Where(w => db.VerbForms.Any(f => f.Lemma == w.Ukrainian && f.Tense == tense));
        }

        if (query.Partner)
        {
            due = due.Where(w => db.VerbPartners.Any(p => p.Lemma == w.Ukrainian));
        }

        if (query.AdjectiveCase is { } adjectiveCase)
        {
            due = due.Where(w => db.AdjectiveForms.Any(f => f.Lemma == w.Ukrainian && f.Case == adjectiveCase));
        }

        if (query.Gender)
        {
            due = due.Where(w => db.NounGenders.Any(n => n.Lemma == w.Ukrainian));
        }

        if (query.Declension)
        {
            due = due.Where(w => db.NounGenders.Any(n => n.Lemma == w.Ukrainian) && db.NounForms.Any(f =>
                f.Lemma == w.Ukrainian && f.Number == GrammaticalNumber.Singular
                && f.Case == GrammaticalCase.Genitive && !f.IsAlternative));
        }

        if (query.Preposition)
        {
            due = due.Where(w => db.NounForms.Any(f => f.Lemma == w.Ukrainian && f.Number == GrammaticalNumber.Singular
                && f.Case != GrammaticalCase.Vocative && !f.IsAlternative));
        }

        if (query.Numeral)
        {
            due = due.Where(w => !NumeralDrill.LeftOut.Contains(w.Ukrainian)
                && !w.Ukrainian.EndsWith("анин") && !w.Ukrainian.EndsWith("янин")
                && db.NounForms.Any(f => f.Lemma == w.Ukrainian && f.Number == GrammaticalNumber.Plural
                    && f.Case == GrammaticalCase.Nominative && !f.IsAlternative)
                && db.NounForms.Any(f => f.Lemma == w.Ukrainian && f.Number == GrammaticalNumber.Plural
                    && f.Case == GrammaticalCase.Genitive && !f.IsAlternative));
        }

        return await due
            // A new word has waited since it was added, so new words don't crowd out overdue ones.
            .OrderBy(w => w.Reviews.Where(r => r.Direction == query.Direction).Select(r => r.DueAt).FirstOrDefault()
                ?? w.CreatedAt)
            .ThenBy(w => w.Id)
            .Take(query.Limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<WordReview?> GetReviewAsync(
        int wordId, ReviewDirection direction, CancellationToken cancellationToken) =>
        await db.WordReviews
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.WordId == wordId && r.Direction == direction, cancellationToken);

    // shortcut: two first reviews of one word and direction at once fail one with a 500; retry it if seen.
    public async Task SaveReviewAsync(WordReview review, CancellationToken cancellationToken)
    {
        var rows = await db.WordReviews
            .Where(r => r.WordId == review.WordId && r.Direction == review.Direction)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Box, review.Box).SetProperty(r => r.DueAt, review.DueAt),
                cancellationToken);
        if (rows == 0)
        {
            db.WordReviews.Add(review);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<bool> MakeDueAsync(int id, Guid ownerId, CancellationToken cancellationToken)
    {
        if (!await db.Words.AnyAsync(w => w.Id == id && w.OwnerId == ownerId, cancellationToken))
        {
            return false;
        }

        await db.WordReviews
            .Where(r => r.WordId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.DueAt, (DateTime?)null), cancellationToken);
        return true;
    }

    public async Task<int> ResetGroupAsync(int groupId, Guid ownerId, CancellationToken cancellationToken)
    {
        var words = db.Words.Where(w => w.OwnerId == ownerId && w.Groups.Any(g => g.Id == groupId));
        // No row is box 0 and due, so deleting is the reset.
        await db.WordReviews
            .Where(r => words.Any(w => w.Id == r.WordId))
            .ExecuteDeleteAsync(cancellationToken);
        return await words.CountAsync(cancellationToken);
    }

    public async Task<bool> AddAsync(Word word, CancellationToken cancellationToken)
    {
        if (await SameWords(word).AnyAsync(cancellationToken))
        {
            return false;
        }

        word.Groups = await FindOrCreateGroupsAsync(
            word.OwnerId, word.Groups.Select(g => g.Name).ToList(), cancellationToken);
        db.Words.Add(word);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        // A second request can pass the lookup above; the unique index then decides.
        catch (DbUpdateException e) when (e.InnerException is SqlException sql && DuplicateKeyErrors.Contains(sql.Number))
        {
            // The word's new groups too: the next save, which a batch of words makes, would insert them.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<UpdateResult> UpdateAsync(Word word, bool isNewWord, CancellationToken cancellationToken)
    {
        if (await SameWords(word).AnyAsync(w => w.Id != word.Id, cancellationToken))
        {
            return UpdateResult.Duplicate;
        }

        var target = db.Words.Where(w => w.Id == word.Id && w.OwnerId == word.OwnerId);
        try
        {
            // The retrying connection only allows a transaction inside its execution strategy.
            var rows = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                // The same rule as Word.Edit, decided on the stored row so a sentence saved since the word was read
                // isn't lost. Runs first, while the old translation is still there to compare.
                await target.Where(w => w.SentenceForm != null && w.Translation != word.Translation)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(w => w.Sentence, (string?)null)
                            .SetProperty(w => w.SentenceTranslation, (string?)null)
                            .SetProperty(w => w.SentenceForm, (string?)null)
                            .SetProperty(w => w.SentenceAudioBlobName, (string?)null)
                            .SetProperty(w => w.ProcessedAt, (DateTime?)null),
                        cancellationToken);
                var updated = await target.ExecuteUpdateAsync(
                    s =>
                    {
                        s.SetProperty(w => w.Ukrainian, word.Ukrainian).SetProperty(w => w.Translation, word.Translation);
                        if (isNewWord)
                        {
                            s.SetProperty(w => w.AudioBlobName, word.AudioBlobName)
                                .SetProperty(w => w.Sentence, word.Sentence)
                                .SetProperty(w => w.SentenceTranslation, word.SentenceTranslation)
                                .SetProperty(w => w.SentenceForm, word.SentenceForm)
                                .SetProperty(w => w.SentenceAudioBlobName, word.SentenceAudioBlobName)
                                .SetProperty(w => w.ProcessedAt, word.ProcessedAt);
                        }
                        else if (word.Translation is null)
                        {
                            s.SetProperty(w => w.ProcessedAt, (DateTime?)null);
                        }
                    },
                    cancellationToken);
                if (updated > 0 && isNewWord)
                {
                    await db.WordReviews.Where(r => r.WordId == word.Id).ExecuteDeleteAsync(cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
                return updated;
            });
            return rows > 0 ? UpdateResult.Saved : UpdateResult.NotFound;
        }
        // ExecuteUpdate throws the SqlException itself, not a DbUpdateException.
        catch (SqlException e) when (DuplicateKeyErrors.Contains(e.Number))
        {
            return UpdateResult.Duplicate;
        }
    }

    public async Task<IReadOnlyList<WordGroup>> ListGroupsAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.WordGroups
            .AsNoTracking()
            .Where(g => g.OwnerId == ownerId)
            .OrderBy(g => g.Name)
            .ToListAsync(cancellationToken);

    public async Task<UpdateResult> RenameGroupAsync(WordGroup group, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await db.WordGroups
                .Where(g => g.Id == group.Id && g.OwnerId == group.OwnerId)
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.Name, group.Name), cancellationToken);
            return rows > 0 ? UpdateResult.Saved : UpdateResult.NotFound;
        }
        catch (SqlException e) when (DuplicateKeyErrors.Contains(e.Number))
        {
            return UpdateResult.Duplicate;
        }
    }

    public async Task<bool> DeleteGroupAsync(int id, Guid ownerId, CancellationToken cancellationToken) =>
        await db.WordGroups
            .Where(g => g.Id == id && g.OwnerId == ownerId)
            .ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<bool> DeleteAsync(int id, Guid ownerId, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.OwnerId == ownerId)
            .ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<IReadOnlyList<string>> DeleteAllAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var words = db.Words.Where(w => w.OwnerId == ownerId);
        var blobNames = await words
            .Select(w => new { w.AudioBlobName, w.SentenceAudioBlobName })
            .ToListAsync(cancellationToken);
        await words.ExecuteDeleteAsync(cancellationToken);
        // Words first: if this fails, empty groups remain and deleting again removes them.
        await db.WordGroups.Where(g => g.OwnerId == ownerId).ExecuteDeleteAsync(cancellationToken);
        await db.ImportedWords.Where(w => w.OwnerId == ownerId).ExecuteDeleteAsync(cancellationToken);
        return blobNames
            .SelectMany(w => new[] { w.AudioBlobName, w.SentenceAudioBlobName })
            .OfType<string>()
            .ToList();
    }

    public async Task<int> SaveImportsAsync(
        Guid ownerId, IReadOnlyList<ImportedWord> imports, CancellationToken cancellationToken)
    {
        // Case-insensitive, like the unique indexes.
        var owned = (await db.Words.Include(w => w.Groups).Where(w => w.OwnerId == ownerId).ToListAsync(cancellationToken))
            .ToLookup(w => w.Ukrainian, StringComparer.OrdinalIgnoreCase);
        var stored = (await db.ImportedWords.Where(w => w.OwnerId == ownerId).ToListAsync(cancellationToken))
            .GroupBy(w => w.Ukrainian, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        // The rule of SameWords, on rows already loaded.
        static bool SameMeaning(string? first, string? second) =>
            first is null || second is null || string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

        var matches = imports
            .Select(import => (Import: import,
                Words: owned[import.Ukrainian].Where(w => SameMeaning(w.Translation, import.Translation)).ToList()))
            .ToList();
        // Resolved once for the whole file, so a new group shared by several words is created once.
        var names = matches
            .Where(m => m.Words.Count > 0)
            .SelectMany(m => m.Import.Groups)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var groups = (await FindOrCreateGroupsAsync(ownerId, names, cancellationToken))
            .ToDictionary(g => g.Name, StringComparer.OrdinalIgnoreCase);

        var count = 0;
        foreach (var (import, words) in matches)
        {
            // A row without a translation matches every meaning.
            if (words.Count > 0)
            {
                foreach (var word in words)
                {
                    word.Groups.AddRange(import.Groups.Select(name => groups[name]).Except(word.Groups).ToList());
                }

                continue;
            }

            if (!stored.TryGetValue(import.Ukrainian, out var rows))
            {
                stored[import.Ukrainian] = rows = [];
            }

            if (rows.Any(r => r.AddedAt is null && SameMeaning(r.Translation, import.Translation)))
            {
                continue;
            }

            // Added earlier and deleted since. Only the same meaning's row, or it would overwrite another.
            var row = rows.FirstOrDefault(r =>
                string.Equals(r.Translation, import.Translation, StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                db.ImportedWords.Add(import);
                rows.Add(import);
            }
            else
            {
                row.Groups = import.Groups;
                row.AddedAt = null;
            }

            count++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return count;
    }

    public async Task<IReadOnlyList<ImportedWord>> ListWaitingImportsAsync(int limit, CancellationToken cancellationToken) =>
        await db.ImportedWords
            .AsNoTracking()
            .Where(w => w.AddedAt == null)
            .OrderBy(w => w.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<int> CountWaitingImportsAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.ImportedWords.CountAsync(w => w.OwnerId == ownerId && w.AddedAt == null, cancellationToken);

    public async Task SetImportAddedAsync(int importId, DateTime addedAt, CancellationToken cancellationToken) =>
        await db.ImportedWords
            .Where(w => w.Id == importId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.AddedAt, addedAt), cancellationToken);

    public async Task<Word?> GetAsync(int id, CancellationToken cancellationToken) =>
        await db.Words.AsNoTracking().Include(w => w.Groups).FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<string, string>> GetStressFormsAsync(
        IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        await db.StressForms
            .AsNoTracking()
            .Where(f => keys.Contains(f.Plain))
            .ToDictionaryAsync(f => f.Plain, f => f.Stressed, cancellationToken);

    public async Task<IReadOnlyList<NounForm>> GetNounFormsAsync(
        IReadOnlyCollection<string> lemmas, GrammaticalCase grammaticalCase, GrammaticalNumber number,
        CancellationToken cancellationToken) =>
        await db.NounForms
            .AsNoTracking()
            // Alternatives (написати листа) are a verb's object only, and every drill sentence has a preposition.
            .Where(f => lemmas.Contains(f.Lemma) && f.Case == grammaticalCase && f.Number == number
                && !f.IsAlternative)
            .OrderBy(f => f.Form)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VerbForm>> GetVerbFormsAsync(
        IReadOnlyCollection<string> lemmas, VerbTense tense, CancellationToken cancellationToken) =>
        await db.VerbForms
            .AsNoTracking()
            .Where(f => lemmas.Contains(f.Lemma) && f.Tense == tense)
            .OrderBy(f => f.IsAlternative)
            .ThenBy(f => f.Form)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NounForm>> GetSingularNounFormsAsync(
        IReadOnlyCollection<string> lemmas, CancellationToken cancellationToken) =>
        await db.NounForms
            .AsNoTracking()
            .Where(f => lemmas.Contains(f.Lemma) && f.Number == GrammaticalNumber.Singular && !f.IsAlternative)
            .OrderBy(f => f.Form)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AdjectiveForm>> GetAdjectiveFormsAsync(
        IReadOnlyCollection<string> lemmas, GrammaticalCase grammaticalCase, CancellationToken cancellationToken) =>
        await db.AdjectiveForms
            .AsNoTracking()
            .Where(f => lemmas.Contains(f.Lemma) && f.Case == grammaticalCase)
            .OrderBy(f => f.IsAlternative)
            .ThenBy(f => f.Form)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NounGender>> GetNounGendersAsync(
        IReadOnlyCollection<string> lemmas, CancellationToken cancellationToken) =>
        await db.NounGenders
            .AsNoTracking()
            .Where(n => lemmas.Contains(n.Lemma))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VerbPartner>> GetVerbPartnersAsync(
        IReadOnlyCollection<string> lemmas, CancellationToken cancellationToken) =>
        await db.VerbPartners
            .AsNoTracking()
            .Where(p => lemmas.Contains(p.Lemma))
            .OrderBy(p => p.Partner)
            .ToListAsync(cancellationToken);

    public async Task<bool> SetGroupsAsync(Word word, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        var stored = await db.Words
            .Include(w => w.Groups)
            .FirstOrDefaultAsync(w => w.Id == word.Id && w.OwnerId == word.OwnerId, cancellationToken);
        if (stored is null)
        {
            return false;
        }

        var groups = await FindOrCreateGroupsAsync(word.OwnerId, names, cancellationToken);
        stored.Groups.RemoveAll(g => !groups.Contains(g));
        stored.Groups.AddRange(groups.Except(stored.Groups).ToList());
        await db.SaveChangesAsync(cancellationToken);
        word.Groups = stored.Groups;
        return true;
    }

    // The owner's words that count as this one: the same spelling, unless both have a translation and they differ.
    private IQueryable<Word> SameWords(Word word) =>
        db.Words.Where(w => w.OwnerId == word.OwnerId && w.Ukrainian == word.Ukrainian
            && (word.Translation == null || w.Translation == null || w.Translation == word.Translation));

    // shortcut: two requests creating the same new group at once fail one (on add, as a false duplicate word); retry if seen.
    private async Task<List<WordGroup>> FindOrCreateGroupsAsync(
        Guid ownerId, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        if (names.Count == 0)
        {
            return [];
        }

        var groups = await db.WordGroups
            .Where(g => g.OwnerId == ownerId && names.Contains(g.Name))
            .ToListAsync(cancellationToken);
        // Case-insensitive, like the database's unique index.
        groups.AddRange(names
            .Except(groups.Select(g => g.Name), StringComparer.OrdinalIgnoreCase)
            .Select(name => new WordGroup { OwnerId = ownerId, Name = name }));
        return groups;
    }

    public async Task SetTranslationAsync(
        int id, string ukrainian, string translation, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.Ukrainian == ukrainian && w.Translation == null)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.Translation, translation), cancellationToken);

    public async Task SetAudioAsync(
        int id, string ukrainian, string audioBlobName, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.Ukrainian == ukrainian)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.AudioBlobName, audioBlobName), cancellationToken);

    public async Task SetSentenceAsync(
        int id, string ukrainian, ExampleSentence sentence, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.Ukrainian == ukrainian && w.Sentence == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(w => w.Sentence, sentence.Ukrainian)
                    .SetProperty(w => w.SentenceTranslation, sentence.English)
                    .SetProperty(w => w.SentenceForm, sentence.Form),
                cancellationToken);

    public async Task SetSentenceTranslationAsync(
        int id, string sentence, string translation, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.Sentence == sentence && w.SentenceTranslation == null)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.SentenceTranslation, translation), cancellationToken);

    public async Task SetSentenceAudioAsync(
        int id, string sentence, string audioBlobName, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.Sentence == sentence)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.SentenceAudioBlobName, audioBlobName), cancellationToken);

    public async Task SetProcessedAsync(
        int id, string ukrainian, DateTime processedAt, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.Ukrainian == ukrainian)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.ProcessedAt, processedAt), cancellationToken);
}
