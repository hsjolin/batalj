using System.Collections.Concurrent;
using Batalj.Api.Models;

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
        _cleanupTimer = new Timer(CleanupExpired, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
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
        if (_cache.TryGetValue(key, out var entry) && entry.Expires > DateTime.UtcNow)
        {
            return entry.Data as T;
        }
        return null;
    }

    public void Set(string key, object data, int ttlMinutes = 5)
    {
        _cache[key] = new CacheEntry
        {
            Data = data,
            Expires = DateTime.UtcNow.AddMinutes(ttlMinutes)
        };
    }

    public PendingGroup? GetPendingGroupByToken(string token)
    {
        foreach (var entry in _cache.Values)
        {
            if (entry.Data is PendingGroup pending && pending.Token == token && entry.Expires > DateTime.UtcNow)
            {
                return pending;
            }
        }
        return null;
    }

    private void CleanupExpired(object? state)
    {
        var now = DateTime.UtcNow;
        var deletedCount = 0;

        foreach (var key in _cache.Keys.ToList())
        {
            if (_cache.TryGetValue(key, out var entry) && entry.Expires < now)
            {
                if (_cache.TryRemove(key, out _))
                {
                    deletedCount++;
                }
            }
        }

        if (deletedCount > 0)
        {
            _logger.LogInformation("Cache cleanup: removed {Count} expired entries", deletedCount);
        }
    }

    private class CacheEntry
    {
        public object Data { get; set; } = null!;
        public DateTime Expires { get; set; }
    }
}
