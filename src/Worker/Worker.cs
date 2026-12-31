using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Application;
using Infrastructure;

namespace Worker;

/// <summary>
/// Takes word IDs off the queue one at a time. A failed message reappears after its visibility timeout;
/// after MaxAttempts it moves to the poison queue so it stops blocking work and can be inspected.
/// </summary>
public class Worker(QueueServiceClient queues, IServiceScopeFactory scopes, ILogger<Worker> logger) : BackgroundService
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(5);

    // When the next batch of imports is due; a second upload must not start a second chain beside it.
    private DateTime _nextImport;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var queue = queues.GetQueueClient(StorageWordQueue.QueueName);
        var poison = queues.GetQueueClient(StorageWordQueue.PoisonQueueName);
        await queue.CreateIfNotExistsAsync(cancellationToken: stoppingToken);
        await poison.CreateIfNotExistsAsync(cancellationToken: stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                QueueMessage? message = await queue.ReceiveMessageAsync(cancellationToken: stoppingToken);
                if (message is null)
                {
                    await Task.Delay(IdleDelay, stoppingToken);
                    continue;
                }

                if (message.MessageText == StorageWordQueue.ImportMessage && message.DequeueCount <= MaxAttempts)
                {
                    // Some slack: the queue's clock decides when the delayed message appears.
                    if (DateTime.UtcNow + IdleDelay >= _nextImport)
                    {
                        using var importScope = scopes.CreateScope();
                        if (await importScope.ServiceProvider.GetRequiredService<ImportProcessor>().ProcessNextAsync(stoppingToken))
                        {
                            _nextImport = DateTime.UtcNow + ImportProcessor.Interval;
                        }
                    }

                    await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt, stoppingToken);
                    continue;
                }

                if (!int.TryParse(message.MessageText, out var wordId) || message.DequeueCount > MaxAttempts)
                {
                    await poison.SendMessageAsync(message.MessageText, stoppingToken);
                    await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt, stoppingToken);
                    logger.LogWarning("Message {Text} moved to {Queue} after {Count} attempts",
                        message.MessageText, StorageWordQueue.PoisonQueueName, message.DequeueCount);
                    continue;
                }

                using (var scope = scopes.CreateScope())
                {
                    await scope.ServiceProvider.GetRequiredService<WordProcessor>().ProcessAsync(wordId, stoppingToken);
                }
                await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            // Keep the worker alive: the message (if any) becomes visible again and is retried.
            catch (Exception e)
            {
                logger.LogError(e, "Processing a queue message failed");
                await Task.Delay(IdleDelay, stoppingToken);
            }
        }
    }
}
