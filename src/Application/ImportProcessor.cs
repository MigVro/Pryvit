using Microsoft.Extensions.Logging;
using Domain;

namespace Application;

/// <summary>Adds uploaded words a few at a time, asking for the next batch while any are waiting.</summary>
public class ImportProcessor(IWordRepository words, IWordQueue queue, ILogger<ImportProcessor> logger)
{
    // Free Speech allows 20 calls a minute and a word takes two, so this leaves room for words added by hand.
    public const int BatchSize = 8;
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    /// <returns>False when nothing was waiting, so no next batch was asked for.</returns>
    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        // Across owners: the Speech limit is shared.
        var batch = await words.ListWaitingImportsAsync(BatchSize, cancellationToken);
        if (batch.Count == 0)
        {
            return false;
        }

        var added = 0;
        foreach (var import in batch)
        {
            var word = new Word
            {
                OwnerId = import.OwnerId,
                Ukrainian = import.Ukrainian,
                Translation = import.Translation,
                Groups = import.Groups.Select(name => new WordGroup { OwnerId = import.OwnerId, Name = name }).ToList(),
                CreatedAt = DateTime.UtcNow,
            };

            // False when the owner has the word by now; it stops waiting either way.
            if (await words.AddAsync(word, cancellationToken))
            {
                added++;
                // As for a word added by hand: it is saved, so a queue outage only delays its audio.
                try
                {
                    await queue.EnqueueAsync(word.Id, cancellationToken);
                }
                catch (Exception e)
                {
                    logger.LogError(e, "Imported word {WordId} was saved but could not be queued", word.Id);
                }
            }

            await words.SetImportAddedAsync(import.Id, DateTime.UtcNow, cancellationToken);
        }

        logger.LogInformation("Added {Added} of {Count} imported words", added, batch.Count);
        await queue.EnqueueImportAsync(Interval, cancellationToken);
        return true;
    }
}
