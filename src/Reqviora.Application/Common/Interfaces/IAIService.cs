namespace Reqviora.Application.Common.Interfaces;

public interface IAIService
{
    Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default);
    Task<string> CompleteJsonAsync(string prompt, CancellationToken cancellationToken = default) =>
        CompleteAsync(prompt, cancellationToken);
}
