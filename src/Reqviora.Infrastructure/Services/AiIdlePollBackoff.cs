namespace Reqviora.Infrastructure.Services;

/// <summary>Bounded exponential idle polling; successful work resets the delay.</summary>
public sealed class AiIdlePollBackoff
{
    private readonly int _minimum;
    private readonly int _maximum;
    private int _next;

    public AiIdlePollBackoff(int minimumMilliseconds, int maximumMilliseconds)
    {
        _minimum = Math.Clamp(minimumMilliseconds, 100, 30_000);
        _maximum = Math.Clamp(maximumMilliseconds, _minimum, 30_000);
        _next = _minimum;
    }

    public TimeSpan NextDelay()
    {
        var delay = _next;
        _next = Math.Min(_maximum, _next * 2);
        return TimeSpan.FromMilliseconds(delay);
    }

    public void Reset() => _next = _minimum;
}
