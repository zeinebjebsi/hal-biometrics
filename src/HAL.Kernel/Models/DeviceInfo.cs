using System;
using System.Collections.Generic;

namespace HAL.Kernel.Models
{
    /// <summary>
    /// Contains information about a connected device.
    /// Domain-agnostic: can represent any hardware device type.
    /// </summary>
    public class DeviceInfo
    {
        /// <summary>
        /// Device serial number.
        /// </summary>
        public string SerialNumber { get; set; }

        /// <summary>
        /// Device model identifier.
        /// </summary>
        public string Model { get; set; }

        /// <summary>
        /// Device manufacturer/vendor.
        /// </summary>
        public string Manufacturer { get; set; }

        /// <summary>
        /// Firmware version string.
        /// </summary>
        public string FirmwareVersion { get; set; }

        /// <summary>
        /// Hardware version string.
        /// </summary>
        public string HardwareVersion { get; set; }

        /// <summary>
        /// MAC address (for network devices).
        /// </summary>
        public string MacAddress { get; set; }

        /// <summary>
        /// Device's current time (if supported).
        /// </summary>
        public DateTime? DeviceTime { get; set; }

        /// <summary>
        /// Device family/type (e.g., "AccessController", "Camera", "Sensor", "Terminal").
        /// </summary>
        public string DeviceType { get; set; }

        /// <summary>
        /// Platform/architecture identifier.
        /// </summary>
        public string Platform { get; set; }

        /// <summary>
        /// Device-specific statistics (counts, capacities, etc.).
        /// Keys are domain-specific: "UserCount", "LogCount", "StorageFree", etc.
        /// </summary>
        public Dictionary<string, object> Statistics { get; set; } = new Dictionary<string, object>();

        /// <summary>
        /// Device-specific properties and configuration values.
        /// </summary>
        public Dictionary<string, object> Properties { get; set; } = new Dictionary<string, object>();

        /// <summary>
        /// List of capability identifiers supported by this device.
        /// </summary>
        public List<string> SupportedCapabilities { get; set; } = new List<string>();

        #region Convenience Accessors for Common Statistics

        /// <summary>
        /// Gets a statistic value, or default if not present.
        /// </summary>
        public T GetStatistic<T>(string key, T defaultValue = default)
        {
            if (Statistics != null && Statistics.TryGetValue(key, out var value))
            {
                if (value is T typedValue)
                    return typedValue;

                try
                {
                    return (T)Convert.ChangeType(value, typeof(T));
                }
                catch
                {
                    return defaultValue;
                }
            }
            return defaultValue;
        }

        /// <summary>
        /// Sets a statistic value.
        /// </summary>
        public void SetStatistic(string key, object value)
        {
            if (Statistics == null)
                Statistics = new Dictionary<string, object>();
            Statistics[key] = value;
        }

        /// <summary>
        /// Gets a property value, or default if not present.
        /// </summary>
        public T GetProperty<T>(string key, T defaultValue = default)
        {
            if (Properties != null && Properties.TryGetValue(key, out var value))
            {
                if (value is T typedValue)
                    return typedValue;

                try
                {
                    return (T)Convert.ChangeType(value, typeof(T));
                }
                catch
                {
                    return defaultValue;
                }
            }
            return defaultValue;
        }

        /// <summary>
        /// Sets a property value.
        /// </summary>
        public void SetProperty(string key, object value)
        {
            if (Properties == null)
                Properties = new Dictionary<string, object>();
            Properties[key] = value;
        }

        #endregion
    }

    /// <summary>
    /// Common statistic keys for various device types.
    /// </summary>
    public static class DeviceStatistics
    {
        // Access Control / Attendance
        public const string UserCount = "UserCount";
        public const string UserCapacity = "UserCapacity";
        public const string FingerprintCount = "FingerprintCount";
        public const string FingerprintCapacity = "FingerprintCapacity";
        public const string FaceCount = "FaceCount";
        public const string FaceCapacity = "FaceCapacity";
        public const string CardCount = "CardCount";
        public const string CardCapacity = "CardCapacity";
        public const string LogCount = "LogCount";
        public const string LogCapacity = "LogCapacity";

        // Storage
        public const string StorageTotal = "StorageTotal";
        public const string StorageUsed = "StorageUsed";
        public const string StorageFree = "StorageFree";

        // Network
        public const string IpAddress = "IpAddress";
        public const string Gateway = "Gateway";
        public const string SubnetMask = "SubnetMask";
        public const string Dhcp = "DhcpEnabled";

        // System
        public const string Uptime = "Uptime";
        public const string CpuUsage = "CpuUsage";
        public const string MemoryUsage = "MemoryUsage";
        public const string Temperature = "Temperature";

        // Camera/Video
        public const string Resolution = "Resolution";
        public const string FrameRate = "FrameRate";
        public const string StreamCount = "StreamCount";
    }
}
