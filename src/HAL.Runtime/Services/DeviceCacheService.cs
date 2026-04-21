using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Models;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// In-memory cache service for device data.
    /// </summary>
    public class DeviceCacheService : IDeviceCache
    {
        private readonly ConcurrentDictionary<string, CacheItem> _cache;
        private readonly ILogger _logger;
        private readonly object _statsLock = new object();
        private TimeSpan _defaultExpiry = TimeSpan.FromMinutes(15);
        private long _hits;
        private long _misses;

        private class CacheItem
        {
            public object Data { get; set; }
            public DateTime CachedAt { get; set; }
            public DateTime? ExpiresAt { get; set; }
            public string DeviceId { get; set; }
            public string Key { get; set; }
        }

        public DeviceCacheService(ILogger<DeviceCacheService> logger = null)
        {
            _cache = new ConcurrentDictionary<string, CacheItem>();
            _logger = logger;
        }

        public Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(string deviceId, CancellationToken ct = default)
        {
            return GetAsync<IEnumerable<Person>>(deviceId, "users", ct);
        }

        public Task<OperationResult> SetUsersAsync(string deviceId, IEnumerable<Person> users, TimeSpan? expiry = null, CancellationToken ct = default)
        {
            return SetAsync(deviceId, "users", users.ToList(), expiry, ct);
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(string deviceId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            var key = $"logs_{from?.Ticks ?? 0}_{to?.Ticks ?? 0}";
            return GetAsync<IEnumerable<AttendanceLog>>(deviceId, key, ct);
        }

        public Task<OperationResult> SetLogsAsync(string deviceId, IEnumerable<AttendanceLog> logs, TimeSpan? expiry = null, CancellationToken ct = default)
        {
            var key = "logs_0_0"; // Default key for all logs
            return SetAsync(deviceId, key, logs.ToList(), expiry, ct);
        }

        public Task<OperationResult<T>> GetAsync<T>(string deviceId, string key, CancellationToken ct = default)
        {
            var cacheKey = GetCacheKey(deviceId, key);

            if (_cache.TryGetValue(cacheKey, out var item))
            {
                if (!item.ExpiresAt.HasValue || item.ExpiresAt.Value > DateTime.UtcNow)
                {
                    IncrementHits();
                    _logger?.LogDebug("Cache hit for {DeviceId}:{Key}", deviceId, key);

                    if (item.Data is T typedData)
                    {
                        return Task.FromResult(OperationResult<T>.Ok(typedData));
                    }
                }
                else
                {
                    // Expired, remove it
                    _cache.TryRemove(cacheKey, out _);
                }
            }

            IncrementMisses();
            _logger?.LogDebug("Cache miss for {DeviceId}:{Key}", deviceId, key);
            return Task.FromResult(OperationResult<T>.Fail("Cache miss"));
        }

        public Task<OperationResult> SetAsync<T>(string deviceId, string key, T value, TimeSpan? expiry = null, CancellationToken ct = default)
        {
            var cacheKey = GetCacheKey(deviceId, key);
            var expiresAt = DateTime.UtcNow + (expiry ?? _defaultExpiry);

            var item = new CacheItem
            {
                Data = value,
                CachedAt = DateTime.UtcNow,
                ExpiresAt = expiresAt,
                DeviceId = deviceId,
                Key = key
            };

            _cache[cacheKey] = item;

            _logger?.LogDebug("Cached {DeviceId}:{Key}, expires at {ExpiresAt}", deviceId, key, expiresAt);

            return Task.FromResult(OperationResult.Ok());
        }

        public async Task<OperationResult<T>> GetOrSetAsync<T>(
            string deviceId,
            string key,
            Func<CancellationToken, Task<OperationResult<T>>> factory,
            TimeSpan? expiry = null,
            CancellationToken ct = default)
        {
            var cached = await GetAsync<T>(deviceId, key, ct);
            if (cached.Success)
            {
                return cached;
            }

            var result = await factory(ct);
            if (result.Success)
            {
                await SetAsync(deviceId, key, result.Data, expiry, ct);
            }

            return result;
        }

        public Task<OperationResult> RemoveAsync(string deviceId, string key, CancellationToken ct = default)
        {
            var cacheKey = GetCacheKey(deviceId, key);
            _cache.TryRemove(cacheKey, out _);

            _logger?.LogDebug("Removed cache entry {DeviceId}:{Key}", deviceId, key);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ClearDeviceAsync(string deviceId, CancellationToken ct = default)
        {
            var keysToRemove = _cache.Keys.Where(k => k.StartsWith($"{deviceId}:")).ToList();

            foreach (var key in keysToRemove)
            {
                _cache.TryRemove(key, out _);
            }

            _logger?.LogInformation("Cleared {Count} cache entries for device {DeviceId}", keysToRemove.Count, deviceId);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ClearAllAsync(CancellationToken ct = default)
        {
            var count = _cache.Count;
            _cache.Clear();

            _logger?.LogInformation("Cleared all {Count} cache entries", count);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<bool> ExistsAsync(string deviceId, string key, CancellationToken ct = default)
        {
            var cacheKey = GetCacheKey(deviceId, key);

            if (_cache.TryGetValue(cacheKey, out var item))
            {
                if (!item.ExpiresAt.HasValue || item.ExpiresAt.Value > DateTime.UtcNow)
                {
                    return Task.FromResult(true);
                }
            }

            return Task.FromResult(false);
        }

        public Task<CacheEntry<T>> GetEntryAsync<T>(string deviceId, string key, CancellationToken ct = default)
        {
            var cacheKey = GetCacheKey(deviceId, key);

            if (_cache.TryGetValue(cacheKey, out var item) && item.Data is T typedData)
            {
                return Task.FromResult(new CacheEntry<T>
                {
                    Data = typedData,
                    CachedAt = item.CachedAt,
                    ExpiresAt = item.ExpiresAt,
                    DeviceId = item.DeviceId,
                    Key = item.Key
                });
            }

            return Task.FromResult<CacheEntry<T>>(null);
        }

        public CacheStatistics GetStatistics()
        {
            lock (_statsLock)
            {
                return new CacheStatistics
                {
                    Hits = _hits,
                    Misses = _misses,
                    TotalEntries = _cache.Count
                };
            }
        }

        public void SetDefaultExpiry(TimeSpan expiry)
        {
            _defaultExpiry = expiry;
            _logger?.LogInformation("Default cache expiry set to {Expiry}s", expiry.TotalSeconds);
        }

        public Task<OperationResult<int>> CleanupExpiredAsync(CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var expiredKeys = _cache
                .Where(kvp => kvp.Value.ExpiresAt.HasValue && kvp.Value.ExpiresAt.Value <= now)
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in expiredKeys)
            {
                _cache.TryRemove(key, out _);
            }

            _logger?.LogInformation("Cleaned up {Count} expired cache entries", expiredKeys.Count);

            return Task.FromResult(OperationResult<int>.Ok(expiredKeys.Count));
        }

        private string GetCacheKey(string deviceId, string key)
        {
            return $"{deviceId}:{key}";
        }

        private void IncrementHits()
        {
            Interlocked.Increment(ref _hits);
        }

        private void IncrementMisses()
        {
            Interlocked.Increment(ref _misses);
        }
    }
}
