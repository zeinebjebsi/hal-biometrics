using System.Collections.Generic;

namespace HAL.Kernel.Capabilities
{
    /// <summary>
    /// Default implementation of ICapability for defining device capabilities.
    /// </summary>
    public class CapabilityDefinition : ICapability
    {
        public string CapabilityId { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public bool IsSupported { get; set; } = true;
        public IEnumerable<string> Operations { get; set; } = new List<string>();
        public IDictionary<string, object> Properties { get; set; } = new Dictionary<string, object>();

        public CapabilityDefinition() { }

        public CapabilityDefinition(string capabilityId, string category)
        {
            CapabilityId = capabilityId;
            Category = category;
        }

        /// <summary>
        /// Gets a property value with type conversion.
        /// </summary>
        public T GetProperty<T>(string name, T defaultValue = default)
        {
            if (Properties != null && Properties.TryGetValue(name, out var value))
            {
                if (value is T typedValue)
                    return typedValue;

                try
                {
                    return (T)System.Convert.ChangeType(value, typeof(T));
                }
                catch
                {
                    return defaultValue;
                }
            }
            return defaultValue;
        }

        /// <summary>
        /// Checks if a specific operation is supported by this capability.
        /// </summary>
        public bool SupportsOperation(string operationName)
        {
            if (Operations == null) return false;
            foreach (var op in Operations)
            {
                if (op == operationName) return true;
            }
            return false;
        }

        public override string ToString() => $"{CapabilityId} ({Category})";
    }
}
