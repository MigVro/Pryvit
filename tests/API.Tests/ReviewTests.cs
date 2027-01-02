using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Application;
using Domain;
using Infrastructure;
using static API.Controllers.WordsController;

namespace API.Tests;

[Collection(ApiCollection.Name)]
public class ReviewTests(ApiFactory factory)
{
    [Fact]
    public void Review_SpacesKnownWordsFurtherApart_AndRestartsUnknownOnes()
    {
        var now = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var review = new WordReview();

        foreach (var days in new[] { 1, 2, 4, 8, 16, 32, 32 })
        {
            review.Review(true, now);
            Assert.Equal(now.Date.AddDays(days), review.DueAt);
        }

        review.Review(false, now);

        Assert.Equal(0, review.Box);
        Assert.Equal(now, review.DueAt);
    }

    [Fact]
    public async Task Due_HoldsOwnTranslatedWords_LongestWaitingFirst()
    {
        var client = ClientForNewUser();
        var first = await AddAsync(client, "пес", "dog");
        var known = await AddAsync(client, "дім", "house");
        await AddAsync(client, "ліс", null);
        await AddAsync(client, "сон", "sleep");
        await AddAsync(ClientForNewUser(), "мед", "honey");

        await client.PostAsJsonAsync($"/words/{first.Id}/review", new ReviewRequest(false, ReviewDirection.Forward));
        var response = await client.PostAsJsonAsync($"/words/{known.Id}/review", new ReviewRequest(true, ReviewDirection.Forward));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var due = await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=forward");
        Assert.Equal(["сон", "пес"], due!.Select(w => w.Ukrainian));
    }

    [Fact]
    public async Task Due_IsCappedAtTheSessionSize()
    {
        var owner = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var words = scope.ServiceProvider.GetRequiredService<IWordRepository>();
            for (var i = 0; i < 21; i++)
            {
                await words.AddAsync(
                    new Word { OwnerId = owner, Ukrainian = $"слово {i}", Translation = "word", CreatedAt = DateTime.UtcNow },
                    CancellationToken.None);
            }
        }

        var due = await factory.CreateClient(ApiFactory.CreateToken(owner))
            .GetFromJsonAsync<List<WordResponse>>("/words/due?direction=forward");

