namespace Application;

public interface ISpeech
{
    /// <summary>Speaks Ukrainian text; returns MP3 audio.</summary>
    Task<byte[]> SynthesizeAsync(string ukrainian, CancellationToken cancellationToken);
}
