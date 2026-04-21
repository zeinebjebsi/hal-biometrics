namespace HAL.Kernel.Capabilities
{
    /// <summary>
    /// Domain-agnostic capability categories that apply to all device types.
    /// Domain-specific categories should be defined in extension assemblies
    /// (e.g., HAL.Extensions.AccessControl, HAL.Extensions.Attendance).
    /// </summary>
    public static class CapabilityCategories
    {
        // Domain-agnostic categories (stay in Kernel)
        public const string DeviceManagement = "DeviceManagement";
        public const string Firmware = "Firmware";
        public const string Events = "Events";
        public const string Communication = "Communication";
        public const string Storage = "Storage";
        public const string Diagnostics = "Diagnostics";
    }

    /// <summary>
    /// Domain-agnostic capability IDs that apply to all device types.
    /// Domain-specific capability IDs should be defined in extension assemblies.
    /// </summary>
    public static class StandardCapabilities
    {
        // Device management (domain-agnostic)
        public const string DeviceInfo = "device.info";
        public const string DeviceTime = "device.time";
        public const string DeviceReboot = "device.reboot";
        public const string DeviceStatus = "device.status";
        public const string DeviceFirmware = "device.firmware";

        // Events (domain-agnostic)
        public const string RealTimeEvents = "events.realtime";
        public const string EventHistory = "events.history";

        // Communication (domain-agnostic)
        public const string Ping = "comm.ping";
        public const string HealthCheck = "comm.health";

        // Storage (domain-agnostic)
        public const string DataBackup = "storage.backup";
        public const string DataRestore = "storage.restore";
        public const string DataClear = "storage.clear";
    }
}

namespace HAL.Kernel.Capabilities.Domains
{
    /// <summary>
    /// Attendance/Time domain capability categories.
    /// NOTE: These should migrate to HAL.Extensions.Attendance in the future.
    /// Kept here temporarily for backward compatibility.
    /// </summary>
    public static class AttendanceCategories
    {
        public const string Attendance = "Attendance";
        public const string UserManagement = "UserManagement";
        public const string Biometric = "Biometric";
    }

    /// <summary>
    /// Attendance/Time domain capability IDs.
    /// NOTE: These should migrate to HAL.Extensions.Attendance in the future.
    /// </summary>
    public static class AttendanceCapabilities
    {
        public const string AttendanceRead = "attendance.read";
        public const string AttendanceUsers = "attendance.users";
        public const string BiometricEnroll = "biometric.enroll";
        public const string BiometricVerify = "biometric.verify";
    }

    /// <summary>
    /// Access Control domain capability categories.
    /// NOTE: These should migrate to HAL.Extensions.AccessControl in the future.
    /// Kept here temporarily for backward compatibility.
    /// </summary>
    public static class AccessControlCategories
    {
        public const string DoorControl = "DoorControl";
        public const string AccessControl = "AccessControl";
        public const string Security = "Security";
    }

    /// <summary>
    /// Access Control domain capability IDs.
    /// NOTE: These should migrate to HAL.Extensions.AccessControl in the future.
    /// </summary>
    public static class AccessControlCapabilities
    {
        public const string DoorControl = "door.control";
        public const string DoorStatus = "door.status";
        public const string AccessRules = "access.rules";
        public const string TimeZones = "access.timezones";
        public const string AntiPassback = "access.antipassback";
        public const string Interlock = "access.interlock";
        public const string Alarms = "security.alarms";
    }
}
