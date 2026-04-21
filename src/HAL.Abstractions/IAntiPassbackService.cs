using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Anti-passback mode.
    /// </summary>
    public enum AntiPassbackMode
    {
        /// <summary>
        /// No anti-passback.
        /// </summary>
        Disabled,

        /// <summary>
        /// Soft anti-passback - logs violation but allows access.
        /// </summary>
        Soft,

        /// <summary>
        /// Hard anti-passback - denies access on violation.
        /// </summary>
        Hard,

        /// <summary>
        /// Timed anti-passback - resets after a timeout.
        /// </summary>
        Timed
    }

    /// <summary>
    /// Anti-passback zone configuration.
    /// </summary>
    public class AntiPassbackZone
    {
        public int ZoneId { get; set; }
        public string Name { get; set; }
        public AntiPassbackMode Mode { get; set; }
        public TimeSpan? ResetTimeout { get; set; }
        public List<int> EntryDoors { get; set; } = new List<int>();
        public List<int> ExitDoors { get; set; } = new List<int>();
        public bool RequireEntryBeforeExit { get; set; } = true;
        public bool AllowMultipleEntries { get; set; } = false;
    }

    /// <summary>
    /// Anti-passback violation record.
    /// </summary>
    public class AntiPassbackViolation
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public DateTime Timestamp { get; set; }
        public string UserId { get; set; }
        public string UserName { get; set; }
        public int ZoneId { get; set; }
        public string ZoneName { get; set; }
        public int DoorId { get; set; }
        public string DoorName { get; set; }
        public string DeviceId { get; set; }
        public AntiPassbackMode Mode { get; set; }
        public bool AccessGranted { get; set; }
        public string ViolationType { get; set; }
    }

    /// <summary>
    /// User's current anti-passback state.
    /// </summary>
    public class UserPassbackState
    {
        public string UserId { get; set; }
        public int? CurrentZoneId { get; set; }
        public DateTime? LastEntryTime { get; set; }
        public DateTime? LastExitTime { get; set; }
        public int? LastDoorId { get; set; }
        public bool IsInside { get; set; }
    }

    /// <summary>
    /// Service for managing anti-passback rules.
    /// </summary>
    public interface IAntiPassbackService
    {
        /// <summary>
        /// Event raised when anti-passback violation occurs.
        /// </summary>
        event EventHandler<AntiPassbackViolation> OnViolation;

        /// <summary>
        /// Configure an anti-passback zone.
        /// </summary>
        Task<OperationResult> ConfigureZoneAsync(
            string deviceId,
            AntiPassbackZone zone,
            CancellationToken ct = default);

        /// <summary>
        /// Get all configured zones.
        /// </summary>
        Task<OperationResult<IEnumerable<AntiPassbackZone>>> GetZonesAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Get a specific zone configuration.
        /// </summary>
        Task<OperationResult<AntiPassbackZone>> GetZoneAsync(
            string deviceId,
            int zoneId,
            CancellationToken ct = default);

        /// <summary>
        /// Delete a zone.
        /// </summary>
        Task<OperationResult> DeleteZoneAsync(
            string deviceId,
            int zoneId,
            CancellationToken ct = default);

        /// <summary>
        /// Get user's current passback state.
        /// </summary>
        Task<OperationResult<UserPassbackState>> GetUserStateAsync(
            string userId,
            CancellationToken ct = default);

        /// <summary>
        /// Reset user's passback state (allow re-entry).
        /// </summary>
        Task<OperationResult> ResetUserStateAsync(
            string userId,
            CancellationToken ct = default);

        /// <summary>
        /// Reset all users' passback states in a zone.
        /// </summary>
        Task<OperationResult> ResetZoneAsync(
            int zoneId,
            CancellationToken ct = default);

        /// <summary>
        /// Get violations history.
        /// </summary>
        Task<OperationResult<IEnumerable<AntiPassbackViolation>>> GetViolationsAsync(
            DateTime? from = null,
            DateTime? to = null,
            string userId = null,
            int? zoneId = null,
            CancellationToken ct = default);

        /// <summary>
        /// Validate if a user can enter/exit through a door.
        /// </summary>
        Task<OperationResult<bool>> ValidateAccessAsync(
            string userId,
            int doorId,
            bool isEntry,
            CancellationToken ct = default);

        /// <summary>
        /// Record an access event (entry/exit) for tracking.
        /// </summary>
        Task<OperationResult> RecordAccessAsync(
            string userId,
            int doorId,
            bool isEntry,
            CancellationToken ct = default);

        /// <summary>
        /// Enable/disable anti-passback globally.
        /// </summary>
        Task<OperationResult> SetEnabledAsync(
            string deviceId,
            bool enabled,
            CancellationToken ct = default);
    }
}
