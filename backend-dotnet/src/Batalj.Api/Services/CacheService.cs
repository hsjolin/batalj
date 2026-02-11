using System.Collections.Concurrent;

namespace Batalj.Api.Services;

public class CacheService : IHostedService, IDisposable
{
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new();
    private Timer? _cleanupTimer;
    private readonly ILogger<CacheService> _logger;

    public CacheService(ILogger<CacheService> logger)
    {
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cleanupTimer = new Timer(CleanupExpired, null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _cleanupTimer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _cleanupTimer?.Dispose();
    }

    public T? Get<T>(string key) where T : class
    {
        if (_cache.TryGetValue(key, out var entry) && !entry.IsExpired())
        {
            return entry.Data as T;
        }

        return null;
    }

    public void Invalidate(params string[] keys)
    {
        foreach(var key in keys)
        {
            foreach(var cacheEntry in _cache.Where(entry => entry.Key.StartsWith(key)))
            {
                _cache.TryRemove(cacheEntry.Key, out _);
            }
        }
    }

    public void Set(string key, object? data, TimeSpan? ttl = null)
    {
        _cache[key] = new CacheEntry
        {
            Data = data,
            TimeToLive = ttl ?? TimeSpan.FromMinutes(5)
        };
    }

    public T? ReadThrough<T>(string key, Func<T?> createFunc, TimeSpan? ttl)
        where T : class
    {
        var result = Get<T>(key);
        if (result != null)
        {
            return result;
        }

        result = createFunc();
        if (result == null)
        {
            return null;
        }

        Set(key, result, ttl);
        return result;
    }

    public async Task<T?> ReadThroughAsync<T>(string key, Func<Task<T>> createFunc, TimeSpan? ttl)
        where T : class
    {
        var result = Get<T>(key);
        if (result != null)
        {
            return result;
        }

        result = await createFunc();
        if (result == null)
        {
            return null;
        }

        Set(key, result, ttl);
        return result;
    }

    private void CleanupExpired(object? state)
    {
        var now = DateTime.UtcNow;
        var deletedCount = 0;
        var refreshCount = 0;

        foreach (var key in _cache.Keys.ToList())
        {
            if (!_cache.TryGetValue(key, out var entry) || !entry.IsExpired())
            {
                continue;
            }

            if (_cache.TryRemove(key, out _))
            {
                deletedCount++;
            }
        }

        if (deletedCount + refreshCount > 0)
        {
            _logger.LogInformation("Cache cleanup: removed {Count} and refreshed {Count} expired entries",
                deletedCount, refreshCount);
        }
    }

    public class CacheEntry
    {
        public object? Data { get; set; } = null;
        public TimeSpan TimeToLive { get; set; }
        public DateTime Expires { get => field.Add(TimeToLive); } = DateTime.UtcNow;

        internal bool IsExpired()
        {
            return DateTime.UtcNow >= Expires;
        }
    }
}
