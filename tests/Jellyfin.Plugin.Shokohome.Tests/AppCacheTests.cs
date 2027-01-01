using Jellyfin.Plugin.Shokohome.Caching;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class AppCacheTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Stale = TimeSpan.FromMinutes(30);

    [Fact]
    public async Task GetOrCreate_CachesValueWithinTtl()
    {
        var time = new FakeTimeProvider();
        var cache = new AppCache(time);
        var calls = 0;
        Task<string?> Factory(CancellationToken _)
        {
            calls++;
            return Task.FromResult<string?>("value" + calls);
        }

        var first = await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(4));
        var second = await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);

        Assert.Equal("value1", first);
        Assert.Equal("value1", second);
        Assert.Equal(1, calls);
        var snapshot = cache.GetSnapshot();
        Assert.Equal(1, snapshot.Hits);
        Assert.Equal(1, snapshot.Misses);
        Assert.Equal(1, snapshot.Entries);
    }

    [Fact]
    public async Task GetOrCreate_ReloadsAfterExpiryAndStaleWindow()
    {
        var time = new FakeTimeProvider();
        var cache = new AppCache(time);
        var calls = 0;
        Task<string?> Factory(CancellationToken _) => Task.FromResult<string?>("v" + ++calls);

        await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        time.Advance(Ttl + Stale + TimeSpan.FromSeconds(1));
        var second = await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);

        Assert.Equal("v2", second);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task GetOrCreate_WithinStaleWindow_ReturnsStaleAndRefreshesInBackground()
    {
        var time = new FakeTimeProvider();
        var cache = new AppCache(time);
        var calls = 0;
        Task<string?> Factory(CancellationToken _) => Task.FromResult<string?>("v" + ++calls);

        await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        time.Advance(Ttl + TimeSpan.FromMinutes(1));
        var stale = await AppCacheTestHelpers.WaitAsync(cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None), TimeSpan.FromSeconds(2));

        Assert.Equal("v1", stale);

        // Background refresh completes quickly; the entry is replaced with v2.
        await AppCacheTestHelpers.WaitUntilAsync(() => cache.TryGet<string>("k", out var v) && v == "v2", TimeSpan.FromSeconds(5));

        var fresh = await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        Assert.Equal("v2", fresh);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task GetOrCreate_CoalescesConcurrentLoads()
    {
        var cache = new AppCache(new FakeTimeProvider());
        var gate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<string?> Factory(CancellationToken _)
        {
            Interlocked.Increment(ref calls);
            return gate.Task;
        }

        var first = cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        var second = cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        gate.SetResult("shared");

        var results = await Task.WhenAll(first, second);

        Assert.Equal(new[] { "shared", "shared" }, results);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task GetOrCreate_DoesNotCacheFailures_AndCountsThem()
    {
        var cache = new AppCache(new FakeTimeProvider());
        var calls = 0;
        Task<string?> Factory(CancellationToken _)
        {
            calls++;
            throw new InvalidOperationException("boom");
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None));

        Assert.Equal(2, calls);
        var snapshot = cache.GetSnapshot();
        Assert.Equal(2, snapshot.Failures);
        Assert.Equal(0, snapshot.Entries);
    }

    [Fact]
    public async Task GetOrCreate_FactoryReturningNull_IsNotCached()
    {
        var cache = new AppCache(new FakeTimeProvider());
        var calls = 0;
        Task<string?> Factory(CancellationToken _)
        {
            calls++;
            return Task.FromResult<string?>(null);
        }

        await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);
        await cache.GetOrCreateAsync("k", Factory, Ttl, Stale, CancellationToken.None);

        Assert.Equal(2, calls);
        Assert.Equal(0, cache.GetSnapshot().Entries);
    }

    [Fact]
    public void Remove_RemoveByPrefix_Clear_Work()
    {
        var cache = new AppCache(new FakeTimeProvider());
        cache.Set("a:1", "x", Ttl, TimeSpan.Zero);
        cache.Set("a:2", "y", Ttl, TimeSpan.Zero);
        cache.Set("b:1", "z", Ttl, TimeSpan.Zero);

        Assert.True(cache.Remove("a:1"));
        Assert.False(cache.Remove("a:1"));
        Assert.Equal(1, cache.RemoveByPrefix("a:"));
        Assert.Equal(0, cache.RemoveByPrefix("a:"));

        cache.Set("a:3", "x", Ttl, TimeSpan.Zero);
        cache.Clear();
        Assert.Equal(0, cache.GetSnapshot().Entries);
    }

    [Fact]
    public async Task TryGet_OnlyReturnsFreshValues()
    {
        var time = new FakeTimeProvider();
        var cache = new AppCache(time);
        await cache.GetOrCreateAsync("k", _ => Task.FromResult<string?>("v"), Ttl, Stale, CancellationToken.None);

        Assert.True(cache.TryGet<string>("k", out var fresh));
        Assert.Equal("v", fresh);

        time.Advance(Ttl + TimeSpan.FromSeconds(1));
        Assert.False(cache.TryGet<string>("k", out _));
    }

    [Fact]
    public async Task Snapshot_ListsKeysAndStaleness()
    {
        var time = new FakeTimeProvider();
        var cache = new AppCache(time);
        await cache.GetOrCreateAsync("b", _ => Task.FromResult<string?>("1"), Ttl, Stale, CancellationToken.None);
        await cache.GetOrCreateAsync("a", _ => Task.FromResult<string?>("2"), Ttl, Stale, CancellationToken.None);
        time.Advance(Ttl + TimeSpan.FromMinutes(1));

        var snapshot = cache.GetSnapshot();

        Assert.Equal(new[] { "a", "b" }, snapshot.Keys.Select(k => k.Key).ToArray());
        Assert.All(snapshot.Keys, k => Assert.True(k.IsStale));
    }

    [Fact]
    public async Task CancelledWaiter_DoesNotCancelSharedLoad()
    {
        var cache = new AppCache(new FakeTimeProvider());
        var gate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource();

        var cancelled = cache.GetOrCreateAsync("k", _ => gate.Task, Ttl, Stale, cts.Token);
        var waiting = cache.GetOrCreateAsync("k", _ => gate.Task, Ttl, Stale, CancellationToken.None);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        gate.SetResult("still-loaded");

        Assert.Equal("still-loaded", await waiting);
    }
}

internal static class AppCacheTestHelpers
{
    public static async Task<T?> WaitAsync<T>(Task<T?> task, TimeSpan timeout)
    {
        var completed = await Task.WhenAny(task, Task.Delay(timeout));
        Assert.Same(task, completed);
        return await task;
    }

    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(condition(), "Condition was not met within the timeout.");
    }
}
