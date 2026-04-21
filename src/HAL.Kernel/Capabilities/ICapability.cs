using System.Collections.Generic;

namespace HAL.Kernel.Capabilities
{
    /// <summary>
    /// Represents a capability that a device supports (e.g., "attendance.read", "door.control").
    /// Capabilities are the domain-agnostic way to describe what a device can do.
    /// </summary>
    public interface ICapability
    {
        /// <summary>
        /// Unique identifier for the capability (e.g., "attendance.read", "door.control", "biometric.enroll").
        /// Format: "{category}.{action}" where category groups related capabilities.
        /// </summary>
        string CapabilityId { get; }

        /// <summary>
        /// Category grouping for the capability (e.g., "Attendance", "DoorControl", "Biometric").
        /// </summary>
        string Category { get; }

        /// <summary>
        /// Human-readable description of what this capability provides.
        /// </summary>
        string Description { get; }

        /// <summary>
        /// Whether this capability is currently available/supported by the device.
        /// </summary>
        bool IsSupported { get; }

        /// <summary>
        /// List of operations supported by this capability (e.g., "getAll", "add", "delete", "clear").
        /// </summary>
        IEnumerable<string> Operations { get; }

        /// <summary>
        /// Additional properties/metadata about this capability (e.g., maxUsers, supportsDateRange).
        /// </summary>
        IDictionary<string, object> Properties { get; }
    }
}
