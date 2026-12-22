namespace Application;

public interface IAudioStore
{
    /// <summary>Saves MP3 audio under the name, replacing what was there.</summary>
    Task SaveAsync(string name, byte[] audio, CancellationToken cancellationToken);

    /// <returns>Null when there is no audio under the name.</returns>
    Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken);
}
