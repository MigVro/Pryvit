using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Application;
using Domain;

namespace API.Controllers;

[ApiController]
[Route("words")]
public class WordsController(
    IWordRepository words, IWordQueue queue, IAudioStore audio, TimeProvider clock, ILogger<WordsController> logger)
    : ControllerBase
{
    public record AddWordRequest(
        [Required, MaxLength(Word.MaxTextLength)] string Ukrainian,
        [MaxLength(Word.MaxTextLength)] string? Translation);

    public record WordResponse(int Id, string Ukrainian, string? Translation, DateTime CreatedAt, bool HasAudio);

    [HttpGet]
    public async Task<IEnumerable<WordResponse>> List(CancellationToken cancellationToken) =>
        (await words.ListAsync(OwnerId, cancellationToken)).Select(ToResponse);

    [HttpPost]
    public async Task<IActionResult> Add(AddWordRequest request, CancellationToken cancellationToken)
    {
        var word = new Word
        {
            OwnerId = OwnerId,
            Ukrainian = request.Ukrainian.Trim(),
            Translation = string.IsNullOrWhiteSpace(request.Translation) ? null : request.Translation.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };

        if (!await words.AddAsync(word, cancellationToken))
        {
            logger.LogInformation("Word {Ukrainian} already exists for owner {OwnerId}", word.Ukrainian, word.OwnerId);
            return Conflict();
        }

        // The word is saved either way; if the queue fails it just stays without translation and audio.
        try
        {
            await queue.EnqueueAsync(word.Id, cancellationToken);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Queueing word {WordId} for processing failed", word.Id);
        }

        return StatusCode(StatusCodes.Status201Created, ToResponse(word));
    }

    // Streamed through the API so the storage account stays private and the owner check applies.
    [HttpGet("{id:int}/audio")]
    public async Task<IActionResult> Audio(int id, CancellationToken cancellationToken)
    {
        var word = await words.GetAsync(id, cancellationToken);
        // Someone else's word is a 404 too, so IDs don't reveal which words exist.
        if (word is null || word.OwnerId != OwnerId || word.AudioBlobName is null)
        {
            return NotFound();
        }

        return File(await audio.OpenAsync(word.AudioBlobName, cancellationToken), "audio/mpeg");
    }

    // Entra puts the user's object ID in every access token; without it the token isn't a user token.
    private Guid OwnerId => Guid.Parse(User.FindFirst("oid")?.Value
        ?? throw new InvalidOperationException("Access token has no oid claim."));

    private static WordResponse ToResponse(Word word) => new(word.Id, word.Ukrainian, word.Translation, word.CreatedAt, word.AudioBlobName is not null);
}
