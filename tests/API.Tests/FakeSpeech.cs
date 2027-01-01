using System.Collections.Concurrent;
using System.Text;
using Application;

namespace API.Tests;

public class FakeSpeech : ISpeech
{
    public ConcurrentQueue<string> Sentences { get; } = new();

    public Exception? Failure { get; set; }

    public Task<byte[]> SynthesizeWordAsync(string ukrainian, CancellationToken cancellationToken) =>
        SynthesizeSentenceAsync(ukrainian, cancellationToken);

    public Task<byte[]> SynthesizeSentenceAsync(string ukrainian, CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<byte[]>(Failure);
        }

        Sentences.Enqueue(ukrainian);
        return Task.FromResult(Encoding.UTF8.GetBytes(ukrainian));
    }
}
