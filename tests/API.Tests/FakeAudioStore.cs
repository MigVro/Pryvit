using System.Collections.Concurrent;
using Application;

namespace API.Tests;

public class FakeAudioStore : IAudioStore
{
    public ConcurrentDictionary<string, byte[]> Blobs { get; } = new();

    public Task SaveAsync(string name, byte[] audio, CancellationToken cancellationToken)
    {
        Blobs[name] = audio;
        return Task.CompletedTask;
    }

    public Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<Stream?>(Blobs.TryGetValue(name, out var audio) ? new MemoryStream(audio) : null);

    public Task DeleteAsync(string name, CancellationToken cancellationToken)
    {
        Blobs.TryRemove(name, out _);
        return Task.CompletedTask;
    }
}
