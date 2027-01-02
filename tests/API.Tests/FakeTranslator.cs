using Application;

namespace API.Tests;

public class FakeTranslator : ITranslator
{
    public Task<string> TranslateAsync(string ukrainian, CancellationToken cancellationToken) =>
        Task.FromResult($"English: {ukrainian}");
}
