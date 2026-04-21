using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Interfaces;
using HAL.Core.Models;
using HAL.Core.Results;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for performing batch operations across multiple devices.
    /// </summary>
    public class BatchOperationService : IBatchOperationService
    {
        private readonly ConnectionManager _connectionManager;
        private readonly ILogger _logger;

        public event EventHandler<BatchProgress> OnProgress;

        public BatchOperationService(ConnectionManager connectionManager, ILogger<BatchOperationService> logger = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _logger = logger;
        }

        public async Task<OperationResult<BatchOperationResult>> SyncUsersAsync(
            IEnumerable<Person> users,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            var userList = users.ToList();

            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not ITimeAttendanceDevice taDevice)
                {
                    return OperationResult.Fail("Device does not support user management");
                }

                foreach (var user in userList)
                {
                    token.ThrowIfCancellationRequested();

                    var existingResult = await taDevice.GetUserAsync(user.Id, token);
                    if (existingResult.Success)
                    {
                        await taDevice.UpdateUserAsync(user, token);
                    }
                    else
                    {
                        await taDevice.AddUserAsync(user, token);
                    }
                }

                return OperationResult.Ok();
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> SyncUserAsync(
            Person user,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            return await SyncUsersAsync(new[] { user }, deviceIds, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> DeleteUserAsync(
            string userId,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not ITimeAttendanceDevice taDevice)
                {
                    return OperationResult.Fail("Device does not support user management");
                }

                return await taDevice.DeleteUserAsync(userId, token);
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> SyncBiometricsAsync(
            string userId,
            IEnumerable<BiometricTemplate> templates,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            var templateList = templates.ToList();

            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not ITimeAttendanceDevice taDevice)
                {
                    return OperationResult.Fail("Device does not support biometrics");
                }

                foreach (var template in templateList)
                {
                    token.ThrowIfCancellationRequested();
                    await taDevice.SetBiometricAsync(userId, template, token);
                }

                return OperationResult.Ok();
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> SyncAccessRulesAsync(
            IEnumerable<AccessRule> rules,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            var ruleList = rules.ToList();

            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not IAccessControlDevice acDevice)
                {
                    return OperationResult.Fail("Device does not support access control");
                }

                foreach (var rule in ruleList)
                {
                    token.ThrowIfCancellationRequested();
                    await acDevice.SetAccessRuleAsync(rule, token);
                }

                return OperationResult.Ok();
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> SyncTimeZonesAsync(
            IEnumerable<AccessTimeZone> timeZones,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            var tzList = timeZones.ToList();

            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not IAccessControlDevice acDevice)
                {
                    return OperationResult.Fail("Device does not support access control");
                }

                foreach (var tz in tzList)
                {
                    token.ThrowIfCancellationRequested();
                    await acDevice.SetTimeZoneAsync(tz, token);
                }

                return OperationResult.Ok();
            }, options, ct);
        }

        public async Task<OperationResult<IEnumerable<AttendanceLog>>> CollectLogsAsync(
            IEnumerable<string> deviceIds,
            DateTime? from = null,
            DateTime? to = null,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            var allLogs = new List<AttendanceLog>();
            var lockObj = new object();

            var batchResult = await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not ITimeAttendanceDevice taDevice)
                {
                    return OperationResult.Fail("Device does not support attendance");
                }

                var logsResult = await taDevice.GetLogsAsync(from, to, token);
                if (logsResult.Success)
                {
                    lock (lockObj)
                    {
                        allLogs.AddRange(logsResult.Data);
                    }
                }

                return logsResult.Success ? OperationResult.Ok() : OperationResult.Fail(logsResult.ErrorMessage);
            }, options, ct);

            if (batchResult.Success)
            {
                return OperationResult<IEnumerable<AttendanceLog>>.Ok(
                    allLogs.OrderByDescending(l => l.Timestamp).ToList());
            }

            return OperationResult<IEnumerable<AttendanceLog>>.Fail(batchResult.ErrorMessage);
        }

        public async Task<OperationResult<BatchOperationResult>> ClearLogsAsync(
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter is not ITimeAttendanceDevice taDevice)
                {
                    return OperationResult.Fail("Device does not support attendance");
                }

                return await taDevice.ClearLogsAsync(token);
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> SyncTimeAsync(
            IEnumerable<string> deviceIds,
            DateTime? time = null,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter == null)
                {
                    return OperationResult.Fail("Device not found");
                }

                if (adapter is IDevice device)
                {
                    return await device.SyncTimeAsync(token);
                }

                return OperationResult.Fail("Device does not support SyncTime");
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> RebootDevicesAsync(
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            return await ExecuteAsync(deviceIds, async (deviceId, token) =>
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter == null)
                {
                    return OperationResult.Fail("Device not found");
                }

                if (adapter is IDevice device)
                {
                    return await device.RebootAsync(token);
                }

                return OperationResult.Fail("Device does not support Reboot");
            }, options, ct);
        }

        public async Task<OperationResult<BatchOperationResult>> ExecuteAsync(
            IEnumerable<string> deviceIds,
            Func<string, CancellationToken, Task<OperationResult>> operation,
            BatchOptions options = null,
            CancellationToken ct = default)
        {
            options = options ?? new BatchOptions();
            var deviceList = deviceIds.ToList();
            var result = new BatchOperationResult();
            var totalStopwatch = Stopwatch.StartNew();

            _logger?.LogInformation("Starting batch operation on {Count} devices", deviceList.Count);

            var progress = new BatchProgress
            {
                TotalDevices = deviceList.Count,
                CompletedDevices = 0
            };

            var semaphore = new SemaphoreSlim(options.MaxParallelism);
            var tasks = deviceList.Select(async deviceId =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    return await ExecuteOnDeviceAsync(deviceId, operation, options, ct);
                }
                finally
                {
                    semaphore.Release();

                    progress.CompletedDevices++;
                    progress.CurrentDeviceId = deviceId;
                    OnProgress?.Invoke(this, progress);
                }
            });

            var deviceResults = await Task.WhenAll(tasks);

            foreach (var deviceResult in deviceResults)
            {
                result.DeviceResults.Add(deviceResult);

                if (deviceResult.Success)
                {
                    result.SucceededCount++;
                    result.TotalItemsProcessed += deviceResult.ItemsProcessed;
                }
                else
                {
                    result.FailedCount++;
                }
            }

            totalStopwatch.Stop();
            result.TotalDuration = totalStopwatch.Elapsed;

            _logger?.LogInformation(
                "Batch operation completed: {Succeeded} succeeded, {Failed} failed in {Duration}ms",
                result.SucceededCount, result.FailedCount, result.TotalDuration.TotalMilliseconds);

            return OperationResult<BatchOperationResult>.Ok(result);
        }

        private async Task<DeviceOperationResult> ExecuteOnDeviceAsync(
            string deviceId,
            Func<string, CancellationToken, Task<OperationResult>> operation,
            BatchOptions options,
            CancellationToken ct)
        {
            var result = new DeviceOperationResult { DeviceId = deviceId };
            var stopwatch = Stopwatch.StartNew();

            using var timeoutCts = new CancellationTokenSource(options.DeviceTimeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

            for (int attempt = 0; attempt <= options.RetryCount; attempt++)
            {
                try
                {
                    var opResult = await operation(deviceId, linkedCts.Token);

                    if (opResult.Success)
                    {
                        result.Success = true;
                        result.ItemsProcessed = 1;
                        break;
                    }

                    result.ErrorMessage = opResult.ErrorMessage;
                    result.Errors.Add($"Attempt {attempt + 1}: {opResult.ErrorMessage}");

                    if (attempt < options.RetryCount)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), linkedCts.Token);
                    }
                }
                catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
                {
                    result.ErrorMessage = "Operation timed out";
                    result.Errors.Add($"Attempt {attempt + 1}: Timeout");
                    break;
                }
                catch (Exception ex)
                {
                    result.ErrorMessage = ex.Message;
                    result.Errors.Add($"Attempt {attempt + 1}: {ex.Message}");

                    if (attempt < options.RetryCount)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), linkedCts.Token);
                    }
                }
            }

            stopwatch.Stop();
            result.Duration = stopwatch.Elapsed;

            if (!result.Success)
            {
                result.ItemsFailed = 1;
                _logger?.LogWarning("Batch operation failed on device {DeviceId}: {Error}", deviceId, result.ErrorMessage);
            }

            return result;
        }
    }
}
