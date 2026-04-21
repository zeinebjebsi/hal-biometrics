using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Type of backup.
    /// </summary>
    [Flags]
    public enum BackupType
    {
        None = 0,
        Users = 1,
        Biometrics = 2,
        AttendanceLogs = 4,
        AccessRules = 8,
        TimeZones = 16,
        DoorConfiguration = 32,
        DeviceSettings = 64,
        All = Users | Biometrics | AttendanceLogs | AccessRules | TimeZones | DoorConfiguration | DeviceSettings
    }

    /// <summary>
    /// Backup metadata.
    /// </summary>
    public class BackupInfo
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string DeviceId { get; set; }
        public string DeviceName { get; set; }
        public string VendorName { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public BackupType IncludedData { get; set; }
        public long SizeBytes { get; set; }
        public string FilePath { get; set; }
        public string Checksum { get; set; }
        public string Description { get; set; }
        public Dictionary<string, int> ItemCounts { get; set; } = new Dictionary<string, int>();
    }

    /// <summary>
    /// Restore options.
    /// </summary>
    public class RestoreOptions
    {
        /// <summary>
        /// What data types to restore.
        /// </summary>
        public BackupType DataToRestore { get; set; } = BackupType.All;

        /// <summary>
        /// Clear existing data before restore.
        /// </summary>
        public bool ClearBeforeRestore { get; set; } = false;

        /// <summary>
        /// Skip users that already exist.
        /// </summary>
        public bool SkipExistingUsers { get; set; } = true;

        /// <summary>
        /// Merge access rules instead of replacing.
        /// </summary>
        public bool MergeAccessRules { get; set; } = true;
    }

    /// <summary>
    /// Restore result with details.
    /// </summary>
    public class RestoreResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public Dictionary<string, int> RestoredCounts { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> SkippedCounts { get; set; } = new Dictionary<string, int>();
        public List<string> Warnings { get; set; } = new List<string>();
        public TimeSpan Duration { get; set; }
    }

    /// <summary>
    /// Service for backing up and restoring device data.
    /// </summary>
    public interface IBackupService
    {
        /// <summary>
        /// Create a backup of device data.
        /// </summary>
        Task<OperationResult<BackupInfo>> CreateBackupAsync(
            string deviceId,
            BackupType dataTypes = BackupType.All,
            string description = null,
            CancellationToken ct = default);

        /// <summary>
        /// Create a backup and save to a specific path.
        /// </summary>
        Task<OperationResult<BackupInfo>> CreateBackupAsync(
            string deviceId,
            string outputPath,
            BackupType dataTypes = BackupType.All,
            string description = null,
            CancellationToken ct = default);

        /// <summary>
        /// Restore device data from a backup.
        /// </summary>
        Task<OperationResult<RestoreResult>> RestoreBackupAsync(
            string deviceId,
            string backupId,
            RestoreOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Restore device data from a backup file.
        /// </summary>
        Task<OperationResult<RestoreResult>> RestoreFromFileAsync(
            string deviceId,
            string filePath,
            RestoreOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Restore device data from a stream.
        /// </summary>
        Task<OperationResult<RestoreResult>> RestoreFromStreamAsync(
            string deviceId,
            Stream stream,
            RestoreOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// List available backups.
        /// </summary>
        Task<OperationResult<IEnumerable<BackupInfo>>> ListBackupsAsync(
            string deviceId = null,
            CancellationToken ct = default);

        /// <summary>
        /// Get backup metadata.
        /// </summary>
        Task<OperationResult<BackupInfo>> GetBackupInfoAsync(string backupId, CancellationToken ct = default);

        /// <summary>
        /// Delete a backup.
        /// </summary>
        Task<OperationResult> DeleteBackupAsync(string backupId, CancellationToken ct = default);

        /// <summary>
        /// Verify backup integrity.
        /// </summary>
        Task<OperationResult<bool>> VerifyBackupAsync(string backupId, CancellationToken ct = default);

        /// <summary>
        /// Export backup to stream.
        /// </summary>
        Task<OperationResult<Stream>> ExportBackupAsync(string backupId, CancellationToken ct = default);

        /// <summary>
        /// Clone data from one device to another.
        /// </summary>
        Task<OperationResult<RestoreResult>> CloneDeviceAsync(
            string sourceDeviceId,
            string targetDeviceId,
            BackupType dataTypes = BackupType.All,
            RestoreOptions options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Set the backup storage directory.
        /// </summary>
        void SetBackupDirectory(string path);

        /// <summary>
        /// Configure automatic backup retention.
        /// </summary>
        void ConfigureRetention(int maxBackupsPerDevice, TimeSpan maxAge);
    }
}
