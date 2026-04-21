// =============================================================================
// HAL.Core Migration Guide
// =============================================================================
//
// HAL.Core types are being deprecated in favor of domain-specific Extensions.
// Please migrate your code to use the following namespaces:
//
// Time Attendance Types:
//   OLD: HAL.Core.Models.Person           -> NEW: HAL.Extensions.Attendance.Models.Person
//   OLD: HAL.Core.Models.AttendanceLog    -> NEW: HAL.Extensions.Attendance.Models.AttendanceLog
//   OLD: HAL.Core.Models.BiometricTemplate-> NEW: HAL.Extensions.Attendance.Models.BiometricTemplate
//   OLD: HAL.Core.Enums.UserPrivilege     -> NEW: HAL.Extensions.Attendance.Enums.UserPrivilege
//   OLD: HAL.Core.Enums.BiometricType     -> NEW: HAL.Extensions.Attendance.Enums.BiometricType
//   OLD: HAL.Core.Enums.VerifyMode        -> NEW: HAL.Extensions.Attendance.Enums.VerifyMode
//   OLD: HAL.Core.Enums.AttendanceState   -> NEW: HAL.Extensions.Attendance.Enums.AttendanceState
//   OLD: HAL.Core.Events.AttendanceEvent  -> NEW: HAL.Extensions.Attendance.Events.AttendanceEvent
//   OLD: HAL.Core.Interfaces.ITimeAttendanceDevice -> NEW: HAL.Extensions.Attendance.Interfaces.ITimeAttendanceDevice
//
// Access Control Types:
//   OLD: HAL.Core.Models.Door             -> NEW: HAL.Extensions.AccessControl.Models.Door
//   OLD: HAL.Core.Models.AccessRule       -> NEW: HAL.Extensions.AccessControl.Models.AccessRule
//   OLD: HAL.Core.Models.TimeZone         -> NEW: HAL.Extensions.AccessControl.Models.AccessTimeZone
//   OLD: HAL.Core.Enums.DoorState         -> NEW: HAL.Extensions.AccessControl.Enums.DoorState
//   OLD: HAL.Core.Enums.AlarmType         -> NEW: HAL.Extensions.AccessControl.Enums.AlarmType
//   OLD: HAL.Core.Events.AccessEvent      -> NEW: HAL.Extensions.AccessControl.Events.AccessEvent
//   OLD: HAL.Core.Events.AlarmEvent       -> NEW: HAL.Extensions.AccessControl.Events.AlarmEvent
//   OLD: HAL.Core.Events.DoorEvent        -> NEW: HAL.Extensions.AccessControl.Events.DoorEvent
//   OLD: HAL.Core.Interfaces.IAccessControlDevice -> NEW: HAL.Extensions.AccessControl.Interfaces.IAccessControlDevice
//
// Domain-Agnostic Types (now in HAL.Kernel):
//   OLD: HAL.Core.Results.OperationResult -> NEW: HAL.Kernel.Results.OperationResult
//   OLD: HAL.Core.Enums.DeviceStatus      -> NEW: HAL.Kernel.Enums.DeviceStatus
//   OLD: HAL.Core.Models.DeviceInfo       -> NEW: HAL.Kernel.Models.DeviceInfo
//   OLD: HAL.Core.Events.DeviceEvent      -> NEW: HAL.Kernel.Events.DeviceEvent
//   OLD: HAL.Core.Events.ConnectionEvent  -> NEW: HAL.Kernel.Events.ConnectionEvent
//
// For capability-based device access, use:
//   HAL.Contracts.IDeviceAdapter
//
// =============================================================================

namespace HAL.Core
{
    /// <summary>
    /// Provides extension methods for migrating from HAL.Core types to Extension types.
    /// </summary>
    public static class MigrationExtensions
    {
        /// <summary>
        /// Converts a HAL.Core.Models.Person to HAL.Extensions.Attendance.Models.Person.
        /// </summary>
        public static HAL.Extensions.Attendance.Models.Person ToExtension(this HAL.Core.Models.Person source)
        {
            if (source == null) return null;
            return new HAL.Extensions.Attendance.Models.Person
            {
                Id = source.Id,
                Name = source.Name,
                CardNumber = source.CardNumber,
                Pin = source.Pin,
                Privilege = (HAL.Extensions.Attendance.Enums.UserPrivilege)(int)source.Privilege,
                Enabled = source.Enabled,
                StartDate = source.StartDate,
                EndDate = source.EndDate,
                AccessGroups = source.AccessGroups != null ? new System.Collections.Generic.List<int>(source.AccessGroups) : new System.Collections.Generic.List<int>(),
                CustomFields = source.CustomFields != null ? new System.Collections.Generic.Dictionary<string, string>(source.CustomFields) : new System.Collections.Generic.Dictionary<string, string>()
            };
        }

        /// <summary>
        /// Converts a HAL.Extensions.Attendance.Models.Person to HAL.Core.Models.Person.
        /// </summary>
        public static HAL.Core.Models.Person ToCore(this HAL.Extensions.Attendance.Models.Person source)
        {
            if (source == null) return null;
            return new HAL.Core.Models.Person
            {
                Id = source.Id,
                Name = source.Name,
                CardNumber = source.CardNumber,
                Pin = source.Pin,
                Privilege = (HAL.Core.Enums.UserPrivilege)(int)source.Privilege,
                Enabled = source.Enabled,
                StartDate = source.StartDate,
                EndDate = source.EndDate,
                AccessGroups = source.AccessGroups != null ? new System.Collections.Generic.List<int>(source.AccessGroups) : new System.Collections.Generic.List<int>(),
                CustomFields = source.CustomFields != null ? new System.Collections.Generic.Dictionary<string, string>(source.CustomFields) : new System.Collections.Generic.Dictionary<string, string>()
            };
        }

        /// <summary>
        /// Converts a HAL.Core.Models.Door to HAL.Extensions.AccessControl.Models.Door.
        /// </summary>
        public static HAL.Extensions.AccessControl.Models.Door ToExtension(this HAL.Core.Models.Door source)
        {
            if (source == null) return null;
            return new HAL.Extensions.AccessControl.Models.Door
            {
                Id = source.Id,
                Name = source.Name,
                State = (HAL.Extensions.AccessControl.Enums.DoorState)(int)source.State,
                SensorEnabled = source.SensorEnabled,
                LockDelay = source.LockDelay,
                OpenTimeout = source.OpenTimeout,
                ForceOpenAlarmEnabled = source.ForceOpenAlarmEnabled,
                OpenTooLongAlarmEnabled = source.OpenTooLongAlarmEnabled
            };
        }

        /// <summary>
        /// Converts a HAL.Extensions.AccessControl.Models.Door to HAL.Core.Models.Door.
        /// </summary>
        public static HAL.Core.Models.Door ToCore(this HAL.Extensions.AccessControl.Models.Door source)
        {
            if (source == null) return null;
            return new HAL.Core.Models.Door
            {
                Id = source.Id,
                Name = source.Name,
                State = (HAL.Core.Enums.DoorState)(int)source.State,
                SensorEnabled = source.SensorEnabled,
                LockDelay = source.LockDelay,
                OpenTimeout = source.OpenTimeout,
                ForceOpenAlarmEnabled = source.ForceOpenAlarmEnabled,
                OpenTooLongAlarmEnabled = source.OpenTooLongAlarmEnabled
            };
        }
    }
}
