using System;
using System.Collections.Generic;
using HAL.Core.Enums;

namespace HAL.Api.Models
{
    public class ConnectRequest
    {
        public string IpAddress { get; set; }
        public int Port { get; set; } = 4370;
        public string VendorName { get; set; }
        /// <summary>
        /// Additional connection options specific to the vendor/SDK.
        /// These are defined in the SDK's JSON configuration file.
        /// Examples: password, timeout, commKey, protocol, etc.
        /// </summary>
        public Dictionary<string, object> Options { get; set; }
    }

    public class DeviceResponse
    {
        public string DeviceId { get; set; }
        public string IpAddress { get; set; }
        public int Port { get; set; }
        public string VendorName { get; set; }
        public string Status { get; set; }
        public DeviceInfoResponse Info { get; set; }
    }

    public class DeviceInfoResponse
    {
        public string SerialNumber { get; set; }
        public string Model { get; set; }
        public string Manufacturer { get; set; }
        public string FirmwareVersion { get; set; }
        public string MacAddress { get; set; }
        public int UserCapacity { get; set; }
        public int UserCount { get; set; }
        public int LogCapacity { get; set; }
        public int LogCount { get; set; }
        public long? StorageTotal { get; set; }
        public long? StorageUsed { get; set; }
        public long? StorageFree { get; set; }
    }

