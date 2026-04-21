using System;
using System.IO;
using HAL.Discovery.Models;

namespace HAL.Discovery
{
    /// <summary>
    /// Configuration options for adapter discovery.
    /// </summary>
    public class DiscoveryOptions
    {
        private string _adaptersFolder;
        private string _pluginsFolder;

        /// <summary>
        /// Gets or sets the folder to scan for adapter configuration files.
        /// Defaults to "{BaseDirectory}/adapters".
        /// </summary>
        public string AdaptersFolder
        {
            get => _adaptersFolder ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "adapters");
            set => _adaptersFolder = value;
        }

        /// <summary>
        /// Gets or sets the folder to scan for plugin DLLs.
        /// Defaults to "{BaseDirectory}/plugins".
        /// </summary>
        public string PluginsFolder
        {
            get => _pluginsFolder ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");
            set => _pluginsFolder = value;
        }

        /// <summary>
        /// Gets or sets the enabled discovery mechanisms.
        /// Defaults to All (config files, assemblies, and plugins).
        /// </summary>
        public DiscoveryMechanism EnabledMechanisms { get; set; } = DiscoveryMechanism.All;

        /// <summary>
        /// Gets or sets whether hot-reload is enabled for plugins.
        /// When enabled, changes to plugin DLLs will trigger re-discovery.
        /// </summary>
        public bool EnableHotReload { get; set; } = false;

        /// <summary>
        /// Gets or sets the file patterns to match when scanning for configuration files.
        /// Defaults to "*-sdk.json" and "*.adapter.json".
        /// </summary>
        public string[] ConfigFilePatterns { get; set; } = { "*-sdk.json", "*.adapter.json" };

        /// <summary>
        /// Gets or sets whether to run discovery automatically on startup.
        /// </summary>
        public bool DiscoverOnStartup { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to validate adapters during discovery.
        /// When enabled, adapters with invalid configurations will be marked as invalid.
        /// </summary>
        public bool ValidateOnDiscovery { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to scan assemblies that are already loaded.
        /// </summary>
        public bool ScanLoadedAssemblies { get; set; } = true;

        /// <summary>
        /// Gets or sets the assembly name prefixes to exclude from scanning.
        /// Defaults to common framework assemblies.
        /// </summary>
        public string[] ExcludedAssemblyPrefixes { get; set; } =
        {
            "System",
            "Microsoft",
            "mscorlib",
            "netstandard",
            "Newtonsoft",
            "NuGet"
        };

        /// <summary>
        /// Gets or sets the timeout for plugin loading operations in milliseconds.
        /// </summary>
        public int PluginLoadTimeoutMs { get; set; } = 30000;

        /// <summary>
        /// Gets or sets whether to log detailed discovery information.
        /// </summary>
        public bool VerboseLogging { get; set; } = false;

        /// <summary>
        /// Checks if a specific mechanism is enabled.
        /// </summary>
        public bool IsMechanismEnabled(DiscoveryMechanism mechanism)
        {
            return (EnabledMechanisms & mechanism) == mechanism;
        }

        /// <summary>
        /// Checks if an assembly should be excluded from scanning.
        /// </summary>
        public bool ShouldExcludeAssembly(string assemblyName)
        {
            if (string.IsNullOrEmpty(assemblyName))
                return true;

            foreach (var prefix in ExcludedAssemblyPrefixes)
            {
                if (assemblyName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Creates a copy of these options.
        /// </summary>
        public DiscoveryOptions Clone()
        {
            return new DiscoveryOptions
            {
                _adaptersFolder = _adaptersFolder,
                _pluginsFolder = _pluginsFolder,
                EnabledMechanisms = EnabledMechanisms,
                EnableHotReload = EnableHotReload,
                ConfigFilePatterns = (string[])ConfigFilePatterns.Clone(),
                DiscoverOnStartup = DiscoverOnStartup,
                ValidateOnDiscovery = ValidateOnDiscovery,
                ScanLoadedAssemblies = ScanLoadedAssemblies,
                ExcludedAssemblyPrefixes = (string[])ExcludedAssemblyPrefixes.Clone(),
                PluginLoadTimeoutMs = PluginLoadTimeoutMs,
                VerboseLogging = VerboseLogging
            };
        }
    }
}
