using System;
using System.Collections.Generic;
using HAL.Configuration.Models;
using HAL.Discovery.Attributes;

namespace HAL.Discovery.Models
{
    /// <summary>
    /// Describes a discovered adapter with all its metadata.
    /// </summary>
    public class AdapterDescriptor
    {
        /// <summary>
        /// Gets or sets the vendor name for this adapter.
        /// </summary>
        public string VendorName { get; set; }

        /// <summary>
        /// Gets or sets the discovery mechanism that found this adapter.
        /// </summary>
        public DiscoveryMechanism DiscoveredBy { get; set; }

        /// <summary>
        /// Gets or sets the source type of this adapter.
        /// </summary>
        public AdapterSourceType SourceType { get; set; }

        /// <summary>
        /// Gets or sets the path to the configuration file (for ConfigurationFile source type).
        /// </summary>
        public string ConfigPath { get; set; }

        /// <summary>
        /// Gets or sets the parsed SDK configuration (for ConfigurationFile source type).
        /// </summary>
        public SdkDefinition Configuration { get; set; }

        /// <summary>
        /// Gets or sets the adapter type (for CompiledType or Plugin source type).
        /// </summary>
        public Type AdapterType { get; set; }

        /// <summary>
        /// Gets or sets the path to the assembly containing the adapter type.
        /// </summary>
        public string AssemblyPath { get; set; }

        /// <summary>
        /// Gets or sets the HalAdapter attribute metadata (for CompiledType or Plugin source type).
        /// </summary>
        public HalAdapterAttribute Metadata { get; set; }

        /// <summary>
        /// Gets or sets the path to the native library required by this adapter.
        /// </summary>
        public string LibraryPath { get; set; }

        /// <summary>
        /// Gets or sets whether this adapter descriptor is valid and can be used.
        /// </summary>
        public bool IsValid { get; set; }

        /// <summary>
        /// Gets or sets the validation error message if IsValid is false.
        /// </summary>
        public string ValidationError { get; set; }

        /// <summary>
        /// Gets or sets the priority of this adapter (higher = preferred).
        /// </summary>
        public int Priority { get; set; }

        /// <summary>
        /// Gets or sets the discovery timestamp.
        /// </summary>
        public DateTime DiscoveredAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gets or sets additional metadata properties.
        /// </summary>
        public Dictionary<string, object> Properties { get; set; } = new Dictionary<string, object>();

        /// <summary>
        /// Gets or sets the list of capabilities supported by this adapter.
        /// </summary>
        public List<string> SupportedCapabilities { get; set; } = new List<string>();

        /// <summary>
        /// Gets the description from either metadata attribute or configuration.
        /// </summary>
        public string Description
        {
            get
            {
                if (Metadata != null && !string.IsNullOrEmpty(Metadata.Description))
                    return Metadata.Description;
                if (Configuration?.Sdk != null)
                    return $"{Configuration.Sdk.Name} v{Configuration.Sdk.Version}";
                return null;
            }
        }

        /// <summary>
        /// Gets the version from either metadata attribute or configuration.
        /// </summary>
        public string Version
        {
            get
            {
                if (Metadata != null && !string.IsNullOrEmpty(Metadata.Version))
                    return Metadata.Version;
                return Configuration?.Sdk?.Version;
            }
        }

        public override string ToString()
        {
            return $"{VendorName} ({SourceType}) - {(IsValid ? "Valid" : "Invalid: " + ValidationError)}";
        }
    }
}
