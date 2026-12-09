using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Reqviora.Application.Features.Documents;
using Reqviora.Application.Features.VoiceProcessing;

namespace Reqviora.Infrastructure.Services;

public sealed class OpenAiCompatibleVoiceTranscriber(
    HttpClient http,
    IOptions<AiOptions> options, AiUsageRecorder? accounting = null) : IVoiceTranscriber
{
    public async Task<TranscriptDraft> TranscribeAsync(
        VoiceInputRequest request,
        Stream audioContent,
        CancellationToken cancellationToken = default)
    {
        InputStudioContractValidator.Validate(request);
        var value = options.Value;
        if (string.IsNullOrWhiteSpace(value.ApiKey))
            throw new InvalidOperationException("AI API key is not configured.");
        var format = ResolveFormat(value.TranscriptionModel, value.TranscriptionResponseFormat);
        var language = request.LanguageCode.StartsWith("ta", StringComparison.Ordinal) ? "ta" : "en";
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            // Read at most the declared remaining size plus one byte so
            // inconsistent storage content cannot cause unbounded buffering.
            var remaining = request.SizeBytes - buffer.Length;
            var count = remaining >= chunk.Length ? chunk.Length : (int)remaining + 1;
            var read = await audioContent.ReadAsync(chunk.AsMemory(0, count), cancellationToken);
            if (read == 0)
                break;
            if (read > remaining)
                throw new ArgumentException("Audio size does not match its metadata.", nameof(audioContent));
            buffer.Write(chunk, 0, read);
        }
        if (buffer.Length != request.SizeBytes)
            throw new ArgumentException("Audio size does not match its metadata.", nameof(audioContent));
        var bytes = buffer.ToArray();
        var body = await ExternalProviderProtocol.SendForTextAsync(http, () =>
        {
            var form = new MultipartFormDataContent();
            var audio = new ByteArrayContent(bytes);
            audio.Headers.ContentType = MediaTypeHeaderValue.Parse(request.MediaType);
            form.Add(audio, "file", "audio" + Extension(request.MediaType));
            form.Add(new StringContent(value.TranscriptionModel), "model");
            form.Add(new StringContent(language),
                value.TranscriptionModel.Equals("gpt-transcribe", StringComparison.OrdinalIgnoreCase) ? "languages[]" : "language");
            form.Add(new StringContent(format), "response_format");
            var message = new HttpRequestMessage(HttpMethod.Post, "audio/transcriptions") { Content = form };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value.ApiKey);
            return message;
        }, "TRANSCRIPTION", value.MaxAttempts, value.BaseRetryMilliseconds,
            value.MaxResponseCharacters, cancellationToken, accounting: accounting,
            accountingProvider: "openai_compatible_voice",
            readUsage: root => ExternalProviderProtocol.ReadTokenUsage(root,
                "usage", "input_tokens", "output_tokens", "total_tokens"));
        try
        {
            using var json = JsonDocument.Parse(body, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 32
            });
            var text = json.RootElement.GetProperty("text").GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(text))
                throw new ExternalProviderException("TRANSCRIPTION_INVALID_RESPONSE",
                    "Transcription provider returned an invalid response.");
        var segments = new List<TranscriptSegment>();
        if (json.RootElement.TryGetProperty("segments", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                var start = item.GetProperty("start").GetDouble();
                var end = item.GetProperty("end").GetDouble();
                var segmentText = item.GetProperty("text").GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(segmentText) && end > start)
                    segments.Add(new((long)(start * 1000), (long)(end * 1000), segmentText));
            }
        }
        if (segments.Count == 0)
            segments.Add(new(0, Math.Max(1, request.DurationSeconds) * 1000L, text));
        var draft = new TranscriptDraft(
            Guid.NewGuid(), request.AudioFileId, request.LanguageCode, text, text, 1, segments);
        VoiceTranscriptionContractValidator.Validate(draft);
        return draft;
        }
        catch (ExternalProviderException) { throw; }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or
                                           KeyNotFoundException or ArgumentException or FormatException or OverflowException)
        {
            throw new ExternalProviderException("TRANSCRIPTION_INVALID_RESPONSE",
                "Transcription provider returned an invalid response.");
        }
    }

    internal static string ResolveFormat(string model, string format)
    {
        if (format is not ("auto" or "json" or "verbose_json"))
            throw new InvalidOperationException("Unsupported transcription response format.");
        var jsonOnly = model.Equals("gpt-transcribe", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("gpt-4o-transcribe", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("gpt-4o-mini-transcribe", StringComparison.OrdinalIgnoreCase);
        if (format == "verbose_json" && jsonOnly)
            throw new InvalidOperationException("Configured transcription model does not support verbose_json.");
        return format == "auto" ? (jsonOnly ? "json" : "verbose_json") : format;
    }

    private static string Extension(string mediaType) => mediaType switch
    {
        "audio/wav" => ".wav",
        "audio/mpeg" => ".mp3",
        "audio/mp4" => ".m4a",
        "audio/webm" => ".webm",
        _ => throw new ArgumentException("Unsupported audio media type.")
    };
}
