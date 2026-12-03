using System.Net;
using System.Text;
using System.Text.Json;
using Reqviora.Application.Common.Interfaces;

namespace Reqviora.Infrastructure.Services;

public sealed class ExternalProviderException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Code { get; } = code;
}

internal static class ExternalProviderProtocol
{
    public static AiTokenUsage? ReadTokenUsage(JsonElement root, string property, string input, string output, string total)
    {
        if (!root.TryGetProperty(property, out var usage) || usage.ValueKind != JsonValueKind.Object)
            return null;
        var tokens = new AiTokenUsage(ReadCount(usage, input), ReadCount(usage, output), ReadCount(usage, total));
        return tokens is { InputTokens: null, OutputTokens: null, TotalTokens: null } ? null : tokens;
    }

    private static int? ReadCount(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var count) && count >= 0 ? count : null;

    public static async Task<string> SendForTextAsync(
        HttpClient http,
        Func<HttpRequestMessage> createRequest,
        string providerName,
        int maxAttempts,
        int baseRetryMilliseconds,
        int maxResponseCharacters,
        CancellationToken cancellationToken,
        bool respectRetryAfter = false,
        AiUsageRecorder? accounting = null,
        string? accountingProvider = null,
        Func<JsonElement, AiTokenUsage?>? readUsage = null)
    {
        maxAttempts = Math.Clamp(maxAttempts, 1, 5);
        baseRetryMilliseconds = Math.Clamp(baseRetryMilliseconds, 10, 5000);
        maxResponseCharacters = Math.Clamp(maxResponseCharacters, 1_000, 4_000_000);
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using var request = createRequest();
                await using var tracked = accounting is null || accountingProvider is null
                    ? null : await accounting.StartAsync(accountingProvider, cancellationToken);
                using var response = await http.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (tracked is not null) tracked.HttpStatus = (int)response.StatusCode;
                if (IsTransient(response.StatusCode) && attempt < maxAttempts)
                {
                    if (tracked is not null) await tracked.DisposeAsync();
                    var retryAfter = respectRetryAfter ? response.Headers.RetryAfter : null;
                    var providerDelay = retryAfter?.Delta ??
                        (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.Zero);
                    if (providerDelay > TimeSpan.FromMinutes(10))
                        throw new ExternalProviderException(
                            $"{providerName.ToUpperInvariant()}_HTTP_{(int)response.StatusCode}",
                            $"{providerName} provider is temporarily unavailable.");
                    var localDelay = TimeSpan.FromMilliseconds(baseRetryMilliseconds * attempt);
                    await Task.Delay(providerDelay > localDelay ? providerDelay : localDelay, cancellationToken);
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                    throw new ExternalProviderException(
                        $"{providerName.ToUpperInvariant()}_HTTP_{(int)response.StatusCode}",
                        $"{providerName} provider returned HTTP {(int)response.StatusCode}.");
                var body = await ReadBoundedAsync(response.Content, providerName, maxResponseCharacters, cancellationToken);
                if (tracked is not null)
                {
                    tracked.BodyRead = true;
                    if (readUsage is not null)
                    {
                        try
                        {
                            using var json = JsonDocument.Parse(body, new JsonDocumentOptions
                                { AllowDuplicateProperties = false, MaxDepth = 32 });
                            if (json.RootElement.ValueKind == JsonValueKind.Object)
                                tracked.Tokens = readUsage(json.RootElement);
                        }
                        catch (JsonException) { }
                    }
                }
                return body;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt < maxAttempts)
                {
                    await DelayAsync(attempt, baseRetryMilliseconds, cancellationToken);
                    continue;
                }
                throw new ExternalProviderException($"{providerName.ToUpperInvariant()}_TIMEOUT",
                    $"{providerName} provider timed out.");
            }
            catch (HttpRequestException) when (attempt < maxAttempts)
            {
                await DelayAsync(attempt, baseRetryMilliseconds, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                throw new ExternalProviderException($"{providerName.ToUpperInvariant()}_UNAVAILABLE",
                    $"{providerName} provider is unavailable.", exception);
            }
        }
        throw new ExternalProviderException($"{providerName.ToUpperInvariant()}_RETRY_LIMIT",
            $"{providerName} provider retry limit was reached.");
    }

    internal static async Task<string> ReadBoundedAsync(HttpContent content, string providerName,
        int maxCharacters, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, leaveOpen: false);
        var result = new StringBuilder(Math.Min(maxCharacters, 16_384));
        var buffer = new char[Math.Min(4096, maxCharacters + 1)];
        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0) break;
            if (result.Length + read > maxCharacters)
                throw new ExternalProviderException($"{providerName.ToUpperInvariant()}_RESPONSE_TOO_LARGE",
                    $"{providerName} provider response exceeded the configured limit.");
            result.Append(buffer, 0, read);
        }
        if (string.IsNullOrWhiteSpace(result.ToString()))
            throw new ExternalProviderException($"{providerName.ToUpperInvariant()}_EMPTY_RESPONSE",
                $"{providerName} provider returned an empty response.");
        return result.ToString();
    }

    private static Task DelayAsync(int attempt, int baseMilliseconds, CancellationToken cancellationToken) =>
        Task.Delay(TimeSpan.FromMilliseconds(baseMilliseconds * attempt), cancellationToken);

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;
}
