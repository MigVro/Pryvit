namespace Application;

public interface ISpeech
{
    /// <summary>Speaks a word or phrase from the list; returns MP3 audio.</summary>
    Task<byte[]> SynthesizeWordAsync(string ukrainian, CancellationToken cancellationToken);

    /// <summary>Speaks an example sentence; returns MP3 audio.</summary>
    Task<byte[]> SynthesizeSentenceAsync(string ukrainian, CancellationToken cancellationToken);
}
