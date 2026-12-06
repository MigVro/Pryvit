using System.Collections.Concurrent;
using Application;

namespace API.Tests;

public class FakeWordQueue : IWordQueue
{
    public ConcurrentBag<int> Enqueued { get; } = [];

    public bool Fail { get; set; }

    public Task EnqueueAsync(int wordId, CancellationToken cancellationToken)
    {
        if (Fail)
        {
            throw new InvalidOperationException("Queue unavailable");
        }

        Enqueued.Add(wordId);
        return Task.CompletedTask;
    }
}
