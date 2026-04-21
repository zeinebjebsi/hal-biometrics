using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Result of a batch operation on a single device.
    /// </summary>
    public class DeviceOperationResult
    {
        public string DeviceId { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public int ItemsProcessed { get; set; }
        public int ItemsFailed { get; set; }
        public TimeSpan Duration { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }

    /// <summary>
    /// Result of a batch operation across multiple devices.
    /// </summary>
    public class BatchOperationResult
    {
        public bool AllSucceeded => FailedCount == 0;
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public int TotalItemsProcessed { get; set; }
        public TimeSpan TotalDuration { get; set; }
        public List<DeviceOperationResult> DeviceResults { get; set; } = new List<DeviceOperationResult>();
    }

    /// <summary>
    /// Progress reporting for batch operations.
    /// </summary>
    public class BatchProgress
    {
        public int TotalDevices { get; set; }
        public int CompletedDevices { get; set; }
        public string CurrentDeviceId { get; set; }
        public int TotalItems { get; set; }
        public int ProcessedItems { get; set; }
        public double PercentComplete => TotalDevices > 0 ? (double)CompletedDevices / TotalDevices * 100 : 0;
    }

    /// <summary>
    /// Options for batch operations.
    /// </summary>
    public class BatchOptions
    {
        /// <summary>
        /// Maximum concurrent device operations.
        /// </summary>
        public int MaxParallelism { get; set; } = 5;

        /// <summary>
        /// Continue processing other devices if one fails.
        /// </summary>
        public bool ContinueOnError { get; set; } = true;

        /// <summary>
        /// Timeout per device operation.
        /// </summary>
        public TimeSpan DeviceTimeout { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Retry failed operations.
        /// </summary>
        public int RetryCount { get; set; } = 1;
    }

    /// <summary>
    /// Service for performing batch operations across multiple devices.
    /// </summary>
    public interface IBatchOperationService
    {
        /// <summary>
        /// Event raised to report progress.
        /// </summary>
        event EventHandler<BatchProgress> OnProgress;

        /// <summary>
        /// Sync users to multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> SyncUsersAsync(
            IEnumerable<Person> users,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Sync a single user to multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> SyncUserAsync(
            Person user,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Delete a user from multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> DeleteUserAsync(
            string userId,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Sync biometrics for a user to multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> SyncBiometricsAsync(
            string userId,
            IEnumerable<BiometricTemplate> templates,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Sync access rules to multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> SyncAccessRulesAsync(
            IEnumerable<AccessRule> rules,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Sync time zones to multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> SyncTimeZonesAsync(
            IEnumerable<AccessTimeZone> timeZones,
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Collect attendance logs from multiple devices.
        /// </summary>
        Task<OperationResult<IEnumerable<AttendanceLog>>> CollectLogsAsync(
            IEnumerable<string> deviceIds,
            DateTime? from = null,
            DateTime? to = null,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Clear attendance logs on multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> ClearLogsAsync(
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Sync device time on multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> SyncTimeAsync(
            IEnumerable<string> deviceIds,
            DateTime? time = null,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Reboot multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> RebootDevicesAsync(
            IEnumerable<string> deviceIds,
            BatchOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Execute a custom operation on multiple devices.
        /// </summary>
        Task<OperationResult<BatchOperationResult>> ExecuteAsync(
            IEnumerable<string> deviceIds,
            Func<string, CancellationToken, Task<OperationResult>> operation,
            BatchOptions options = null,
            CancellationToken ct = default);
    }
}
