using Azure;
using Azure.Storage.Blobs;
using Application;

namespace Infrastructure;

public class BlobAudioStore(BlobServiceClient blobs) : IAudioStore
{
    public const string ContainerName = "audio";
    private readonly BlobContainerClient _container = blobs.GetBlobContainerClient(ContainerName);

    public async Task SaveAsync(string name, byte[] audio, CancellationToken cancellationToken)
    {
        try
        {
            await _container.GetBlobClient(name).UploadAsync(BinaryData.FromBytes(audio), overwrite: true, cancellationToken);
        }
        // Azure gets the container from Bicep; a fresh Azurite has none.
        catch (RequestFailedException e) when (e.ErrorCode == "ContainerNotFound")
        {
            await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
            await _container.GetBlobClient(name).UploadAsync(BinaryData.FromBytes(audio), overwrite: true, cancellationToken);
        }
    }

    public async Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return await _container.GetBlobClient(name).OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException e) when (e.ErrorCode == "BlobNotFound")
        {
            return null;
        }
    }

    public async Task DeleteAsync(string name, CancellationToken cancellationToken) =>
        await _container.GetBlobClient(name).DeleteIfExistsAsync(cancellationToken: cancellationToken);
}
