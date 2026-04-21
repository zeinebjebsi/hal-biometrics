using System.Collections.Generic;
using Newtonsoft.Json;

namespace HAL.Configuration.Models
{
    public class SdkDefinition
    {
        [JsonProperty("sdk")]
        public SdkInfo Sdk { get; set; }

        [JsonProperty("connection")]
        public ConnectionConfig Connection { get; set; }

        /// <summary>
        /// New capability-based configuration (preferred).
        /// </summary>
        [JsonProperty("capabilities")]
        public List<CapabilityConfig> Capabilities { get; set; }

        // Legacy domain-specific sections (kept for backward compatibility)
        [JsonProperty("users")]
        public OperationSection Users { get; set; }

        [JsonProperty("attendance")]
        public OperationSection Attendance { get; set; }

        [JsonProperty("accessControl")]
        public OperationSection AccessControl { get; set; }

        [JsonProperty("doors")]
        public OperationSection Doors { get; set; }

        [JsonProperty("biometrics")]
        public OperationSection Biometrics { get; set; }

        [JsonProperty("cards")]
        public OperationSection Cards { get; set; }

        [JsonProperty("events")]
        public EventsConfig Events { get; set; }

        [JsonProperty("alarms")]
        public OperationSection Alarms { get; set; }

        [JsonProperty("statistics")]
        public OperationSection Statistics { get; set; }

        [JsonProperty("device")]
        public OperationSection Device { get; set; }

        [JsonProperty("nativeFunctions")]
        public Dictionary<string, NativeFunctionDef> NativeFunctions { get; set; }

        [JsonProperty("typeConverters")]
        public Dictionary<string, string> TypeConverters { get; set; }

        /// <summary>
        /// Gets a capability by ID, checking both new capabilities and legacy sections.
        /// </summary>
        public CapabilityConfig GetCapability(string capabilityId)
        {
            // Check new capabilities first
            if (Capabilities != null)
            {
                foreach (var cap in Capabilities)
                {
                    if (cap.Id == capabilityId)
                        return cap;
                }
            }

            // Map legacy sections to capability IDs
            return MapLegacySectionToCapability(capabilityId);
        }

        private CapabilityConfig MapLegacySectionToCapability(string capabilityId)
        {
            OperationSection section = null;
            string category = null;

            switch (capabilityId)
            {
                case "attendance.users":
                    section = Users;
                    category = "UserManagement";
                    break;
                case "attendance.read":
                    section = Attendance;
                    category = "Attendance";
                    break;
                case "door.control":
                    section = Doors;
                    category = "DoorControl";
                    break;
                case "access.rules":
                    section = AccessControl;
                    category = "AccessControl";
                    break;
                case "biometric.enroll":
                    section = Biometrics;
                    category = "Biometric";
                    break;
                case "security.alarms":
                    section = Alarms;
                    category = "Security";
                    break;
                case "device.info":
                case "device.time":
                case "device.reboot":
                    section = Device;
                    category = "DeviceManagement";
                    break;
            }

            if (section == null) return null;

            return new CapabilityConfig
            {
                Id = capabilityId,
                Category = category,
                Operations = section.Methods,
                IsSupported = true,
                TableName = section.TableName,
                FieldMappings = section.FieldMappings
            };
        }
    }

    /// <summary>
    /// Configuration for a device capability.
    /// </summary>
    public class CapabilityConfig
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("category")]
        public string Category { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("isSupported")]
        public bool IsSupported { get; set; } = true;

        [JsonProperty("operations")]
        public Dictionary<string, MethodMapping> Operations { get; set; }

        [JsonProperty("properties")]
        public Dictionary<string, object> Properties { get; set; }

        /// <summary>
        /// Table name for data operations (used for GetDeviceData/SetDeviceData calls).
        /// </summary>
        [JsonProperty("tableName")]
        public string TableName { get; set; }

        /// <summary>
        /// Field mappings for converting between native SDK data and domain objects.
        /// Maps property names to native field definitions.
        /// </summary>
        [JsonProperty("fieldMappings")]
        public Dictionary<string, PropertyMapping> FieldMappings { get; set; }
    }

    public class SdkInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("version")]
        public string Version { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; } = "Native"; // "Native" or "COM"

        [JsonProperty("nativeLibrary")]
        public string NativeLibrary { get; set; }

        [JsonProperty("nativeLibraryPath")]
        public string NativeLibraryPath { get; set; }

        [JsonProperty("callingConvention")]
        public string CallingConvention { get; set; } = "StdCall";

        [JsonProperty("characterSet")]
        public string CharacterSet { get; set; } = "Ansi";

        // COM-specific properties
        [JsonProperty("progId")]
        public string ProgId { get; set; }

        [JsonProperty("machineNumber")]
        public int MachineNumber { get; set; } = 1;

        public bool IsCom => Type?.ToUpperInvariant() == "COM";
    }

    public class ConnectionConfig
    {
        [JsonProperty("methods")]
        public Dictionary<string, MethodMapping> Methods { get; set; }

        [JsonProperty("connectionString")]
        public ConnectionStringConfig ConnectionString { get; set; }
    }

    public class ConnectionStringConfig
    {
        [JsonProperty("format")]
        public string Format { get; set; }

        [JsonProperty("parameters")]
        public List<ParameterMapping> Parameters { get; set; }
    }
}
