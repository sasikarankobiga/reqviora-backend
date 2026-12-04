namespace Reqviora.Application.Common.Interfaces;

public interface IAIService
{
    Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default);
    Task<string> CompleteJsonAsync(string prompt, CancellationToken cancellationToken = default) =>
        CompleteAsync(prompt, cancellationToken);

    string? ProviderName => null;

    async Task<AiCompletion> CompleteWithUsageAsync(string prompt, bool structured,
        CancellationToken cancellationToken = default) =>
        new(structured ? await CompleteJsonAsync(prompt, cancellationToken) :
            await CompleteAsync(prompt, cancellationToken));
}

public sealed record AiCompletion(string Text, AiTokenUsage? Usage = null);
public sealed record AiTokenUsage(int? InputTokens, int? OutputTokens, int? TotalTokens);
