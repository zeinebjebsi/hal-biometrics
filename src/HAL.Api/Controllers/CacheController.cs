using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Device cache management operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/cache")]
    public class CacheController : ApiController
    {
        private readonly IDeviceCache _deviceCache;

        public CacheController(IDeviceCache deviceCache)
        {
            _deviceCache = deviceCache;
        }

        /// <summary>
        /// Get cache statistics
        /// </summary>
        [HttpGet]
        [Route("statistics")]
        public IHttpActionResult GetStatistics()
        {
            var stats = _deviceCache.GetStatistics();
            var response = new CacheStatisticsResponse
            {
                Hits = stats.Hits,
                Misses = stats.Misses,
                TotalEntries = stats.TotalEntries,
                TotalSize = stats.TotalSize,
                HitRate = stats.HitRate
            };
            return Ok(ApiResponse<CacheStatisticsResponse>.Ok(response));
        }

        /// <summary>
        /// Check if a key exists in cache
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/exists")]
        public async Task<IHttpActionResult> Exists(string deviceId, [FromUri] string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return BadRequest("Key is required");
            }

            var exists = await _deviceCache.ExistsAsync(deviceId, key);
            return Ok(ApiResponse<object>.Ok(new { Exists = exists }));
        }

        /// <summary>
        /// Clear cache for a specific device
        /// </summary>
        [HttpDelete]
        [Route("{deviceId}")]
        public async Task<IHttpActionResult> ClearDevice(string deviceId)
        {
            var result = await _deviceCache.ClearDeviceAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Cache cleared for device {deviceId}"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Clear all cache
        /// </summary>
        [HttpDelete]
        [Route("")]
        public async Task<IHttpActionResult> ClearAll()
        {
            var result = await _deviceCache.ClearAllAsync();

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("All cache cleared"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Remove a specific cached item
        /// </summary>
        [HttpDelete]
        [Route("{deviceId}/item")]
        public async Task<IHttpActionResult> Remove(string deviceId, [FromUri] string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return BadRequest("Key is required");
            }

            var result = await _deviceCache.RemoveAsync(deviceId, key);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Cache item removed"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Set default cache expiry
        /// </summary>
        [HttpPost]
        [Route("expiry/{minutes}")]
        public IHttpActionResult SetDefaultExpiry(int minutes)
        {
            if (minutes < 1)
            {
                return BadRequest("Expiry must be at least 1 minute");
            }

            _deviceCache.SetDefaultExpiry(TimeSpan.FromMinutes(minutes));
            return Ok(ApiResponse.Ok($"Default cache expiry set to {minutes} minutes"));
        }

        /// <summary>
        /// Cleanup expired cache entries
        /// </summary>
        [HttpPost]
        [Route("cleanup")]
        public async Task<IHttpActionResult> CleanupExpired()
        {
            var result = await _deviceCache.CleanupExpiredAsync();

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { RemovedEntries = result.Data }, $"Removed {result.Data} expired entries"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get cached users for a device
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/users")]
        public async Task<IHttpActionResult> GetCachedUsers(string deviceId)
        {
            var result = await _deviceCache.GetUsersAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    DeviceId = deviceId,
                    Users = result.Data,
                    FromCache = true
                }));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get cached attendance logs for a device
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/logs")]
        public async Task<IHttpActionResult> GetCachedLogs(
            string deviceId,
            [FromUri] DateTime? from = null,
            [FromUri] DateTime? to = null)
        {
            var result = await _deviceCache.GetLogsAsync(deviceId, from, to);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    DeviceId = deviceId,
                    Logs = result.Data,
                    FromCache = true
                }));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }
    }
}
