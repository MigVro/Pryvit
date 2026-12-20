using Domain;

namespace Application;

public interface IWordRepository
{
    Task<IReadOnlyList<Word>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The owner's translated words that are due at <paramref name="now"/>, longest waiting first.</summary>
    Task<IReadOnlyList<Word>> ListDueAsync(Guid ownerId, DateTime now, int limit, CancellationToken cancellationToken);

    Task SetReviewAsync(Word word, CancellationToken cancellationToken);

    /// <returns>False when the owner already has this word.</returns>
    Task<bool> AddAsync(Word word, CancellationToken cancellationToken);

    /// <returns>False when the owner has no word with this ID.</returns>
    Task<bool> DeleteAsync(int id, Guid ownerId, CancellationToken cancellationToken);

    Task<Word?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>Sets the translation only if the word still has none, so a translation the user entered meanwhile wins.</summary>
    Task SetTranslationAsync(int id, string translation, CancellationToken cancellationToken);

    Task SetAudioAsync(int id, string audioBlobName, CancellationToken cancellationToken);
}
