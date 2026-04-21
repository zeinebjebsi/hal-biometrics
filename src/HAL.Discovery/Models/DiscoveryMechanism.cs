using System;

namespace HAL.Discovery.Models
{
    /// <summary>
    /// Specifies the mechanisms used for adapter discovery.
    /// Can be combined using bitwise operations.
    /// </summary>
    [Flags]
    public enum DiscoveryMechanism
    {
        /// <summary>
        /// No discovery mechanism enabled.
        /// </summary>
        None = 0,

        /// <summary>
        /// Scan the adapters folder for JSON configuration files
        /// matching patterns like "*-sdk.json" or "*.adapter.json".
        /// </summary>
        ConfigFileScanning = 1,

        /// <summary>
        /// Scan loaded assemblies for types with [HalAdapter] attribute
        /// or implementing IDeviceAdapter interface.
        /// </summary>
        AssemblyScanning = 2,

        /// <summary>
        /// Load adapter DLLs from the plugins folder with optional
        /// hot-reload support via FileSystemWatcher.
        /// </summary>
        PluginFolderLoading = 4,

        /// <summary>
        /// Enable all discovery mechanisms.
        /// </summary>
        All = ConfigFileScanning | AssemblyScanning | PluginFolderLoading
    }
}