        Assert.Equal(20, due!.Count);
    }

    [Fact]
    public async Task Review_OfSomeoneElsesWordOrWithoutAnAnswer_ChangesNothing()
    {
        var owner = ClientForNewUser();
        var word = await AddAsync(owner, "чай", "tea");

        var otherUser = await ClientForNewUser().PostAsJsonAsync($"/words/{word.Id}/review", new ReviewRequest(true, ReviewDirection.Forward));
        var noAnswer = await owner.PostAsJsonAsync($"/words/{word.Id}/review", new { });
        var noSuchDirection = await owner.PostAsJsonAsync($"/words/{word.Id}/review", new { knewIt = true, direction = 99 });

        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noAnswer.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noSuchDirection.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/words/due")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/words/due?direction=99")).StatusCode);
        Assert.Single((await owner.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=forward"))!);
    }

    [Fact]
    public async Task Review_InOneDirection_LeavesTheOthersDue()
    {
        var client = ClientForNewUser();
        var word = await AddAsync(client, "сад", "garden");

        // As the client sends it: the direction by name.
        (await client.PostAsJsonAsync($"/words/{word.Id}/review", new { knewIt = true, direction = "reverse" }))
            .EnsureSuccessStatusCode();

        Assert.Empty((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=reverse"))!);
        foreach (var other in new[] { "forward", "listening", "fill" })
        {
            Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>($"/words/due?direction={other}"))!);
        }
    }

    [Fact]
    public async Task Due_ForACase_HoldsOnlyNounsWithAForm_InThatCase_AndLeavesOutAlternatives()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounForms.ExecuteDeleteAsync();
            db.NounForms.AddRange(
                Accusative("стіл", "стола\u0301", isAlternative: true),
                Accusative("стіл", "стіл", isAlternative: false),
                new() { Lemma = "стіл", Case = GrammaticalCase.Locative, Form = "столі\u0301" },
                new() { Lemma = "стіл", Case = GrammaticalCase.Locative, Form = "столу\u0301" },
                new() { Lemma = "стіл", Case = GrammaticalCase.Genitive, Form = "стола\u0301" },
                new() { Lemma = "стіл", Case = GrammaticalCase.Dative, Form = "столо\u0301ві" },
                new() { Lemma = "стіл", Case = GrammaticalCase.Instrumental, Form = "столо\u0301м" },
                new() { Lemma = "стіл", Case = GrammaticalCase.Vocative, Form = "сто\u0301ле" });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        await AddAsync(client, "бігти", "run");
        var noun = await AddAsync(client, "Стіл", "table");

        var due = await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=accusative");
        Assert.Equal(["стіл"], Assert.Single(due!).Forms!);

        (await client.PostAsJsonAsync($"/words/{noun.Id}/review", new { knewIt = true, direction = "accusative" }))
            .EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=accusative"))!);

        // Its own box, and its own forms.
        var locative = await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=locative");
        Assert.Equal(["столу\u0301", "столі\u0301"], Assert.Single(locative!).Forms!);

        foreach (var (direction, form) in new[]
            { ("genitive", "стола\u0301"), ("dative", "столо\u0301ві"), ("instrumental", "столо\u0301м"), ("vocative", "сто\u0301ле") })
        {
            var cards = await client.GetFromJsonAsync<List<WordResponse>>($"/words/due?direction={direction}");
            Assert.Equal([form], Assert.Single(cards!).Forms!);
        }
    }

    [Fact]
    public async Task Plural_drills_have_their_own_forms_and_boxes()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounForms.ExecuteDeleteAsync();
            db.NounForms.AddRange(
                Accusative("стіл", "стіл", isAlternative: false),
                Plural("стіл", GrammaticalCase.Nominative, "столи\u0301"),
                Plural("стіл", GrammaticalCase.Genitive, "столі\u0301в"),
                Plural("стіл", GrammaticalCase.Dative, "стола\u0301м"),
                Plural("стіл", GrammaticalCase.Accusative, "столи\u0301"),
                Plural("стіл", GrammaticalCase.Instrumental, "стола\u0301ми"),
                Plural("стіл", GrammaticalCase.Locative, "стола\u0301х"),
                Plural("стіл", GrammaticalCase.Vocative, "столи\u0301"),
                // A noun with no plural rows.
                Accusative("молоко", "молоко", isAlternative: false));
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var noun = await AddAsync(client, "стіл", "table");
        await AddAsync(client, "молоко", "milk");

        foreach (var (direction, form) in new[]
            {
                ("pluralNominative", "столи\u0301"), ("pluralGenitive", "столі\u0301в"), ("pluralDative", "стола\u0301м"),
                ("pluralAccusative", "столи\u0301"), ("pluralInstrumental", "стола\u0301ми"),
                ("pluralLocative", "стола\u0301х"), ("pluralVocative", "столи\u0301"),
            })
        {
            var cards = await client.GetFromJsonAsync<List<WordResponse>>($"/words/due?direction={direction}");
            Assert.Equal([form], Assert.Single(cards!).Forms!);
        }

        (await client.PostAsJsonAsync($"/words/{noun.Id}/review", new { knewIt = true, direction = "pluralAccusative" }))
            .EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=pluralAccusative"))!);
        Assert.Equal(2, (await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=accusative"))!.Count);
    }

    [Fact]
    public async Task Drill_audio_speaks_the_shown_sentence_once()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounForms.ExecuteDeleteAsync();
            db.NounForms.Add(new() { Lemma = "друг", Case = GrammaticalCase.Genitive, Form = "дру\u0301га" });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var noun = await AddAsync(client, "друг", "friend");
        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=genitive"))!);
        var url = $"/words/{noun.Id}/drill-audio?direction=genitive";

        Assert.Equal(HttpStatusCode.NotFound, (await ClientForNewUser().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/words/{noun.Id}/drill-audio?direction=forward")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/words/{noun.Id}/drill-audio?direction=dative")).StatusCode);

        // HttpClient's timeout arrives as a cancellation the caller never asked for.
        factory.Speech.Failure = new TaskCanceledException();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync(url)).StatusCode);
        factory.Speech.Failure = null;

        var first = await client.GetByteArrayAsync(url);
        var second = await client.GetByteArrayAsync(url);

        Assert.Equal(first, second);
        Assert.Single(factory.Speech.Sentences, s => s == $"{card.Frame} друга.");
    }

    [Fact]
    public async Task Verb_drills_ask_one_subject_and_speak_it()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.VerbForms.ExecuteDeleteAsync();
            db.VerbForms.AddRange(
                Verb("читати", VerbTense.Past, VerbSubject.He, "чита\u0301в"),
                Verb("читати", VerbTense.Past, VerbSubject.She, "чита\u0301ла"),
                Verb("читати", VerbTense.Future, VerbSubject.I, "чита\u0301тиму"),
                Verb("читати", VerbTense.Future, VerbSubject.I, "буду читати", isAlternative: true),
                // A perfective verb has no present.
                Verb("прочитати", VerbTense.Future, VerbSubject.I, "прочита\u0301ю"));
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var verb = await AddAsync(client, "читати", "read");
        await AddAsync(client, "стіл", "table");

        Assert.Empty((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=verbPresent"))!);

        var future = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=verbFuture"))!);
        Assert.Equal("Я", future.Frame);
        Assert.Equal(["чита\u0301тиму", "буду читати"], future.Forms!);

        var past = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=verbPast"))!);
        var (pronoun, form) = past.Subject == VerbSubject.He ? ("Він", "чита\u0301в") : ("Вона", "чита\u0301ла");
        Assert.Equal(pronoun, past.Frame);
        Assert.Equal([form], past.Forms!);

        var url = $"/words/{verb.Id}/drill-audio?direction=verbPast";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url)).StatusCode);
        (await client.GetAsync($"{url}&subject=She")).EnsureSuccessStatusCode();
        Assert.Contains("Вона читала.", factory.Speech.Sentences);
    }

    [Fact]
    public async Task Aspect_drill_asks_for_the_partner_and_speaks_it()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.VerbPartners.ExecuteDeleteAsync();
            db.VerbPartners.AddRange(
                new() { Lemma = "чекати", Partner = "почека\u0301ти", IsPerfective = true },
                new() { Lemma = "чекати", Partner = "зачека\u0301ти", IsPerfective = true });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var verb = await AddAsync(client, "чекати", "wait");
        await AddAsync(client, "бути", "be");

        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=verbAspect"))!);
        Assert.Equal("imperfective", card.Aspect);
        Assert.Equal(["зачека\u0301ти", "почека\u0301ти"], card.Forms!);

        (await client.GetAsync($"/words/{verb.Id}/drill-audio?direction=verbAspect")).EnsureSuccessStatusCode();
        Assert.Contains("зачекати", factory.Speech.Sentences);
    }

    [Theory]
    [InlineData(2, GrammaticalCase.Nominative)]
    [InlineData(5, GrammaticalCase.Genitive)]
    [InlineData(11, GrammaticalCase.Genitive)]
    [InlineData(12, GrammaticalCase.Genitive)]
    [InlineData(21, null)]
    [InlineData(24, GrammaticalCase.Nominative)]
    [InlineData(100, GrammaticalCase.Genitive)]
    public void A_number_decides_the_plural(int number, GrammaticalCase? expected) =>
        Assert.Equal(expected, NumeralDrill.PluralCase(number));

    [Fact]
    public async Task Numeral_drill_asks_for_the_noun_after_a_number()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounForms.ExecuteDeleteAsync();
            db.NounForms.AddRange(
                Plural("книга", GrammaticalCase.Nominative, "кни\u0301ги"),
                Plural("книга", GrammaticalCase.Genitive, "книг"),
                Plural("киянин", GrammaticalCase.Nominative, "кияни"),
                Plural("киянин", GrammaticalCase.Genitive, "киян"),
                // No genitive plural.
                Plural("стіл", GrammaticalCase.Nominative, "столи"));
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        await AddAsync(client, "книга", "book");
        await AddAsync(client, "киянин", "Kyivan");
        await AddAsync(client, "стіл", "table");

        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=numeral"))!);
        var expected = NumeralDrill.PluralCase(int.Parse(card.Frame!)) switch
        {
            GrammaticalCase.Nominative => "книги",
            GrammaticalCase.Genitive => "книг",
            _ => "книга",
        };
        Assert.Equal([expected], card.Forms!);
    }

    [Fact]
    public async Task Adjective_drill_agrees_with_the_noun_and_speaks_the_sentence()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.AdjectiveForms.ExecuteDeleteAsync();
            db.AdjectiveForms.Add(new()
            {
                Lemma = "новий", Case = GrammaticalCase.Genitive, Gender = AdjectiveGender.Feminine, Form = "ново\u0301ї",
            });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var adjective = await AddAsync(client, "новий", "new");
        await AddAsync(client, "стіл", "table");

        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=adjectiveGenitive"))!);
        Assert.Equal(["ново\u0301ї"], card.Forms!);
        Assert.Equal(("Тут немає", "книги", AdjectiveGender.Feminine), (card.Frame, card.Noun, card.Gender));

        var url = $"/words/{adjective.Id}/drill-audio?direction=adjectiveGenitive";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url)).StatusCode);
        (await client.GetAsync($"{url}&gender=Feminine")).EnsureSuccessStatusCode();
        Assert.Contains("Тут немає нової книги.", factory.Speech.Sentences);
    }

    [Fact]
    public async Task Preposition_drill_asks_for_its_case_and_speaks_only_its_own_frames()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounForms.ExecuteDeleteAsync();
            db.NounForms.Add(new()
            {
                Lemma = "книга", Case = GrammaticalCase.Genitive, Number = GrammaticalNumber.Singular, Form = "кни\u0301ги",
            });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var noun = await AddAsync(client, "книга", "book");
        await AddAsync(client, "читати", "read");

        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=preposition"))!);
        Assert.Equal(["кни\u0301ги"], card.Forms!);
        Assert.Contains((card.Frame!, GrammaticalCase.Genitive), PrepositionDrill.Frames);

        var url = $"/words/{noun.Id}/drill-audio?direction=preposition&frame=";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "anything")).StatusCode);
        (await client.GetAsync(url + Uri.EscapeDataString(card.Frame!))).EnsureSuccessStatusCode();
        Assert.Contains($"{card.Frame} книги.", factory.Speech.Sentences);

        var sentence = await client.GetFromJsonAsync<DrillSentenceResponse>(
            $"/words/{noun.Id}/drill-sentence?direction=preposition&frame={Uri.EscapeDataString(card.Frame!)}");
        Assert.Equal(new($"{card.Frame} книги.", $"English: {card.Frame} книги."), sentence);
        Assert.Equal(HttpStatusCode.NotFound, (await ClientForNewUser().GetAsync(
            $"/words/{noun.Id}/drill-sentence?direction=preposition&frame=%D0%91%D0%B5%D0%B7")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/words/{noun.Id}/drill-sentence?direction=verbAspect")).StatusCode);
    }

    [Fact]
    public async Task Gender_drill_asks_for_the_possessive_that_agrees_with_the_noun()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounGenders.ExecuteDeleteAsync();
            db.NounGenders.Add(new() { Lemma = "книга", Gender = AdjectiveGender.Feminine });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        var noun = await AddAsync(client, "книга", "book");
        await AddAsync(client, "читати", "read");

        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=gender"))!);
        Assert.Equal(["моя"], card.Forms!);

        Assert.Equal(new("Це моя книга.", "English: Це моя книга."),
            await client.GetFromJsonAsync<DrillSentenceResponse>($"/words/{noun.Id}/drill-sentence?direction=gender"));
    }

    [Fact]
    public async Task Declension_drill_asks_for_the_group_of_a_noun_with_a_gender_and_a_genitive()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PryvitDbContext>();
            await db.NounGenders.ExecuteDeleteAsync();
            await db.NounForms.ExecuteDeleteAsync();
            db.NounGenders.Add(new() { Lemma = "ніч", Gender = AdjectiveGender.Feminine });
            db.NounForms.Add(new()
            {
                Lemma = "ніч", Case = GrammaticalCase.Genitive, Number = GrammaticalNumber.Singular, Form = "но\u0301чі",
            });
            await db.SaveChangesAsync();
        }

        var client = ClientForNewUser();
        await AddAsync(client, "ніч", "night");
        await AddAsync(client, "читати", "read");

        var card = Assert.Single((await client.GetFromJsonAsync<List<WordResponse>>("/words/due?direction=declension"))!);
        Assert.Equal(["III"], card.Forms!);
    }

    private static VerbForm Verb(
        string lemma, VerbTense tense, VerbSubject subject, string form, bool isAlternative = false) =>
        new() { Lemma = lemma, Tense = tense, Subject = subject, Form = form, IsAlternative = isAlternative };

    private static NounForm Plural(string lemma, GrammaticalCase grammaticalCase, string form) =>
        new() { Lemma = lemma, Case = grammaticalCase, Number = GrammaticalNumber.Plural, Form = form };

    private static NounForm Accusative(string lemma, string form, bool isAlternative) =>
        new() { Lemma = lemma, Case = GrammaticalCase.Accusative, Form = form, IsAlternative = isAlternative };

    private static async Task<WordResponse> AddAsync(HttpClient client, string ukrainian, string? translation)
    {
        var response = await client.PostAsJsonAsync("/words", new AddWordRequest(ukrainian, translation));
        return (await response.Content.ReadFromJsonAsync<WordResponse>())!;
    }

    private HttpClient ClientForNewUser() => factory.CreateClient(ApiFactory.CreateToken(Guid.NewGuid()));
}
