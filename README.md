# Pryvit

Learn Ukrainian with flashcards: add a word, and a background worker fetches its translation, writes an example sentence and generates the audio for both. Grammar drills then practise your own words in their inflected forms.

## Live demo

https://thankful-dune-02056a20f.4.azurestaticapps.net

Sign-up is closed: accounts are created on request. Everything scales to zero when idle, so the first request can take up to a minute.

## Screenshots

With sample words:

![A review card with its translation and example sentence](docs/review.jpg)

![A noun case drill, answered, with the sentence and its translation](docs/grammar.jpg)

![The word list with groups and audio](docs/words.jpg)

## Architecture

```mermaid
flowchart LR
    user(["Browser"])
    client["React client<br/>Static Web Apps"]
    entra["Microsoft Entra External ID"]

    subgraph apps["Azure Container Apps"]
        api["API<br/>ASP.NET Core"]
        worker["Worker<br/>.NET"]
    end

    sql[("Azure SQL<br/>serverless")]
    queue[["Storage queue<br/>words"]]
    blobs[("Blob storage<br/>audio")]
    translator["AI Translator"]
    speech["AI Speech"]
    openai["Azure OpenAI"]

    user -->|loads| client
    user -->|signs in| entra
    user -->|"HTTPS + access token"| api
    api --> sql
    api -->|word ID| queue
    api -->|reads audio| blobs
    api -->|"speaks drill sentences"| speech
    api -->|"translates drill sentences"| translator
    queue -->|"starts and feeds"| worker
    worker --> sql
    worker --> translator
    worker --> speech
    worker --> openai
    worker -->|writes audio| blobs
```

Adding a word:

1. The API saves the word, puts its ID on the queue and answers at once.
2. The queue starts the worker (scale from zero).
3. The worker fills in the translation, unless you typed one, asks Azure OpenAI for a short example sentence, and generates the audio. Running it twice for the same word is safe.
4. A message that keeps failing moves to the `words-poison` queue after five attempts.

On the Read tab you paste a Ukrainian text and tap the words you don't know; each is added with the sentence it came from, which then serves as its example.

## Grammar drills

Each drill comes with a short lesson. You type the answer (or, for declension groups, pick it), and can ask for hints: first the rule table, then the answer letter by letter (the declension drill has only the table; the aspect drill has no hints).

| Drill | You give | Example |
| --- | --- | --- |
| Noun cases, singular and plural | the noun in the case a sentence calls for | книга → книгу |
| Numbers | the noun after a number | 5 книг |
| Adjectives | the adjective agreeing with its noun, in six cases | нову книгу |
| Prepositions | the noun in the case its preposition takes | без книги |
| Pronouns | the personal pronoun after a frame | без нього |
| Gender | мій, моя or моє | моя книга |
| Declension | the noun's declension group, I to IV | ніч: III |
| Verbs | the present, past or future form for a pronoun | ти читаєш |
| Aspect | the partner verb of the other aspect | читати → прочитати |

The words come from your own list; only the pronoun drill has a fixed set and tracks no progress. Where a drill makes a sentence, you can hear it and read its English translation after answering. The API builds that sentence itself, so a client can't have arbitrary text spoken or translated.

You can import and export words as CSV (`ukrainian,translation,groups`, with `;` between groups). The worker adds imported words a few at a time, to stay within the free tiers.

Reviews use Leitner spaced repetition: a known word comes back after 1, 2, 4, 8, 16 and then 32 days. Words can be reviewed in four ways, and each word keeps its own progress in each (and in each grammar drill that tracks it):

- **UK → EN:** see the Ukrainian, recall the meaning.
- **EN → UK:** see the English, type the Ukrainian.
- **Listen:** hear the word before you see it.
- **Fill in:** type the word into a gap in its example sentence.

One spelling can have several meanings, each saved as its own word. Where Wiktionary has an unambiguous stress mark, it is shown.

Words can be put in groups (several per word) to filter the list or review one group. You can also bring a word back for review, or reset a group's progress.

## Stack and design

- **Backend:** .NET 10, ASP.NET Core, EF Core. Layers: `Domain`, `Application` (interfaces and word processing), `Infrastructure` (Azure and SQL), with `API` and `Worker` as hosts.
- **Client:** React, TypeScript, Vite, Mantine, MSAL.
- **Keyless apps:** the API and worker use managed identities for SQL, storage, Translator, Speech, Azure OpenAI and telemetry.
- **Private audio:** it is streamed through the API, which checks that the word is yours.
- **Infrastructure as code:** Bicep in [`infra`](infra). The Entra tenant is set up by hand.
- **Cost control:** scale to zero, free tiers, a log cap, and a budget alert that stops the apps.
- **Observability:** OpenTelemetry to Application Insights.
- **CI:** GitHub Actions builds and tests every push. On `main` it deploys the client with OIDC; the API, worker and database migrations are deployed by hand.

Known limit: if queueing a new word fails, the word is saved but gets no translation and audio until you edit and save it.

## Data

Stress marks, noun, verb and adjective forms, noun genders and aspect partners come from [Wiktionary](https://en.wiktionary.org) through the [kaikki.org](https://kaikki.org) extract, licensed [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). The scripts in [`scripts`](scripts) build and load them, so a fresh local database has none.

## Run locally

Needs the .NET 10 SDK, Node 24 and Docker with Compose (Ubuntu: `sudo apt install docker-compose-v2`; on Windows: inside WSL).

Once per machine: copy `.env.example` to `.env`, set a strong `MSSQL_SA_PASSWORD` (upper case, lower case and digits), then:

    docker compose up -d --wait
    dotnet user-secrets set ConnectionStrings:Pryvit "Server=localhost,1433;Database=Pryvit;User Id=sa;Password=<password>;TrustServerCertificate=True" --project src/API
    dotnet tool restore
    dotnet ef database update --project src/Infrastructure --startup-project src/API

Then run the API and, in a second terminal, the client:

    docker compose up -d
    dotnet run --project src/API
    cd client && npm ci && npm run dev

The API health check is at `http://localhost:5123/health`.

`dotnet test Pryvit.slnx` uses the same server, and empties only the `Pryvit_Test` database.

The worker is not part of this setup (it needs Azure Translator, Speech and OpenAI), so new words stay untranslated. Drill audio and sentence translations need Azure too.
