# Pryvit

Learn Ukrainian with flashcards: add a word, and a background worker fetches its translation and generates the audio.

## Live demo

https://thankful-dune-02056a20f.4.azurestaticapps.net

Sign-up is closed: accounts are created on request.

## Run locally

    dotnet run --project src/API
    cd client && npm install && npm run dev

The API health check is at `http://localhost:5123/health`.
