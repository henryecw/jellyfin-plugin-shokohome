using System.Collections.Concurrent;

namespace Jellyfin.Plugin.Shokohome.Caching;

/// <summary>
/// Keyed in-memory cache for shared, non-user data with TTL, stale-while-revalidate,
/// request coalescing and basic statistics. User-specific data must never be stored here.
/// </summary>
public sealed class AppCache
{
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Lazy<Task<object?>>> _inflight = new(StringComparer.Ordinal);
    private long _hits;
    private long _staleHits;
    private long _misses;
    private long _failures;

    public AppCache(TimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? TimeProvider.System;
    }

    public sealed record Entry(string Key, object? Value, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset StaleUntil);

    public sealed record CacheSnapshot(int Entries, long Hits, long StaleHits, long Misses, long Failures, IReadOnlyList<CacheEntryInfo> Keys);

    public sealed record CacheEntryInfo(string Key, DateTimeOffset ExpiresAt, DateTimeOffset StaleUntil, bool IsStale);

    /// <summary>
    /// Returns the cached value or loads it. Expired values inside the stale window are returned
    /// immediately while a background refresh is started. Concurrent misses for one key share a
    /// single factory invocation.
    /// </summary>
    public async Task<T?> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T?>> factory,
        TimeSpan ttl,
        TimeSpan staleWindow,
        CancellationToken cancellationToken)
        where T : class
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(factory);

        var now = _time.GetUtcNow();
        if (_entries.TryGetValue(key, out var entry) && entry.Value is T typed)
        {
            if (now < entry.ExpiresAt)
            {
                Interlocked.Increment(ref _hits);
                return typed;
            }

            if (now < entry.StaleUntil && staleWindow > TimeSpan.Zero)
            {
                Interlocked.Increment(ref _staleHits);
                StartBackgroundRefresh(key, factory, ttl, staleWindow);
                return typed;
            }
        }

        Interlocked.Increment(ref _misses);
        return await LoadAsync(key, factory, ttl, staleWindow, cancellationToken).ConfigureAwait(false);
    }

    public bool TryGet<T>(string key, out T? value)
        where T : class
    {
        if (_entries.TryGetValue(key, out var entry) && entry.Value is T typed && _time.GetUtcNow() < entry.ExpiresAt)
        {
            value = typed;
            return true;
        }

        value = null;
        return false;
    }

    public void Set<T>(string key, T value, TimeSpan ttl, TimeSpan staleWindow)
        where T : class
    {
        var now = _time.GetUtcNow();
        _entries[key] = new Entry(key, value, now, now + ttl, now + ttl + (staleWindow > TimeSpan.Zero ? staleWindow : TimeSpan.Zero));
    }

    public bool Remove(string key)
    {
        return _entries.TryRemove(key, out _);
    }

    public int RemoveByPrefix(string prefix)
    {
        var removed = 0;
        foreach (var key in _entries.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal) && _entries.TryRemove(key, out _))
            {
                removed++;
            }
        }

        return removed;
    }

    public void Clear()
    {
        _entries.Clear();
    }

    public CacheSnapshot GetSnapshot()
    {
        var now = _time.GetUtcNow();
        var keys = _entries.Values
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => new CacheEntryInfo(e.Key, e.ExpiresAt, e.StaleUntil, now >= e.ExpiresAt))
            .ToList();

        return new CacheSnapshot(
            keys.Count,
            Interlocked.Read(ref _hits),
            Interlocked.Read(ref _staleHits),
            Interlocked.Read(ref _misses),
            Interlocked.Read(ref _failures),
            keys);
    }

    private async Task<T?> LoadAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, TimeSpan ttl, TimeSpan staleWindow, CancellationToken cancellationToken)
        where T : class
    {
        var lazy = new Lazy<Task<object?>>(
            () => RunSharedAsync(key, factory, ttl, staleWindow),
            LazyThreadSafetyMode.ExecutionAndPublication);

        var inflight = _inflight.GetOrAdd(key, lazy);
        var task = (Task<object?>)inflight.Value;

        // The shared load is not tied to the first caller's cancellation token; a caller that goes
        // away only stops waiting.
        var result = await task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return result as T;
    }

    private async Task<object?> RunSharedAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, TimeSpan ttl, TimeSpan staleWindow)
        where T : class
    {
        try
        {
            var value = await factory(CancellationToken.None).ConfigureAwait(false);
            if (value is not null)
            {
                Set(key, value, ttl, staleWindow);
            }

            return value;
        }
        catch
        {
            Interlocked.Increment(ref _failures);
            throw;
        }
        finally
        {
            _inflight.TryRemove(key, out _);
        }
    }

    private void StartBackgroundRefresh<T>(string key, Func<CancellationToken, Task<T?>> factory, TimeSpan ttl, TimeSpan staleWindow)
        where T : class
    {
        var lazy = new Lazy<Task<object?>>(
            () => RunSharedAsync(key, factory, ttl, staleWindow),
            LazyThreadSafetyMode.ExecutionAndPublication);

        if (_inflight.TryAdd(key, lazy))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await ((Task<object?>)lazy.Value).ConfigureAwait(false);
                }
                catch
                {
                    // Background refresh failures are counted in RunSharedAsync; the stale value stays cached.
                }
            });
        }
    }
}
