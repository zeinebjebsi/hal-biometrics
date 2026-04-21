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
    /// User management operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}/users")]
    public class UsersController : ApiController
    {
        private readonly IDeviceManager _deviceManager;
        private readonly IDeviceCache _deviceCache;
        private readonly IAuditLogger _auditLogger;
        private static readonly TimeSpan DeviceReadTimeout = TimeSpan.FromSeconds(90);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(800);
        private static readonly TimeSpan DeviceLockWaitTimeout = TimeSpan.FromSeconds(180);

        public UsersController(IDeviceManager deviceManager, IDeviceCache deviceCache, IAuditLogger auditLogger)
        {
            _deviceManager = deviceManager;
            _deviceCache = deviceCache;
            _auditLogger = auditLogger;
        }

        /// <summary>
        /// Get all users from a device
        /// </summary>
        [HttpGet]
        [Route("")]
        public async Task<IHttpActionResult> GetAll(string deviceId)
        {
            try
            {
                var usersResult = await ExecuteWithResilienceAsync(
                    deviceId,
                    (device, ct) => device.GetUsersAsync(ct));

                if (usersResult.Success)
                {
                    var usersData = usersResult.Data?.ToList() ?? new List<Person>();
                    // Populate backend cache for fast UI fallback
                    await _deviceCache.SetUsersAsync(deviceId, usersData, TimeSpan.FromHours(2));

                    var users = usersData.Select(MapToResponse).ToList();
                    return Ok(ApiResponse<IEnumerable<PersonResponse>>.Ok(users));
                }

                if (string.Equals(usersResult.ErrorCode, "CONNECT_TIMEOUT", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(usersResult.ErrorCode, "DEVICE_BUSY", StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(usersResult.ErrorMessage) &&
                     usersResult.ErrorMessage.IndexOf("annul", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    var cached = await _deviceCache.GetUsersAsync(deviceId);
                    if (cached.Success && cached.Data != null)
                    {
                        var cachedUsers = cached.Data.Select(MapToResponse).ToList();
                        return Ok(ApiResponse<IEnumerable<PersonResponse>>.Ok(cachedUsers));
                    }
                }

                // Final fallback: if any device read error happens and cache exists, prefer cached data
                var anyCached = await _deviceCache.GetUsersAsync(deviceId);
                if (anyCached.Success && anyCached.Data != null)
                {
                    var fallbackUsers = anyCached.Data.Select(MapToResponse).ToList();
                    return Ok(ApiResponse<IEnumerable<PersonResponse>>.Ok(fallbackUsers));
                }

                return Ok(ApiResponse<IEnumerable<PersonResponse>>.Error(usersResult.ErrorMessage, usersResult.ErrorCode));
            }
            catch (OperationCanceledException)
            {
                var cached = await _deviceCache.GetUsersAsync(deviceId);
                if (cached.Success && cached.Data != null)
                {
                    var cachedUsers = cached.Data.Select(MapToResponse).ToList();
                    return Ok(ApiResponse<IEnumerable<PersonResponse>>.Ok(cachedUsers));
                }

                return Ok(ApiResponse<IEnumerable<PersonResponse>>.Error(
                    $"Users request timed out after {DeviceReadTimeout.TotalSeconds:0}s",
                    "CONNECT_TIMEOUT"));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UsersController.GetAll] Error: {ex.Message}");
                return Ok(ApiResponse<IEnumerable<PersonResponse>>.Error($"Failed to get users: {ex.Message}"));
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
        /// Get a specific user from a device
        /// </summary>
        [HttpGet]
        [Route("{userId}")]
        public async Task<IHttpActionResult> Get(string deviceId, string userId)
        {
            var result = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
            
            if (!result.Success || result.Data == null)
            {
                return Ok(ApiResponse<PersonResponse>.Error(result.ErrorMessage ?? "Device not found"));
            }

            var device = result.Data;
            var userResult = await device.GetUserAsync(userId);

            if (userResult.Success)
            {
                return Ok(ApiResponse<PersonResponse>.Ok(MapToResponse(userResult.Data)));
            }

            return Ok(ApiResponse<PersonResponse>.Error(userResult.ErrorMessage, userResult.ErrorCode));
        }

        /// <summary>
        /// Add a user to a device
        /// </summary>
        [HttpPost]
        [Route("")]
        public async Task<IHttpActionResult> Add(string deviceId, [FromBody] PersonRequest request)
        {
            var result = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
            
            if (!result.Success || result.Data == null)
            {
                return Ok(ApiResponse.Error(result.ErrorMessage ?? "Device not found"));
            }

            if (request == null || string.IsNullOrEmpty(request.Id))
            {
                return BadRequest("User Id is required");
            }

            var device = result.Data;
            var person = MapFromRequest(request);
            var addResult = await device.AddUserAsync(person);

            if (addResult.Success)
            {
                // Update backend cache so an immediate GetAll doesn't serve stale data.
                var cached = await _deviceCache.GetUsersAsync(deviceId);
                if (cached.Success && cached.Data != null)
                {
                    var updated = cached.Data.ToList();
                    // Replace existing entry if same Id, otherwise append.
                    updated.RemoveAll(u => string.Equals(u.Id, person.Id, StringComparison.OrdinalIgnoreCase));
                    updated.Add(person);
                    await _deviceCache.SetUsersAsync(deviceId, updated, TimeSpan.FromHours(2));
                }

                await _auditLogger.LogAsync(new AuditEntry
                {
                    Timestamp = DateTime.UtcNow,
                    DeviceId = deviceId,
                    UserId = person?.Id,
                    OperationType = AuditOperationType.UserAdd,
                    Description = $"User {person?.Name ?? person?.Id} added to {deviceId}",
                    Success = true
                });
                return Ok(ApiResponse.Ok("User added successfully"));
            }

            return Ok(ApiResponse.Error(addResult.ErrorMessage, addResult.ErrorCode));
        }

        /// <summary>
        /// Update a user on a device
        /// </summary>
        [HttpPut]
        [Route("{userId}")]
        public async Task<IHttpActionResult> Update(string deviceId, string userId, [FromBody] PersonRequest request)
        {
            var result = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
            
            if (!result.Success || result.Data == null)
            {
                return Ok(ApiResponse.Error(result.ErrorMessage ?? "Device not found"));
            }

            var device = result.Data;
            request.Id = userId;
            var person = MapFromRequest(request);
            var updateResult = await device.UpdateUserAsync(person);

            if (updateResult.Success)
            {
                return Ok(ApiResponse.Ok("User updated successfully"));
            }

            return Ok(ApiResponse.Error(updateResult.ErrorMessage, updateResult.ErrorCode));
        }

        /// <summary>
        /// Delete a user from a device
        /// </summary>
        [HttpDelete]
        [Route("{userId}")]
        public async Task<IHttpActionResult> Delete(string deviceId, string userId)
        {
            var deleteResult = await ExecuteWithResilienceAsync(
                deviceId,
                async (device, ct) =>
                {
                    var result = await device.DeleteUserAsync(userId, ct);
                    return result.Success
                        ? Core.Results.OperationResult<bool>.Ok(true)
                        : Core.Results.OperationResult<bool>.Fail(result.ErrorMessage, result.ErrorCode);
                });

            if (deleteResult.Success)
            {
                // Remove the deleted user from the backend cache so refreshes don't serve stale data.
                var cached = await _deviceCache.GetUsersAsync(deviceId);
                if (cached.Success && cached.Data != null)
                {
                    var updated = cached.Data.Where(u => !string.Equals(u.Id, userId, StringComparison.OrdinalIgnoreCase)).ToList();
                    await _deviceCache.SetUsersAsync(deviceId, updated, TimeSpan.FromHours(2));
                }

                await _auditLogger.LogAsync(new AuditEntry
                {
                    Timestamp = DateTime.UtcNow,
                    DeviceId = deviceId,
                    UserId = userId,
                    OperationType = AuditOperationType.UserDelete,
                    Description = $"User {userId} removed from {deviceId}",
                    Success = true
                });
                return Ok(ApiResponse.Ok("User deleted successfully"));
            }

            return Ok(ApiResponse.Error(deleteResult.ErrorMessage, deleteResult.ErrorCode));
        }

        /// <summary>
        /// Delete all users from a device
        /// </summary>
        [HttpDelete]
        [Route("")]
        public async Task<IHttpActionResult> DeleteAll(string deviceId)
        {
            var result = await _deviceManager.GetDeviceWithReconnectAsync<ITimeAttendanceDevice>(deviceId);
            
            if (!result.Success || result.Data == null)
            {
                return Ok(ApiResponse.Error(result.ErrorMessage ?? "Device not found"));
            }

            var device = result.Data;
            var deleteResult = await device.DeleteAllUsersAsync();

            if (deleteResult.Success)
            {
                return Ok(ApiResponse.Ok("All users deleted"));
            }

            return Ok(ApiResponse.Error(deleteResult.ErrorMessage, deleteResult.ErrorCode));
        }

        /// <summary>
        /// Get user count on a device
        /// </summary>
        [HttpGet]
        [Route("count")]
        public async Task<IHttpActionResult> GetCount(string deviceId)
        {
            try
            {
                var countResult = await ExecuteWithResilienceAsync(
                    deviceId,
                    (device, ct) => device.GetUserCountAsync(ct));

                if (countResult.Success)
                {
                    return Ok(ApiResponse<int>.Ok(countResult.Data));
                }

                var cachedUsers = await _deviceCache.GetUsersAsync(deviceId);
                if (cachedUsers.Success && cachedUsers.Data != null)
                {
                    return Ok(ApiResponse<int>.Ok(cachedUsers.Data.Count()));
                }

                return Ok(ApiResponse<int>.Error(countResult.ErrorMessage, countResult.ErrorCode));
            }
            catch (Exception ex)
            {
                var cachedUsers = await _deviceCache.GetUsersAsync(deviceId);
                if (cachedUsers.Success && cachedUsers.Data != null)
                {
                    return Ok(ApiResponse<int>.Ok(cachedUsers.Data.Count()));
                }
                return Ok(ApiResponse<int>.Error($"Failed to get user count: {ex.Message}", "COUNT_ERROR"));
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

        private PersonResponse MapToResponse(Person person)
        {
            return new PersonResponse
            {
                Id = person.Id,
                Name = person.Name,
                CardNumber = person.CardNumber,
                Privilege = person.Privilege.ToString(),
                Enabled = person.Enabled
            };
        }

        private Person MapFromRequest(PersonRequest request)
        {
            return new Person
            {
                Id = request.Id,
                Name = request.Name,
                CardNumber = request.CardNumber,
                Pin = request.Pin,
                Privilege = (Core.Enums.UserPrivilege)request.Privilege,
                Enabled = request.Enabled,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                AccessGroups = request.AccessGroups ?? new List<int>()
            };
        }
    }
}
