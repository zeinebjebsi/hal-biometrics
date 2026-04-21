using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Core.Interfaces;
using HAL.Core.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Attendance log operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}/attendance")]
    public class AttendanceController : ApiController
    {
        private readonly IDeviceManager _deviceManager;
        private readonly IDeviceCache _deviceCache;
        private readonly IAuditLogger _auditLogger;
        private static readonly TimeSpan DeviceReadTimeout = TimeSpan.FromSeconds(300);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(800);
        private static readonly TimeSpan DeviceLockWaitTimeout = TimeSpan.FromSeconds(180);

        public AttendanceController(IDeviceManager deviceManager, IDeviceCache deviceCache, IAuditLogger auditLogger)
        {
            _deviceManager = deviceManager;
            _deviceCache = deviceCache;
            _auditLogger = auditLogger;
        }

        /// <summary>
        /// Get attendance logs from a device
        /// </summary>
        /// <param name="deviceId">Device ID</param>
        /// <param name="from">Start date filter (optional)</param>
        /// <param name="to">End date filter (optional)</param>
        /// <param name="userId">User ID filter (optional)</param>
        [HttpGet]
        [Route("")]
        public async Task<IHttpActionResult> GetLogs(
            string deviceId,
            [FromUri] DateTime? from = null,
            [FromUri] DateTime? to = null,
            [FromUri] string userId = null)
        {
            try
            {
                var logsResult = await ExecuteWithResilienceAsync(
                    deviceId,
                    (device, ct) => string.IsNullOrEmpty(userId)
                        ? device.GetLogsAsync(from, to, ct)
                        : device.GetLogsByUserAsync(userId, from, to, ct));

                if (logsResult.Success)
                {
                    var logsData = logsResult.Data?.ToList() ?? new List<AttendanceLog>();
                    // Populate backend cache for fast UI fallback
                    await _deviceCache.SetLogsAsync(deviceId, logsData, TimeSpan.FromMinutes(30));

                    // Emit at least one audit attendance marker from latest record so Audit page is populated
                    // even when device realtime push events are unavailable.
                    if (logsData.Count > 0)
                    {
                        var latest = logsData.OrderByDescending(l => l.Timestamp).First();
                        await _auditLogger.LogAsync(new AuditEntry
                        {
                            Timestamp = DateTime.UtcNow,
                            DeviceId = deviceId,
                            UserId = latest.UserId,
                            OperationType = latest.State == HAL.Core.Enums.AttendanceState.CheckIn
                                ? AuditOperationType.AccessGranted
                                : AuditOperationType.Custom,
                            CustomOperationType = latest.State == HAL.Core.Enums.AttendanceState.CheckIn ? "CheckIn" : "CheckOut",
                            Description = $"User {latest.UserId} - {latest.VerifyMode}",
                            Success = true
                        });
                    }

                    var logs = logsData.Select(MapToResponse).ToList();
                    return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Ok(logs));
                }

                if (string.Equals(logsResult.ErrorCode, "CONNECT_TIMEOUT", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(logsResult.ErrorCode, "DEVICE_BUSY", StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(logsResult.ErrorMessage) &&
                     logsResult.ErrorMessage.IndexOf("annul", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    var cached = await _deviceCache.GetLogsAsync(deviceId, from, to);
                    if (cached.Success && cached.Data != null)
                    {
                        var cachedLogs = cached.Data.Select(MapToResponse).ToList();
                        return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Ok(cachedLogs));
                    }
                }

                // Final fallback: if any device read error happens and cache exists, prefer cached data
                var anyCached = await _deviceCache.GetLogsAsync(deviceId, from, to);
                if (anyCached.Success && anyCached.Data != null)
                {
                    var fallbackLogs = anyCached.Data.Select(MapToResponse).ToList();
                    return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Ok(fallbackLogs));
                }

                return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Error(logsResult.ErrorMessage, logsResult.ErrorCode));
            }
            catch (OperationCanceledException)
            {
                var cached = await _deviceCache.GetLogsAsync(deviceId, from, to);
                if (cached.Success && cached.Data != null)
                {
                    var cachedLogs = cached.Data.Select(MapToResponse).ToList();
                    return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Ok(cachedLogs));
                }

                return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Error(
                    $"Attendance request timed out after {DeviceReadTimeout.TotalSeconds:0}s",
                    "CONNECT_TIMEOUT"));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AttendanceController.GetLogs] Error: {ex.Message}");
                return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Error($"Failed to get logs: {ex.Message}"));
            }
        }

        private static bool IsTransientTransportFailure(string errorMessage, string errorCode)
        {
            var msg = (errorMessage ?? string.Empty).ToLowerInvariant();
            var code = (errorCode ?? string.Empty).ToLowerInvariant();
            return
                code == "connect_timeout" ||
                msg.Contains("timeout") ||
                msg.Contains("annul") ||
                msg.Contains("envoi de la demande") ||
                msg.Contains("sending the request");
        }

        /// <summary>
        /// Get today's attendance logs
        /// </summary>
        [HttpGet]
        [Route("today")]
        public async Task<IHttpActionResult> GetTodayLogs(string deviceId)
        {
            var result = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
            
            if (!result.Success || result.Data == null)
            {
                return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Error(result.ErrorMessage ?? "Device not found"));
            }

            var device = result.Data;
            var logsResult = await device.GetLogsAsync(DateTime.Today, DateTime.Today.AddDays(1));

            if (logsResult.Success)
            {
                var logs = logsResult.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Ok(logs));
            }

            return Ok(ApiResponse<IEnumerable<AttendanceLogResponse>>.Error(logsResult.ErrorMessage, logsResult.ErrorCode));
        }

        /// <summary>
        /// Get log count on a device
        /// </summary>
        [HttpGet]
        [Route("count")]
        public async Task<IHttpActionResult> GetCount(string deviceId)
        {
            try
            {
                var countResult = await ExecuteWithResilienceAsync(
                    deviceId,
                    (device, ct) => device.GetLogCountAsync(ct));

                if (countResult.Success)
                {
                    return Ok(ApiResponse<int>.Ok(countResult.Data));
                }

                var cachedLogs = await _deviceCache.GetLogsAsync(deviceId);
                if (cachedLogs.Success && cachedLogs.Data != null)
                {
                    return Ok(ApiResponse<int>.Ok(cachedLogs.Data.Count()));
                }

                return Ok(ApiResponse<int>.Error(countResult.ErrorMessage, countResult.ErrorCode));
            }
            catch (Exception ex)
            {
                var cachedLogs = await _deviceCache.GetLogsAsync(deviceId);
                if (cachedLogs.Success && cachedLogs.Data != null)
                {
                    return Ok(ApiResponse<int>.Ok(cachedLogs.Data.Count()));
                }
                return Ok(ApiResponse<int>.Error($"Failed to get log count: {ex.Message}", "COUNT_ERROR"));
            }
        }

        private async Task<Core.Results.OperationResult<T>> ExecuteWithResilienceAsync<T>(
            string deviceId,
            Func<ITimeAttendanceDevice, CancellationToken, Task<Core.Results.OperationResult<T>>> action)
        {
            var deviceLock = DeviceRequestLockProvider.ForDevice(deviceId);
            var entered = await deviceLock.WaitAsync(DeviceLockWaitTimeout);
            if (!entered)
            {
                return Core.Results.OperationResult<T>.Fail(
                    $"Device {deviceId} is busy with another request. Retry shortly.",
                    "DEVICE_BUSY");
            }
            try
            {
                Core.Results.OperationResult<T> lastFailure = null;
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var deviceResult = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
                    if (!deviceResult.Success || deviceResult.Data == null)
                    {
                        lastFailure = Core.Results.OperationResult<T>.Fail(deviceResult.ErrorMessage ?? "Device not found", deviceResult.ErrorCode);
                        if (attempt == 0)
                        {
                            await Task.Delay(RetryDelay);
                            continue;
                        }
                        return lastFailure;
                    }

                    using (var cts = new CancellationTokenSource(DeviceReadTimeout))
                    {
                        var result = await action(deviceResult.Data, cts.Token);
                        if (result.Success) return result;

                        lastFailure = result;
                        if (attempt == 0 && IsTransientTransportFailure(result.ErrorMessage, result.ErrorCode))
                        {
                            await Task.Delay(RetryDelay);
                            continue;
                        }
                        return result;
                    }
                }

                return lastFailure ?? Core.Results.OperationResult<T>.Fail("Operation failed");
            }
            finally
            {
                if (entered) deviceLock.Release();
            }
        }

        /// <summary>
        /// Clear all logs from a device
        /// </summary>
        [HttpDelete]
        [Route("")]
        public async Task<IHttpActionResult> ClearLogs(string deviceId)
        {
            var result = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
            
            if (!result.Success || result.Data == null)
            {
                return Ok(ApiResponse.Error(result.ErrorMessage ?? "Device not found"));
            }

            var device = result.Data;
            var clearResult = await device.ClearLogsAsync();

            if (clearResult.Success)
            {
                // Clear the backend cache so refreshes don't serve stale logs.
                await _deviceCache.SetLogsAsync(deviceId, new List<AttendanceLog>(), TimeSpan.FromHours(2));
                return Ok(ApiResponse.Ok("Logs cleared successfully"));
            }

            return Ok(ApiResponse.Error(clearResult.ErrorMessage, clearResult.ErrorCode));
        }

        private AttendanceLogResponse MapToResponse(AttendanceLog log)
        {
            return new AttendanceLogResponse
            {
                UserId = log.UserId,
                Timestamp = log.Timestamp,
                VerifyMode = log.VerifyMode.ToString(),
                State = log.State.ToString(),
                DeviceId = log.DeviceId,
                DoorId = log.DoorId
            };
        }
    }
}
