using System.Security;
using System.Text;
using Azure.Core;
using Microsoft.Extensions.Options;
using Application;

namespace Infrastructure;

public class SpeechOptions
{
    public string Region { get; set; } = "";

    /// <summary>The Speech resource's Azure resource ID; Entra tokens must name it.</summary>
    public string ResourceId { get; set; } = "";
}

/// <summary>Speech text-to-speech over REST: the Speech SDK needs native libraries, this needs only HTTP.</summary>
public class AzureSpeech(HttpClient http, TokenCredential credential, IOptions<SpeechOptions> options) : ISpeech
{
    // Polina reads the bare кіт like кінь; Ostap doesn't.
    private const string WordVoice = "uk-UA-OstapNeural";
    private const string SentenceVoice = "uk-UA-PolinaNeural";
    private static readonly TokenRequestContext TokenScope = new(["https://cognitiveservices.azure.com/.default"]);

    public Task<byte[]> SynthesizeWordAsync(string ukrainian, CancellationToken cancellationToken) =>
        SynthesizeAsync(WordVoice, ukrainian, cancellationToken);

    public Task<byte[]> SynthesizeSentenceAsync(string ukrainian, CancellationToken cancellationToken) =>
        SynthesizeAsync(SentenceVoice, ukrainian, cancellationToken);

    private async Task<byte[]> SynthesizeAsync(string voice, string ukrainian, CancellationToken cancellationToken)
    {
        var token = await credential.GetTokenAsync(TokenScope, cancellationToken);
        var ssml = $"<speak version='1.0' xml:lang='uk-UA'><voice name='{voice}'>{SecurityElement.Escape(ukrainian)}</voice></speak>";

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://{options.Value.Region}.tts.speech.microsoft.com/cognitiveservices/v1");
        // Regional endpoint with an Entra token: the token is wrapped as aad#<resource ID>#<token>.
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer aad#{options.Value.ResourceId}#{token.Token}");
        request.Headers.Add("X-Microsoft-OutputFormat", "audio-16khz-32kbitrate-mono-mp3");
        request.Headers.UserAgent.ParseAdd("Pryvit");
        request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Speech synthesis failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}",
                null, response.StatusCode);
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }
}
