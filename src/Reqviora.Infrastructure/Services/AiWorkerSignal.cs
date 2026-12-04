namespace Reqviora.Infrastructure.Services;

public sealed class AiWorkerSignal
{
    private Poll? _lastPoll;
    private readonly SemaphoreSlim _workAvailable = new(0, 1);

    // Coalesce local enqueue notifications; periodic polling still discovers work
    // from other instances, expired leases and scheduled retries.
    public void NotifyWorkAvailable()
    {
        try { _workAvailable.Release(); }
        catch (SemaphoreFullException) { }
    }

    public Task<bool> WaitForWorkAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _workAvailable.WaitAsync(timeout, cancellationToken);

    public Poll? LastPoll => Volatile.Read(ref _lastPoll);

    public void Record(DateTimeOffset at, bool succeeded) =>
        Volatile.Write(ref _lastPoll, new Poll(at, succeeded));

    public sealed record Poll(DateTimeOffset At, bool Succeeded);
}
