using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Application;
using Domain;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

// Pronouns aren't the user's words, so nothing is stored about them.
[ApiController]
[Route("pronouns")]
public class PronounsController(
    IAudioStore audio, ISpeech speech, ITranslator translator, ILogger<PronounsController> logger) : ControllerBase
{
    public record PronounCard(string Pronoun, string Frame, string Form);

    // Frame and pronoun must be the drill's own, so no other text gets spoken on our quota.
    public record SentenceRequest(
        [Required] GrammaticalCase? Case, [Required] string Pronoun, [Required] string Frame);

    public record SentenceResponse(string Sentence, string Translation);

    [HttpGet("drill")]
    public ActionResult<IEnumerable<PronounCard>> Drill([FromQuery, Required] GrammaticalCase? @case)
    {
        if (!PronounDrill.Frames.TryGetValue(@case!.Value, out var frames))
        {
            return BadRequest();
        }

        // Each pronoun once, in random order.
        var pronouns = PronounDrill.Pronouns.ToArray();
        Random.Shared.Shuffle(pronouns);
        return Ok(pronouns.Select(pronoun =>
        {
            var (frame, afterPreposition) = frames[Random.Shared.Next(frames.Length)];
            return new PronounCard(pronoun, frame, PronounDrill.Form(pronoun, @case.Value, afterPreposition));
        }));
    }

    [HttpGet("sentence")]
    public async Task<IActionResult> Sentence([FromQuery] SentenceRequest request, CancellationToken cancellationToken)
    {
        if (Build(request) is not { } sentence)
        {
            return BadRequest();
        }

        try
        {
            return Ok(new SentenceResponse(sentence, await translator.TranslateAsync(sentence, cancellationToken)));
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Translating the pronoun sentence {Sentence} failed", sentence);
            return Problem("The sentence couldn't be translated; try again in a minute.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("audio")]
    public async Task<IActionResult> Audio([FromQuery] SentenceRequest request, CancellationToken cancellationToken)
    {
        if (Build(request) is not { } sentence)
        {
            return BadRequest();
        }

        // Named like the word drills' recordings, by the text.
        var blobName = $"drill/{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sentence)))}.mp3";
        if (await audio.OpenAsync(blobName, cancellationToken) is { } stored)
        {
            return File(stored, "audio/mpeg");
        }

        byte[] spoken;
        try
        {
            spoken = await speech.SynthesizeSentenceAsync(sentence, cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Speaking the pronoun sentence {Sentence} failed", sentence);
            return Problem("The sentence couldn't be spoken; try again in a minute.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        await audio.SaveAsync(blobName, spoken, cancellationToken);
        return File(spoken, "audio/mpeg");
    }

    private static string? Build(SentenceRequest request)
    {
        if (!PronounDrill.Frames.TryGetValue(request.Case!.Value, out var frames)
            || !PronounDrill.Pronouns.Contains(request.Pronoun)
            || frames.FirstOrDefault(f => f.Text == request.Frame) is not { Text: { } frame } found)
        {
            return null;
        }

        return $"{frame} {PronounDrill.Form(request.Pronoun, request.Case.Value, found.AfterPreposition)}.";
    }
}
