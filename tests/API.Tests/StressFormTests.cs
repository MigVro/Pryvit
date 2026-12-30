using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Application;
using Domain;
using Infrastructure;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class StressFormTests(ApiFactory factory)
{
    private static readonly Dictionary<string, string> Forms = new()
    {
        ["добрий"] = "до\u0301брий",
        ["п'ять"] = "п'я\u0301ть",
        ["їжак"] = "їжа\u0301к",
        ["чайник"] = "ча\u0301йник",
    };

    [Theory]
    [InlineData("Добрий день!", "До\u0301брий день!")]
    [InlineData("П’ЯТЬ, їжак.", "П’Я\u0301ТЬ, їжа\u0301к.")]
    [InlineData("чайник", "ча\u0301йник")]
    [InlineData("замок", null)]
    // A typed mark is left as it is.
    [InlineData("добри\u0301й", null)]
    public void Mark_KeepsTheTextAsWritten(string text, string? expected) =>
        Assert.Equal(expected, StressForm.Mark(text, Forms));

    [Fact]
    public async Task Words_AreReturnedWithStressMarks()
    {
        await SeedAsync();
        var client = factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));

        var response = await client.PostAsJsonAsync("/words", new AddWordRequest("Добрий їжак", "good hedgehog"));
        var added = await response.Content.ReadFromJsonAsync<WordResponse>();
        var listed = await client.GetFromJsonAsync<List<WordResponse>>("/words");

        Assert.Equal("До\u0301брий їжа\u0301к", added!.Stressed);
        Assert.Equal("До\u0301брий їжа\u0301к", Assert.Single(listed!).Stressed);
    }

    // A long word list sends more keys than SQL Server takes parameters.
    [Fact]
    public async Task Lookup_TakesThousandsOfKeys()
    {
        await SeedAsync();
        using var scope = factory.Services.CreateScope();
        var keys = Enumerable.Range(0, 3000).Select(i => "к" + i).Append("їжак").ToList();

        var found = await scope.ServiceProvider.GetRequiredService<IWordRepository>()
            .GetStressFormsAsync(keys, CancellationToken.None);

        Assert.Equal("їжа\u0301к", Assert.Single(found).Value);
    }

    private async Task SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
        await db.StressForms.ExecuteDeleteAsync();
        db.StressForms.AddRange(Forms.Select(f => new StressForm { Plain = f.Key, Stressed = f.Value }));
        await db.SaveChangesAsync();
    }
}
