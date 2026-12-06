using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Pryvit.Application;
using Pryvit.Domain;

namespace Pryvit.Infrastructure;

public class WordRepository(PryvitDbContext db) : IWordRepository
{
    // SQL Server errors for a duplicate key in a unique index or constraint.
    private static readonly int[] DuplicateKeyErrors = [2601, 2627];

    public async Task<IReadOnlyList<Word>> ListAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Words
            .AsNoTracking()
            .Where(w => w.OwnerId == ownerId)
            .OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> AddAsync(Word word, CancellationToken cancellationToken)
    {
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
}