    public class PersonRequest
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string CardNumber { get; set; }
        public string Pin { get; set; }
        public int Privilege { get; set; }
        public bool Enabled { get; set; } = true;
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public List<int> AccessGroups { get; set; }
    }

    public class PersonResponse
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string CardNumber { get; set; }
        public string Privilege { get; set; }
        public bool Enabled { get; set; }
    }

    public class AttendanceLogResponse
    {
        public string UserId { get; set; }
        public DateTime Timestamp { get; set; }
        public string VerifyMode { get; set; }
        public string State { get; set; }
        public string DeviceId { get; set; }
        public int DoorId { get; set; }
    }

    public class AttendanceQueryRequest
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string UserId { get; set; }
    }

    public class DoorResponse
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string State { get; set; }
    }

    public class DoorControlRequest
    {
        public int DoorId { get; set; }
        public int DelaySeconds { get; set; } = 5;
    }

    public class AccessRuleRequest
    {
        public string UserId { get; set; }
        public List<int> DoorIds { get; set; }
        public List<int> TimeZoneIds { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool Enabled { get; set; } = true;
    }

    public class ApiResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string ErrorCode { get; set; }

        public static ApiResponse Ok(string message = null)
        {
            return new ApiResponse { Success = true, Message = message };
        }

        public static ApiResponse Error(string message, string errorCode = null)
        {
            return new ApiResponse { Success = false, Message = message, ErrorCode = errorCode };
        }
    }

    public class ApiResponse<T> : ApiResponse
    {
        public T Data { get; set; }

        public static ApiResponse<T> Ok(T data, string message = null)
        {
            return new ApiResponse<T> { Success = true, Data = data, Message = message };
        }

        public new static ApiResponse<T> Error(string message, string errorCode = null)
        {
            return new ApiResponse<T> { Success = false, Message = message, ErrorCode = errorCode };
        }
    }

    public class EventMessage
    {
        public string EventType { get; set; }
        public string DeviceId { get; set; }
        public DateTime Timestamp { get; set; }
        public object Data { get; set; }
    }

    #region Enterprise Service Models

    // Health Monitor Models
    public class DeviceHealthResponse
    {
        public string DeviceId { get; set; }
        public string Status { get; set; }
        public DateTime LastChecked { get; set; }
        public DateTime? LastSuccessfulOperation { get; set; }
        public double? ResponseTimeMs { get; set; }
        public int ConsecutiveFailures { get; set; }
        public string LastError { get; set; }
        public Dictionary<string, object> Metrics { get; set; }
    }

    public class HealthThresholdsRequest
    {
        public int DegradedAfterFailures { get; set; } = 2;
        public int UnhealthyAfterFailures { get; set; } = 5;
        public int OfflineAfterMinutes { get; set; } = 10;
    }

    // Audit Logger Models
    public class AuditQueryRequest
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string UserId { get; set; }
        public string DeviceId { get; set; }
        public string Action { get; set; }
        public int? Limit { get; set; }
    }

    public class AuditEntryResponse
    {
        public string Id { get; set; }
        public DateTime Timestamp { get; set; }
        public string UserId { get; set; }
        public string DeviceId { get; set; }
        public string Action { get; set; }
        public string Details { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
    }

    // Backup Service Models
    public class BackupRequest
    {
        public string DeviceId { get; set; }
        public bool IncludeUsers { get; set; } = true;
        public bool IncludeLogs { get; set; } = true;
        public bool IncludeSettings { get; set; } = true;
    }

    public class BackupResponse
    {
        public string BackupId { get; set; }
        public string DeviceId { get; set; }
        public DateTime CreatedAt { get; set; }
        public long SizeBytes { get; set; }
        public string FilePath { get; set; }
        public int UserCount { get; set; }
        public int LogCount { get; set; }
        public int DoorCount { get; set; }
    }

    public class RestoreRequest
    {
        public string DeviceId { get; set; }
        public string BackupId { get; set; }
        public bool RestoreUsers { get; set; } = true;
        public bool RestoreLogs { get; set; } = false;
        public bool RestoreSettings { get; set; } = true;
    }

    // Batch Operation Models
    public class BatchOperationRequest
    {
        public List<string> DeviceIds { get; set; }
        public string OperationType { get; set; }
        public Dictionary<string, object> Parameters { get; set; }
        public int MaxConcurrency { get; set; } = 5;
        public bool ContinueOnError { get; set; } = true;
    }

    public class BatchResultResponse
    {
        public string OperationId { get; set; }
        public int TotalDevices { get; set; }
        public int SuccessCount { get; set; }
        public int FailureCount { get; set; }
        public List<BatchDeviceResult> Results { get; set; }
    }

    public class BatchDeviceResult
    {
        public string DeviceId { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
    }

    // Scheduling Models
    public class ScheduleRequest
    {
        public string Name { get; set; }
        public string DeviceId { get; set; }
        public string Action { get; set; }
        public string CronExpression { get; set; }
        public bool Enabled { get; set; } = true;
        public Dictionary<string, object> Parameters { get; set; }
    }

    public class ScheduleResponse
    {
        public string ScheduleId { get; set; }
        public string Name { get; set; }
        public string DeviceId { get; set; }
        public string Action { get; set; }
        public string CronExpression { get; set; }
        public bool Enabled { get; set; }
        public DateTime? NextRun { get; set; }
        public DateTime? LastRun { get; set; }
    }

    // Template Models
    public class DeviceTemplateRequest
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string VendorName { get; set; }
        public Dictionary<string, object> Settings { get; set; }
    }

    public class DeviceTemplateResponse
    {
        public string TemplateId { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string VendorName { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ModifiedAt { get; set; }
    }

    // Firmware Models
    public class FirmwareInfoResponse
    {
        public string CurrentVersion { get; set; }
        public DateTime? LastUpdated { get; set; }
        public string Model { get; set; }
    }

    public class FirmwareUpgradeRequest
    {
        public string DeviceId { get; set; }
        public string FirmwareFilePath { get; set; }
        public bool CreateBackupFirst { get; set; } = true;
    }

    // Anti-Passback Models
    public class AntiPassbackZoneRequest
    {
        public int ZoneId { get; set; }
        public string Name { get; set; }
        public string Mode { get; set; }
        public int? ResetTimeoutMinutes { get; set; }
        public List<int> EntryDoors { get; set; }
        public List<int> ExitDoors { get; set; }
        public bool RequireEntryBeforeExit { get; set; } = true;
        public bool AllowMultipleEntries { get; set; } = false;
    }

    public class AntiPassbackZoneResponse
    {
        public int ZoneId { get; set; }
        public string Name { get; set; }
        public string Mode { get; set; }
        public int? ResetTimeoutMinutes { get; set; }
        public List<int> EntryDoors { get; set; }
        public List<int> ExitDoors { get; set; }
    }

    public class UserPassbackStateResponse
    {
        public string UserId { get; set; }
        public int? CurrentZoneId { get; set; }
        public DateTime? LastEntryTime { get; set; }
        public DateTime? LastExitTime { get; set; }
        public bool IsInside { get; set; }
    }

    public class AntiPassbackViolationResponse
    {
        public string Id { get; set; }
        public DateTime Timestamp { get; set; }
        public string UserId { get; set; }
        public int ZoneId { get; set; }
        public string ZoneName { get; set; }
        public int DoorId { get; set; }
        public string ViolationType { get; set; }
        public bool AccessGranted { get; set; }
    }

    // Interlock Models
    public class InterlockGroupRequest
    {
        public int GroupId { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public List<int> DoorIds { get; set; }
        public bool Enabled { get; set; } = true;
        public int? TimeoutSeconds { get; set; }
        public bool AllowOverride { get; set; } = false;
    }

    public class InterlockGroupResponse
    {
        public int GroupId { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public List<int> DoorIds { get; set; }
        public bool Enabled { get; set; }
    }

    public class MantrapConfigRequest
    {
        public int MantrapId { get; set; }
        public string Name { get; set; }
        public int EntryDoorId { get; set; }
        public int ExitDoorId { get; set; }
        public int MaxOccupancyTimeMinutes { get; set; } = 2;
        public int MaxOccupancy { get; set; } = 1;
        public bool EmergencyOverrideEnabled { get; set; } = true;
    }

    public class MantrapStateResponse
    {
        public int MantrapId { get; set; }
        public bool EntryDoorOpen { get; set; }
        public bool ExitDoorOpen { get; set; }
        public bool Occupied { get; set; }
        public int CurrentOccupancy { get; set; }
        public DateTime? OccupiedSince { get; set; }
        public string CurrentUserId { get; set; }
        public bool InEmergencyMode { get; set; }
    }

    // Cache Models
    public class CacheStatisticsResponse
    {
        public long Hits { get; set; }
        public long Misses { get; set; }
        public long TotalEntries { get; set; }
        public long TotalSize { get; set; }
        public double HitRate { get; set; }
    }

    #endregion

    #region Generic Device API (v2) Models

    /// <summary>
    /// Request to execute a capability-based operation.
    /// </summary>
    public class ExecuteRequest
    {
        /// <summary>
        /// The capability to invoke (e.g., "attendance.users", "door.control").
        /// </summary>
        public string Capability { get; set; }

        /// <summary>
        /// The operation within the capability (e.g., "getAll", "open", "add").
        /// </summary>
        public string Operation { get; set; }

        /// <summary>
        /// Parameters for the operation.
        /// </summary>
        public Dictionary<string, object> Parameters { get; set; }
    }

    /// <summary>
    /// Response containing capability information.
    /// </summary>
    public class CapabilityResponse
    {
        /// <summary>
        /// Unique identifier for the capability.
        /// </summary>
        public string CapabilityId { get; set; }

        /// <summary>
        /// Category grouping for the capability.
        /// </summary>
        public string Category { get; set; }

        /// <summary>
        /// Human-readable description.
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// Whether this capability is supported by the device.
        /// </summary>
        public bool IsSupported { get; set; }

        /// <summary>
        /// List of supported operations.
        /// </summary>
        public List<string> Operations { get; set; }
    }

    #endregion
}
