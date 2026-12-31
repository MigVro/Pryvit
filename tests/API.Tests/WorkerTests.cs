using System.Net.Http.Json;
using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Application;
using Infrastructure;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class WorkerTests(ApiFactory factory)
{
    // A freshly started worker has no next import time yet.
    [Fact]
    public async Task FirstImportMessageAfterStart_AddsTheWaitingWords()
    {
        var client = factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PryvitDbContext>().ImportedWords.ExecuteDeleteAsync();
        await client.PostAsJsonAsync("/imports", new ImportRequest([new AddWordRequest("кіт", "cat")]));
        await using var services = new ServiceCollection()
            .AddSingleton(new ImportProcessor(scope.ServiceProvider.GetRequiredService<IWordRepository>(), factory.Queue,
                NullLogger<ImportProcessor>.Instance))
            .BuildServiceProvider();
        var queue = new OneImportMessage();
        using var worker = new global::Worker.Worker(queue, services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<global::Worker.Worker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await queue.Client.Deleted.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(new ImportResponse(Waiting: 0), await client.GetFromJsonAsync<ImportResponse>("/imports"));
    }

    private class OneImportMessage : QueueServiceClient
    {
        public FakeQueueClient Client { get; } = new();

        public override QueueClient GetQueueClient(string queueName) => Client;
    }

    private class FakeQueueClient : QueueClient
    {
        private bool _received;

        public TaskCompletionSource Deleted { get; } = new();

        public override Task<Response> CreateIfNotExistsAsync(IDictionary<string, string>? metadata = null,
            CancellationToken cancellationToken = default) => Task.FromResult<Response>(null!);

        public override Task<Response<QueueMessage>> ReceiveMessageAsync(TimeSpan? visibilityTimeout = null,
            CancellationToken cancellationToken = default)
        {
            var message = _received
                ? null
                : QueuesModelFactory.QueueMessage("1", "receipt", StorageWordQueue.ImportMessage, 1);
            _received = true;
            return Task.FromResult(Response.FromValue(message!, null!));
        }

        public override Task<Response> DeleteMessageAsync(string messageId, string popReceipt,
            CancellationToken cancellationToken = default)
        {
            Deleted.TrySetResult();
            return Task.FromResult<Response>(null!);
        }
    }
}
