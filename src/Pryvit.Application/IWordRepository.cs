using Pryvit.Domain;

namespace Pryvit.Application;

public interface IWordRepository
{
    Task<IReadOnlyList<Word>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <returns>False when the owner already has this word.</returns>
    Task<bool> AddAsync(Word word, CancellationToken cancellationToken);
}
