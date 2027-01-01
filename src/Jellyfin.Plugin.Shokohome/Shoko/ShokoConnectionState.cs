namespace Jellyfin.Plugin.Shokohome.Shoko;

/// <summary>
/// Thread-safe availability tracking for Shoko with exponential backoff so repeated failures do
/// not cause a request per homepage visit.
/// </summary>
public sealed class ShokoConnectionState
{
    private readonly object _lock = new();
    private readonly TimeProvider _time;
    private DateTimeOffset _nextAttemptAt = DateTimeOffset.MinValue;
    private bool _isAvailable;
    private int _consecutiveFailures;
    private string? _lastError;
    private DateTimeOffset? _lastSuccessAt;
    private DateTimeOffset? _lastFailureAt;

    public ShokoConnectionState(TimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? TimeProvider.System;
    }

    public bool IsAvailable
    {
        get { lock (_lock) { return _isAvailable; } }
    }

    public int ConsecutiveFailures
    {
        get { lock (_lock) { return _consecutiveFailures; } }
    }

    public string? LastError
    {
        get { lock (_lock) { return _lastError; } }
    }

    public DateTimeOffset? LastSuccessAt
    {
        get { lock (_lock) { return _lastSuccessAt; } }
    }

    public DateTimeOffset? LastFailureAt
    {
        get { lock (_lock) { return _lastFailureAt; } }
    }

    public ShokoConnectionSnapshot GetSnapshot()
    {
        lock (_lock)
        {
            return new ShokoConnectionSnapshot(_isAvailable, _consecutiveFailures, _lastError, _lastSuccessAt, _lastFailureAt, _nextAttemptAt);
        }
    }

    public bool ShouldAttempt()
    {
        lock (_lock)
        {
            return _time.GetUtcNow() >= _nextAttemptAt;
        }
    }

    public void ReportSuccess()
    {
        var now = _time.GetUtcNow();
        lock (_lock)
        {
            _isAvailable = true;
            _consecutiveFailures = 0;
            _lastError = null;
            _lastSuccessAt = now;
            _nextAttemptAt = DateTimeOffset.MinValue;
        }
    }

    public void ReportFailure(string error)
    {
        var now = _time.GetUtcNow();
        lock (_lock)
        {
            _isAvailable = false;
            _consecutiveFailures++;
            _lastError = error;
            _lastFailureAt = now;
            _nextAttemptAt = now + Backoff(_consecutiveFailures);
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _nextAttemptAt = DateTimeOffset.MinValue;
            _consecutiveFailures = 0;
            _lastError = null;
        }
    }

    public static TimeSpan Backoff(int consecutiveFailures)
    {
        var seconds = Math.Min(30, Math.Pow(2, Math.Clamp(consecutiveFailures, 1, 5)));
        return TimeSpan.FromSeconds(seconds);
    }
}

public sealed record ShokoConnectionSnapshot(
    bool IsAvailable,
    int ConsecutiveFailures,
    string? LastError,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastFailureAt,
    DateTimeOffset NextAttemptAt);
