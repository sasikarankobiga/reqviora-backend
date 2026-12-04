using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;

namespace Reqviora.Infrastructure.Services;

public sealed class GeminiAiService(HttpClient http, IOptions<AiOptions> options, AiUsageRecorder? accounting = null) : IAIService
{
    public static bool IsConfigured(AiOptions options) =>
        !string.IsNullOrWhiteSpace(options.GeminiApiKey) &&
        options.GeminiModel is { Length: > 0 and <= 128 } model &&
        model.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    public string ProviderName => "gemini";

    public async Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default) =>
        (await CompleteWithUsageAsync(prompt, structured: false, cancellationToken)).Text;

    public async Task<string> CompleteJsonAsync(string prompt, CancellationToken cancellationToken = default) =>
        (await CompleteWithUsageAsync(prompt, structured: true, cancellationToken)).Text;

    public async Task<AiCompletion> CompleteWithUsageAsync(string prompt, bool structured,
        CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!settings.Enabled || !IsConfigured(settings))
            throw new InvalidOperationException("Gemini is disabled or missing configuration.");
        if (string.IsNullOrWhiteSpace(prompt))
            throw new ArgumentException("An AI prompt is required.", nameof(prompt));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 10, 600)));
        string body;
        try
        {
            body = await ExternalProviderProtocol.SendForTextAsync(http, () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post,
                    $"https://generativelanguage.googleapis.com/v1beta/models/{settings.GeminiModel}:generateContent");
                request.Headers.Add("x-goog-api-key", settings.GeminiApiKey);
                request.Content = JsonContent.Create(new
                {
                    contents = new[] { new { role = "user", parts = new[] { new { text = prompt } } } },
                    generationConfig = new { responseMimeType = structured ? "application/json" : "text/plain" }
                });
                return request;
            }, "Gemini", settings.MaxAttempts, settings.BaseRetryMilliseconds, settings.MaxResponseCharacters,
                deadline.Token, respectRetryAfter: true, accounting: accounting, accountingProvider: ProviderName,
                readUsage: ReadUsage);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ExternalProviderException("GEMINI_TIMEOUT", "Gemini provider timed out.");
        }

        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 32
            });
            var candidate = document.RootElement.GetProperty("candidates")[0];
            if (candidate.GetProperty("finishReason").GetString() != "STOP")
                throw new JsonException();
            var parts = candidate.GetProperty("content").GetProperty("parts");
            var text = string.Concat(parts.EnumerateArray()
                .Where(part => !part.TryGetProperty("thought", out var thought) || thought.ValueKind != JsonValueKind.True)
                .Where(part => part.TryGetProperty("text", out _))
                .Select(part => part.GetProperty("text").GetString())).Trim();
            if (string.IsNullOrWhiteSpace(text)) throw new JsonException();
            return new(text, ReadUsage(document.RootElement));
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or
                                           KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new ExternalProviderException("GEMINI_INVALID_RESPONSE",
                "Gemini returned no usable completion.", exception);
        }
    }

    private static AiTokenUsage? ReadUsage(JsonElement root) => ExternalProviderProtocol.ReadTokenUsage(root,
        "usageMetadata", "promptTokenCount", "candidatesTokenCount", "totalTokenCount");
}
