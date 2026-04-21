using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Firmware update status.
    /// </summary>
    public enum FirmwareUpdateStatus
    {
        Pending,
        Downloading,
        Validating,
        Installing,
        Rebooting,
        Completed,
        Failed,
        Cancelled
    }

    /// <summary>
    /// Firmware information.
    /// </summary>
    public class FirmwareInfo
    {
        public string Version { get; set; }
        public string BuildNumber { get; set; }
        public DateTime? BuildDate { get; set; }
        public string VendorName { get; set; }
        public string ModelName { get; set; }
        public long? Size { get; set; }
        public string Checksum { get; set; }
        public string ReleaseNotes { get; set; }
        public bool IsCritical { get; set; }
        public List<string> SupportedModels { get; set; } = new List<string>();
    }

    /// <summary>
    /// Firmware update progress.
    /// </summary>
    public class FirmwareUpdateProgress
    {
        public string DeviceId { get; set; }
        public FirmwareUpdateStatus Status { get; set; }
        public double PercentComplete { get; set; }
        public string CurrentStep { get; set; }
        public string ErrorMessage { get; set; }
        public TimeSpan? EstimatedTimeRemaining { get; set; }
    }

    /// <summary>
    /// Firmware update options.
    /// </summary>
    public class FirmwareUpdateOptions
    {
        /// <summary>
        /// Force update even if same version.
        /// </summary>
        public bool Force { get; set; } = false;

        /// <summary>
        /// Create a backup before updating.
        /// </summary>
        public bool BackupBeforeUpdate { get; set; } = true;

        /// <summary>
        /// Verify firmware integrity before installing.
        /// </summary>
        public bool VerifyIntegrity { get; set; } = true;

        /// <summary>
        /// Automatically reboot after update.
        /// </summary>
        public bool AutoReboot { get; set; } = true;

        /// <summary>
        /// Timeout for the update operation.
        /// </summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(30);
    }

    /// <summary>
    /// Service for managing device firmware.
    /// </summary>
    public interface IFirmwareService
    {
        /// <summary>
        /// Event raised on update progress.
        /// </summary>
        event EventHandler<FirmwareUpdateProgress> OnProgress;

        /// <summary>
        /// Get current firmware information from a device.
        /// </summary>
        Task<OperationResult<FirmwareInfo>> GetCurrentFirmwareAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Check if a firmware update is available.
        /// </summary>
        Task<OperationResult<FirmwareInfo>> CheckForUpdateAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Update firmware from a file.
        /// </summary>
        Task<OperationResult> UpdateFromFileAsync(
            string deviceId,
            string firmwarePath,
            FirmwareUpdateOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Update firmware from a stream.
        /// </summary>
        Task<OperationResult> UpdateFromStreamAsync(
            string deviceId,
            Stream firmwareStream,
            FirmwareUpdateOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Update firmware from a URL.
        /// </summary>
        Task<OperationResult> UpdateFromUrlAsync(
            string deviceId,
            string firmwareUrl,
            FirmwareUpdateOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Get firmware update status.
        /// </summary>
        Task<OperationResult<FirmwareUpdateProgress>> GetUpdateStatusAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Cancel an ongoing firmware update.
        /// </summary>
        Task<OperationResult> CancelUpdateAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Validate a firmware file.
        /// </summary>
        Task<OperationResult<FirmwareInfo>> ValidateFirmwareAsync(
            string firmwarePath,
            CancellationToken ct = default);

        /// <summary>
        /// Get firmware history for a device.
        /// </summary>
        Task<OperationResult<IEnumerable<FirmwareInfo>>> GetFirmwareHistoryAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Rollback to previous firmware (if supported).
        /// </summary>
        Task<OperationResult> RollbackAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Batch update firmware on multiple devices.
        /// </summary>
        Task<OperationResult<Dictionary<string, FirmwareUpdateProgress>>> BatchUpdateAsync(
            IEnumerable<string> deviceIds,
            string firmwarePath,
            FirmwareUpdateOptions options = null,
            int maxParallel = 3,
            CancellationToken ct = default);
    }
}
