# Pryvit

Learn Ukrainian with flashcards: add a word, and a background worker fetches its translation and generates the audio.

## Live demo

https://thankful-dune-02056a20f.4.azurestaticapps.net

Sign-up is closed: accounts are created on request.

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

The worker is not part of this setup (it needs Azure Translator and Speech), so new words stay untranslated.
