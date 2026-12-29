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
                && (w.DueAt == null || w.DueAt <= query.Now));
        if (query.GroupId is { } groupId)
        {
            due = due.Where(w => w.Groups.Any(g => g.Id == groupId));
        }

        return await due
            // A new word has waited since it was added, so new words don't crowd out overdue ones.
            .OrderBy(w => w.DueAt ?? w.CreatedAt).ThenBy(w => w.Id)
            .Take(query.Limit)
            .ToListAsync(cancellationToken);
    }

    public async Task SetReviewAsync(Word word, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == word.Id && w.OwnerId == word.OwnerId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(w => w.ReviewBox, word.ReviewBox).SetProperty(w => w.DueAt, word.DueAt),
                cancellationToken);

    public async Task<bool> MakeDueAsync(int id, Guid ownerId, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.Id == id && w.OwnerId == ownerId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.DueAt, (DateTime?)null), cancellationToken) > 0;

    public async Task<int> ResetGroupAsync(int groupId, Guid ownerId, CancellationToken cancellationToken) =>
        await db.Words
            .Where(w => w.OwnerId == ownerId && w.Groups.Any(g => g.Id == groupId))
            .ExecuteUpdateAsync(
                s => s.SetProperty(w => w.ReviewBox, 0).SetProperty(w => w.DueAt, (DateTime?)null),
                cancellationToken);

    public async Task<bool> AddAsync(Word word, CancellationToken cancellationToken)
    {
        word.Groups = await FindOrCreateGroupsAsync(
            word.OwnerId, word.Groups.Select(g => g.Name).ToList(), cancellationToken);
        db.Words.Add(word);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        // The unique index decides, not a prior lookup: that would race with a second request.
        catch (DbUpdateException e) when (e.InnerException is SqlException sql && DuplicateKeyErrors.Contains(sql.Number))
        {
            db.Entry(word).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<UpdateResult> UpdateAsync(Word word, bool isNewWord, CancellationToken cancellationToken)
    {
        var target = db.Words.Where(w => w.Id == word.Id && w.OwnerId == word.OwnerId);
        try
        {
            var rows = await target.ExecuteUpdateAsync(
                s =>
                {
                    s.SetProperty(w => w.Ukrainian, word.Ukrainian).SetProperty(w => w.Translation, word.Translation);
                    if (isNewWord)
                    {
                        s.SetProperty(w => w.AudioBlobName, word.AudioBlobName)
                            .SetProperty(w => w.Sentence, word.Sentence)
                            .SetProperty(w => w.SentenceTranslation, word.SentenceTranslation)
                            .SetProperty(w => w.SentenceAudioBlobName, word.SentenceAudioBlobName)
                            .SetProperty(w => w.ProcessedAt, word.ProcessedAt)
                            .SetProperty(w => w.ReviewBox, word.ReviewBox)
                            .SetProperty(w => w.DueAt, word.DueAt);
                    }
                },
                cancellationToken);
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
        return blobNames
            .SelectMany(w => new[] { w.AudioBlobName, w.SentenceAudioBlobName })
            .OfType<string>()
            .ToList();
    }

    public async Task<Word?> GetAsync(int id, CancellationToken cancellationToken) =>
        await db.Words.AsNoTracking().Include(w => w.Groups).FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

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
                    .SetProperty(w => w.SentenceTranslation, sentence.English),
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
