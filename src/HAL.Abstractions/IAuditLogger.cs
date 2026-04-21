using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Type of audit operation.
    /// </summary>
    public enum AuditOperationType
    {
        Connect,
        Disconnect,
        UserAdd,
        UserUpdate,
        UserDelete,
        BiometricEnroll,
        BiometricDelete,
        DoorOpen,
        DoorLock,
        DoorUnlock,
        AccessGranted,
        AccessDenied,
        AlarmTriggered,
        AlarmAcknowledged,
        ConfigurationChange,
        FirmwareUpdate,
        BackupCreated,
        BackupRestored,
        DeviceReboot,
        DataCleared,
        Custom
    }

    /// <summary>
    /// Severity level of audit entry.
    /// </summary>
    public enum AuditSeverity
    {
        Debug,
        Info,
        Warning,
        Error,
        Critical
    }

    /// <summary>
    /// Represents an audit log entry.
    /// </summary>
    public class AuditEntry
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public string DeviceId { get; set; }
        public AuditOperationType OperationType { get; set; }
        public string CustomOperationType { get; set; }
        public AuditSeverity Severity { get; set; } = AuditSeverity.Info;
        public string UserId { get; set; }
        public string OperatorId { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string Description { get; set; }
        public Dictionary<string, object> Details { get; set; } = new Dictionary<string, object>();
        public TimeSpan? Duration { get; set; }
    }

    /// <summary>
    /// Query filter for audit entries.
    /// </summary>
    public class AuditQuery
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string DeviceId { get; set; }
        public AuditOperationType? OperationType { get; set; }
        public AuditSeverity? MinSeverity { get; set; }
        public string UserId { get; set; }
        public string OperatorId { get; set; }
        public bool? SuccessOnly { get; set; }
        public int Skip { get; set; } = 0;
        public int Take { get; set; } = 100;
    }

    /// <summary>
    /// Service for audit logging of device operations.
    /// </summary>
    public interface IAuditLogger
    {
        /// <summary>
        /// Log an audit entry.
        /// </summary>
        Task LogAsync(AuditEntry entry, CancellationToken ct = default);

        /// <summary>
        /// Log an operation with automatic timing.
        /// </summary>
        Task<OperationResult<T>> LogOperationAsync<T>(
            string deviceId,
            AuditOperationType operationType,
            Func<Task<OperationResult<T>>> operation,
            string description = null,
            string operatorId = null,
            CancellationToken ct = default);

        /// <summary>
        /// Log an operation with automatic timing.
        /// </summary>
        Task<OperationResult> LogOperationAsync(
            string deviceId,
            AuditOperationType operationType,
            Func<Task<OperationResult>> operation,
            string description = null,
            string operatorId = null,
            CancellationToken ct = default);

        /// <summary>
        /// Query audit entries.
        /// </summary>
        Task<OperationResult<IEnumerable<AuditEntry>>> QueryAsync(AuditQuery query, CancellationToken ct = default);

        /// <summary>
        /// Get audit entries for a specific device.
        /// </summary>
        Task<OperationResult<IEnumerable<AuditEntry>>> GetByDeviceAsync(
            string deviceId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);

        /// <summary>
        /// Get audit entry count matching query.
        /// </summary>
        Task<OperationResult<int>> CountAsync(AuditQuery query, CancellationToken ct = default);

        /// <summary>
        /// Export audit entries to a file.
        /// </summary>
        Task<OperationResult<string>> ExportAsync(
            AuditQuery query,
            string format = "json",
            CancellationToken ct = default);

        /// <summary>
        /// Clear old audit entries.
        /// </summary>
        Task<OperationResult<int>> PurgeAsync(DateTime olderThan, CancellationToken ct = default);
    }
}
