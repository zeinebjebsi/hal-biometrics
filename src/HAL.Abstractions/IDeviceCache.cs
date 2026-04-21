using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Cache entry with metadata.
    /// </summary>
    public class CacheEntry<T>
    {
        public T Data { get; set; }
        public DateTime CachedAt { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public string DeviceId { get; set; }
        public string Key { get; set; }
        public bool IsExpired => ExpiresAt.HasValue && DateTime.UtcNow > ExpiresAt.Value;
    }

    /// <summary>
    /// Cache statistics.
    /// </summary>
    public class CacheStatistics
    {
        public long Hits { get; set; }
        public long Misses { get; set; }
        public long TotalEntries { get; set; }
        public long TotalSize { get; set; }
        public double HitRate => Hits + Misses > 0 ? (double)Hits / (Hits + Misses) : 0;
    }

    /// <summary>
    /// Service for caching device data to support offline operations and reduce device load.
    /// </summary>
    public interface IDeviceCache
    {
        /// <summary>
        /// Get cached users for a device.
        /// </summary>
        Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Cache users for a device.
        /// </summary>
        Task<OperationResult> SetUsersAsync(string deviceId, IEnumerable<Person> users, TimeSpan? expiry = null, CancellationToken ct = default);

        /// <summary>
        /// Get cached attendance logs.
        /// </summary>
        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(string deviceId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default);

        /// <summary>
        /// Cache attendance logs.
        /// </summary>
        Task<OperationResult> SetLogsAsync(string deviceId, IEnumerable<AttendanceLog> logs, TimeSpan? expiry = null, CancellationToken ct = default);

        /// <summary>
        /// Get a cached value by key.
        /// </summary>
        Task<OperationResult<T>> GetAsync<T>(string deviceId, string key, CancellationToken ct = default);

        /// <summary>
        /// Set a cached value.
        /// </summary>
        Task<OperationResult> SetAsync<T>(string deviceId, string key, T value, TimeSpan? expiry = null, CancellationToken ct = default);

        /// <summary>
        /// Get or set a cached value with a factory function.
        /// </summary>
        Task<OperationResult<T>> GetOrSetAsync<T>(
            string deviceId,
            string key,
            Func<CancellationToken, Task<OperationResult<T>>> factory,
            TimeSpan? expiry = null,
            CancellationToken ct = default);

        /// <summary>
        /// Remove a cached value.
        /// </summary>
        Task<OperationResult> RemoveAsync(string deviceId, string key, CancellationToken ct = default);

        /// <summary>
        /// Clear all cached data for a device.
        /// </summary>
        Task<OperationResult> ClearDeviceAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Clear all cached data.
        /// </summary>
        Task<OperationResult> ClearAllAsync(CancellationToken ct = default);

        /// <summary>
        /// Check if a key exists in cache.
        /// </summary>
        Task<bool> ExistsAsync(string deviceId, string key, CancellationToken ct = default);

        /// <summary>
        /// Get cache entry metadata.
        /// </summary>
        Task<CacheEntry<T>> GetEntryAsync<T>(string deviceId, string key, CancellationToken ct = default);

        /// <summary>
        /// Get cache statistics.
        /// </summary>
        CacheStatistics GetStatistics();

        /// <summary>
        /// Set default expiry time for cache entries.
        /// </summary>
        void SetDefaultExpiry(TimeSpan expiry);

        /// <summary>
        /// Remove expired entries.
        /// </summary>
        Task<OperationResult<int>> CleanupExpiredAsync(CancellationToken ct = default);
    }
}
