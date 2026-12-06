using Domain;

namespace Application;

public interface IWordRepository
{
    Task<IReadOnlyList<Word>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <returns>False when the owner already has this word.</returns>
    Task<bool> AddAsync(Word word, CancellationToken cancellationToken);

    Task<Word?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>Sets the translation only if the word still has none, so a translation the user entered meanwhile wins.</summary>
    Task SetTranslationAsync(int id, string translation, CancellationToken cancellationToken);

    Task SetAudioAsync(int id, string audioBlobName, CancellationToken cancellationToken);
}
