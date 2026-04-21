using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Interlock type.
    /// </summary>
    public enum InterlockType
    {
        /// <summary>
        /// Standard interlock - only one door can be open at a time.
        /// </summary>
        Standard,

        /// <summary>
        /// Mantrap/Airlock - entry door must close before exit door can open.
        /// </summary>
        Mantrap,

        /// <summary>
        /// Sequential - doors must be opened in order.
        /// </summary>
        Sequential
    }

    /// <summary>
    /// Interlock group configuration.
    /// </summary>
    public class InterlockGroup
    {
        public int GroupId { get; set; }
        public string Name { get; set; }
        public InterlockType Type { get; set; }
        public List<int> DoorIds { get; set; } = new List<int>();
        public bool Enabled { get; set; } = true;
        public TimeSpan? Timeout { get; set; }
        public bool AllowOverride { get; set; } = false;
        public string OverrideCredentialType { get; set; }
    }

    /// <summary>
    /// Mantrap/Airlock configuration.
    /// </summary>
    public class MantrapConfig
    {
        public int MantrapId { get; set; }
        public string Name { get; set; }
        public int EntryDoorId { get; set; }
        public int ExitDoorId { get; set; }
        public TimeSpan MaxOccupancyTime { get; set; } = TimeSpan.FromMinutes(2);
        public bool RequireBothDoorsToClose { get; set; } = true;
        public bool AllowTailgating { get; set; } = false;
        public int MaxOccupancy { get; set; } = 1;
        public bool EmergencyOverrideEnabled { get; set; } = true;
    }

    /// <summary>
    /// Current state of a mantrap.
    /// </summary>
    public class MantrapState
    {
        public int MantrapId { get; set; }
        public bool EntryDoorOpen { get; set; }
        public bool ExitDoorOpen { get; set; }
        public bool Occupied { get; set; }
        public int CurrentOccupancy { get; set; }
        public DateTime? OccupiedSince { get; set; }
        public string CurrentUserId { get; set; }
        public bool EntryLocked { get; set; }
        public bool ExitLocked { get; set; }
        public bool InEmergencyMode { get; set; }
    }

    /// <summary>
    /// Interlock event.
    /// </summary>
    public class InterlockEvent
    {
        public DateTime Timestamp { get; set; }
        public int GroupId { get; set; }
        public string GroupName { get; set; }
        public InterlockType Type { get; set; }
        public string EventType { get; set; }
        public int? DoorId { get; set; }
        public string UserId { get; set; }
        public bool AccessGranted { get; set; }
        public string Reason { get; set; }
    }

    /// <summary>
    /// Service for managing door interlocks and mantraps.
    /// </summary>
    public interface IInterlockService
    {
        /// <summary>
        /// Event raised on interlock events.
        /// </summary>
        event EventHandler<InterlockEvent> OnInterlockEvent;

        #region Interlock Groups

        /// <summary>
        /// Configure an interlock group.
        /// </summary>
        Task<OperationResult> ConfigureGroupAsync(
            string deviceId,
            InterlockGroup group,
            CancellationToken ct = default);

        /// <summary>
        /// Get all interlock groups.
        /// </summary>
        Task<OperationResult<IEnumerable<InterlockGroup>>> GetGroupsAsync(
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Get a specific interlock group.
        /// </summary>
        Task<OperationResult<InterlockGroup>> GetGroupAsync(
            string deviceId,
            int groupId,
            CancellationToken ct = default);

        /// <summary>
        /// Delete an interlock group.
        /// </summary>
        Task<OperationResult> DeleteGroupAsync(
            string deviceId,
            int groupId,
            CancellationToken ct = default);

        /// <summary>
        /// Enable/disable an interlock group.
        /// </summary>
        Task<OperationResult> SetGroupEnabledAsync(
            string deviceId,
            int groupId,
            bool enabled,
            CancellationToken ct = default);

        #endregion

        #region Mantrap Operations

        /// <summary>
        /// Configure a mantrap.
        /// </summary>
        Task<OperationResult> ConfigureMantrapAsync(
            string deviceId,
            MantrapConfig config,
            CancellationToken ct = default);

        /// <summary>
        /// Get mantrap configuration.
        /// </summary>
        Task<OperationResult<MantrapConfig>> GetMantrapConfigAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default);

        /// <summary>
        /// Get current mantrap state.
        /// </summary>
        Task<OperationResult<MantrapState>> GetMantrapStateAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default);

        /// <summary>
        /// Request entry to mantrap.
        /// </summary>
        Task<OperationResult> RequestMantrapEntryAsync(
            string deviceId,
            int mantrapId,
            string userId,
            CancellationToken ct = default);

        /// <summary>
        /// Request exit from mantrap.
        /// </summary>
        Task<OperationResult> RequestMantrapExitAsync(
            string deviceId,
            int mantrapId,
            string userId,
            CancellationToken ct = default);

        /// <summary>
        /// Reset mantrap to default state.
        /// </summary>
        Task<OperationResult> ResetMantrapAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default);

        /// <summary>
        /// Activate emergency mode (unlock all doors).
        /// </summary>
        Task<OperationResult> ActivateEmergencyModeAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default);

        /// <summary>
        /// Deactivate emergency mode.
        /// </summary>
        Task<OperationResult> DeactivateEmergencyModeAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default);

        #endregion

        #region Validation

        /// <summary>
        /// Check if a door can be opened based on interlock rules.
        /// </summary>
        Task<OperationResult<bool>> CanOpenDoorAsync(
            string deviceId,
            int doorId,
            CancellationToken ct = default);

        /// <summary>
        /// Get interlock event history.
        /// </summary>
        Task<OperationResult<IEnumerable<InterlockEvent>>> GetEventsAsync(
            string deviceId,
            DateTime? from = null,
            DateTime? to = null,
            int? groupId = null,
            CancellationToken ct = default);

        #endregion
    }
}
