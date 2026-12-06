using Application;
using Azure;
using Azure.Storage.Queues;

namespace Infrastructure;

public class StorageWordQueue(QueueServiceClient queues) : IWordQueue
{
    // Shared with the worker; Bicep creates the queue under the same name.
    public const string QueueName = "words";
    public const string PoisonQueueName = "words-poison";

    private readonly QueueClient _queue = queues.GetQueueClient(QueueName);

    public async Task EnqueueAsync(int wordId, CancellationToken cancellationToken)
    {
        try
        {
            await _queue.SendMessageAsync(wordId.ToString(), cancellationToken);
        }
        // In Azure the queue exists; locally Azurite starts empty, so create it on first use.
        catch (RequestFailedException e) when (e.ErrorCode == "QueueNotFound")
        {
            await _queue.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
            await _queue.SendMessageAsync(wordId.ToString(), cancellationToken);
        }
    }
}
