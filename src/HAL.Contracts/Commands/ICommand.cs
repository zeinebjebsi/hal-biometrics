using System.Collections.Generic;

namespace HAL.Contracts.Commands
{
    /// <summary>
    /// Represents a command to be executed on a device.
    /// Commands are the building blocks for device operations.
    /// </summary>
    public interface ICommand
    {
        /// <summary>
        /// The capability this command targets (e.g., "attendance.read", "door.control").
        /// </summary>
        string CapabilityId { get; }

        /// <summary>
        /// The specific operation within the capability (e.g., "getAll", "open", "add").
        /// </summary>
        string OperationName { get; }

        /// <summary>
        /// Parameters for the command execution.
        /// </summary>
        IDictionary<string, object> Parameters { get; }
    }

    /// <summary>
    /// Base implementation of ICommand.
    /// </summary>
    public class DeviceCommand : ICommand
    {
        public string CapabilityId { get; set; }
        public string OperationName { get; set; }
        public IDictionary<string, object> Parameters { get; set; } = new Dictionary<string, object>();

        public DeviceCommand() { }

        public DeviceCommand(string capabilityId, string operationName)
        {
            CapabilityId = capabilityId;
            OperationName = operationName;
        }

        public DeviceCommand WithParameter(string name, object value)
        {
            Parameters[name] = value;
            return this;
        }
    }
}
