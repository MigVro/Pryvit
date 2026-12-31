namespace Application;

/// <summary>Hands a saved word to the worker, which translates it and generates its audio.</summary>
public interface IWordQueue
{
    Task EnqueueAsync(int wordId, CancellationToken cancellationToken);

    /// <summary>Asks the worker to add the next imported words, no sooner than the delay.</summary>
    Task EnqueueImportAsync(TimeSpan delay, CancellationToken cancellationToken);
}
