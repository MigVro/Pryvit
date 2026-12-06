using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Pryvit.Application;
using Pryvit.Domain;

namespace Pryvit.Api.Controllers;

[ApiController]
[Route("words")]
public class WordsController(IWordRepository words, TimeProvider clock, ILogger<WordsController> logger) : ControllerBase
{
    public record AddWordRequest(
        [Required, MaxLength(Word.MaxTextLength)] string Ukrainian,
        [MaxLength(Word.MaxTextLength)] string? Translation);

    public record WordResponse(int Id, string Ukrainian, string? Translation, DateTime CreatedAt);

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

        return StatusCode(StatusCodes.Status201Created, ToResponse(word));
    }

    // Entra puts the user's object ID in every access token; without it the token isn't a user token.
    private Guid OwnerId => Guid.Parse(User.FindFirst("oid")?.Value
        ?? throw new InvalidOperationException("Access token has no oid claim."));

    private static WordResponse ToResponse(Word word) => new(word.Id, word.Ukrainian, word.Translation, word.CreatedAt);
}
