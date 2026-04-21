using System;

namespace HAL.Discovery.Attributes
{
    /// <summary>
    /// Marks a class as a HAL adapter that can be auto-discovered.
    /// Apply this attribute to classes implementing IDeviceAdapter to enable
    /// automatic registration during adapter discovery.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class HalAdapterAttribute : Attribute
    {
        /// <summary>
        /// Gets the vendor name for this adapter.
        /// </summary>
        public string VendorName { get; }

        /// <summary>
        /// Gets or sets a description of the adapter.
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// Gets or sets the version of the adapter.
        /// </summary>
        public string Version { get; set; }

        /// <summary>
        /// Gets or sets the path to the native library required by this adapter.
        /// Can be relative to the assembly location or absolute.
        /// </summary>
        public string NativeLibraryPath { get; set; }

        /// <summary>
        /// Gets or sets the priority of this adapter.
        /// Higher priority adapters are preferred when multiple adapters
        /// support the same vendor. Default is 0.
        /// </summary>
        public int Priority { get; set; } = 0;

        /// <summary>
        /// Gets or sets whether this adapter requires a configuration file.
        /// </summary>
        public bool RequiresConfiguration { get; set; } = false;

        /// <summary>
        /// Gets or sets the default configuration file name.
        /// </summary>
        public string DefaultConfigFile { get; set; }

        /// <summary>
        /// Creates a new HalAdapterAttribute with the specified vendor name.
        /// </summary>
        /// <param name="vendorName">The vendor name for this adapter (e.g., "ZKTeco", "HikVision").</param>
        public HalAdapterAttribute(string vendorName)
        {
            if (string.IsNullOrWhiteSpace(vendorName))
                throw new ArgumentNullException(nameof(vendorName));

            VendorName = vendorName;
        }
    }
}
