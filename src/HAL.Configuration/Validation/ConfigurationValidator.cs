using System.Collections.Generic;
using HAL.Configuration.Models;

namespace HAL.Configuration.Validation
{
    public class ConfigurationValidator
    {
        public bool Validate(SdkDefinition config, out string[] errors)
        {
            var errorList = new List<string>();

            if (config == null)
            {
                errors = new[] { "Configuration is null" };
                return false;
            }

            ValidateSdkInfo(config.Sdk, errorList);
            ValidateConnection(config.Connection, errorList);

            // Validate new capability-based configuration
            ValidateCapabilities(config.Capabilities, errorList);

            // Validate legacy sections for backward compatibility
            ValidateOperationSection(config.Users, "users", errorList);
            ValidateOperationSection(config.Attendance, "attendance", errorList);
            ValidateOperationSection(config.AccessControl, "accessControl", errorList);
            ValidateOperationSection(config.Doors, "doors", errorList);
            ValidateOperationSection(config.Biometrics, "biometrics", errorList);
            ValidateOperationSection(config.Cards, "cards", errorList);
            ValidateOperationSection(config.Alarms, "alarms", errorList);
            ValidateOperationSection(config.Statistics, "statistics", errorList);
            ValidateOperationSection(config.Device, "device", errorList);
            ValidateEvents(config.Events, errorList);

            errors = errorList.ToArray();
            return errorList.Count == 0;
        }

        private void ValidateCapabilities(List<CapabilityConfig> capabilities, List<string> errors)
        {
            if (capabilities == null || capabilities.Count == 0)
                return;  // Capabilities are optional (legacy configs may not have them)

            var seenIds = new HashSet<string>();

            foreach (var capability in capabilities)
            {
                if (string.IsNullOrEmpty(capability.Id))
                {
                    errors.Add("Capability ID is required for each capability");
                    continue;
                }

                // Check for duplicate capability IDs
                if (!seenIds.Add(capability.Id))
                {
                    errors.Add($"Duplicate capability ID: {capability.Id}");
                }

                // Validate capability ID format (should be category.operation format)
                if (!capability.Id.Contains("."))
                {
                    errors.Add($"Capability ID '{capability.Id}' should use dot notation (e.g., 'attendance.read')");
                }

                // Validate operations if capability is supported
                if (capability.IsSupported && capability.Operations != null)
                {
                    foreach (var operation in capability.Operations)
                    {
                        ValidateMethodMapping(operation.Value, $"capabilities[{capability.Id}].{operation.Key}", errors);
                    }
                }
            }
        }

        private void ValidateSdkInfo(SdkInfo sdk, List<string> errors)
        {
            if (sdk == null)
            {
                errors.Add("SDK info is required");
                return;
            }

            if (string.IsNullOrEmpty(sdk.Name))
                errors.Add("SDK name is required");

            if (string.IsNullOrEmpty(sdk.NativeLibrary))
                errors.Add("SDK native library is required");
        }

        private void ValidateConnection(ConnectionConfig connection, List<string> errors)
        {
            if (connection == null)
            {
                errors.Add("Connection configuration is required");
                return;
            }

            if (connection.Methods == null || connection.Methods.Count == 0)
            {
                errors.Add("Connection methods are required");
                return;
            }

            if (!connection.Methods.ContainsKey("connect"))
                errors.Add("Connection 'connect' method is required");

            if (!connection.Methods.ContainsKey("disconnect"))
                errors.Add("Connection 'disconnect' method is required");
        }

        private void ValidateOperationSection(OperationSection section, string sectionName, List<string> errors)
        {
            if (section == null)
                return;

            if (section.Methods != null)
            {
                foreach (var method in section.Methods)
                {
                    ValidateMethodMapping(method.Value, $"{sectionName}.{method.Key}", errors);
                }
            }
        }

        private void ValidateMethodMapping(MethodMapping mapping, string methodPath, List<string> errors)
        {
            if (mapping == null)
            {
                errors.Add($"Method mapping is null at {methodPath}");
                return;
            }

            if (string.IsNullOrEmpty(mapping.NativeFunction))
                errors.Add($"Native function is required for {methodPath}");
        }

        private void ValidateEvents(EventsConfig events, List<string> errors)
        {
            if (events?.RealTime?.Callbacks != null)
            {
                foreach (var callback in events.RealTime.Callbacks)
                {
                    if (string.IsNullOrEmpty(callback.Value.NativeCallback))
                        errors.Add($"Native callback is required for event {callback.Key}");

                    if (string.IsNullOrEmpty(callback.Value.EventType))
                        errors.Add($"Event type is required for callback {callback.Key}");
                }
            }
        }
    }
}
