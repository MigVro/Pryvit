using Application;
using Azure;
using Azure.Storage.Queues;

namespace Infrastructure;

public class StorageWordQueue(QueueServiceClient queues) : IWordQueue
{
    // Shared with the worker; Bicep creates the queue under the same name.
    public const string QueueName = "words";
    public const string PoisonQueueName = "words-poison";
    // The other messages are word IDs. Shares the queue, which is what wakes the worker.
    public const string ImportMessage = "imports";

    private readonly QueueClient _queue = queues.GetQueueClient(QueueName);

    public Task EnqueueAsync(int wordId, CancellationToken cancellationToken) =>
        SendAsync(wordId.ToString(), TimeSpan.Zero, cancellationToken);

    public Task EnqueueImportAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        SendAsync(ImportMessage, delay, cancellationToken);

    private async Task SendAsync(string message, TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await _queue.SendMessageAsync(message, delay, cancellationToken: cancellationToken);
        }
        // In Azure the queue exists; locally Azurite starts empty, so create it on first use.
        catch (RequestFailedException e) when (e.ErrorCode == "QueueNotFound")
        {
            await _queue.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
            await _queue.SendMessageAsync(message, delay, cancellationToken: cancellationToken);
        }
    }
}
