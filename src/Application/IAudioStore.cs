namespace Application;

public interface IAudioStore
{
    /// <summary>Saves MP3 audio under the name, replacing what was there.</summary>
    Task SaveAsync(string name, byte[] audio, CancellationToken cancellationToken);

    Task<Stream> OpenAsync(string name, CancellationToken cancellationToken);
}
