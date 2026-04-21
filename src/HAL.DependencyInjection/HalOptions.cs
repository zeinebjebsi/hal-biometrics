using System;
using System.Collections.Generic;
using System.IO;

namespace HAL.DependencyInjection
{
    public class HalOptions
    {
        private readonly List<AdapterRegistration> _adapters = new List<AdapterRegistration>();

        public IReadOnlyList<AdapterRegistration> Adapters => _adapters;

        // Discovery Configuration
        public HalDiscoveryOptions Discovery { get; } = new HalDiscoveryOptions();

        // Enterprise Services Configuration
        public bool EnableEnterpriseServices { get; set; } = false;

        // Retry Policy Options
        public int RetryMaxAttempts { get; set; } = 3;
        public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

        // Cache Options
        public TimeSpan CacheDefaultTtl { get; set; } = TimeSpan.FromMinutes(5);

        // Directory Options
        public string AuditLogDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "HAL", "AuditLogs");
        public string BackupDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "HAL", "Backups");
        public string TemplateDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "HAL", "Templates");

        public HalOptions AddAdapter(string vendorName, string configPath, string libraryPath = null)
        {
            _adapters.Add(new AdapterRegistration
            {
                VendorName = vendorName,
                ConfigPath = configPath,
                LibraryPath = libraryPath,
                AdapterType = null
            });
            return this;
        }

        public HalOptions AddAdapter<TAdapter>(string vendorName, string libraryPath = null)
            where TAdapter : class
        {
            _adapters.Add(new AdapterRegistration
            {
                VendorName = vendorName,
                ConfigPath = null,
                LibraryPath = libraryPath,
                AdapterType = typeof(TAdapter)
            });
            return this;
        }

        /// <summary>
        /// Enables enterprise services (retry, health monitoring, caching, backup, etc.)
        /// </summary>
        public HalOptions WithEnterpriseServices()
        {
            EnableEnterpriseServices = true;
            return this;
        }

        /// <summary>
        /// Configures the retry policy.
        /// </summary>
        public HalOptions WithRetryPolicy(int maxAttempts, TimeSpan baseDelay)
        {
            RetryMaxAttempts = maxAttempts;
            RetryBaseDelay = baseDelay;
            return this;
        }

        /// <summary>
        /// Configures the cache TTL.
        /// </summary>
        public HalOptions WithCacheTtl(TimeSpan ttl)
        {
            CacheDefaultTtl = ttl;
            return this;
        }

        /// <summary>
        /// Configures storage directories for enterprise services.
        /// </summary>
        public HalOptions WithStorageDirectories(string auditLogDir = null, string backupDir = null, string templateDir = null)
        {
            if (!string.IsNullOrEmpty(auditLogDir))
                AuditLogDirectory = auditLogDir;
            if (!string.IsNullOrEmpty(backupDir))
                BackupDirectory = backupDir;
            if (!string.IsNullOrEmpty(templateDir))
                TemplateDirectory = templateDir;
            return this;
        }

        /// <summary>
        /// Enables auto-discovery of adapters.
        /// </summary>
        /// <param name="mechanisms">The discovery mechanisms to enable (default: All).</param>
        public HalOptions EnableAutoDiscovery(DiscoveryMechanisms mechanisms = DiscoveryMechanisms.All)
        {
            Discovery.EnabledMechanisms = mechanisms;
            Discovery.DiscoverOnStartup = true;
            return this;
        }

        /// <summary>
        /// Configures discovery options.
        /// </summary>
        public HalOptions WithDiscovery(Action<HalDiscoveryOptions> configure)
        {
            configure?.Invoke(Discovery);
            return this;
        }

        /// <summary>
        /// Sets the adapters folder for config file discovery.
        /// </summary>
        public HalOptions WithAdaptersFolder(string path)
        {
            Discovery.AdaptersFolder = path;
            return this;
        }

        /// <summary>
        /// Sets the plugins folder for plugin discovery.
        /// </summary>
        public HalOptions WithPluginsFolder(string path)
        {
            Discovery.PluginsFolder = path;
            return this;
        }

        /// <summary>
        /// Enables hot-reload for plugins.
        /// </summary>
        public HalOptions EnableHotReload()
        {
            Discovery.EnableHotReload = true;
            return this;
        }
    }

    public class AdapterRegistration
    {
        public string VendorName { get; set; }
        public string ConfigPath { get; set; }
        public string LibraryPath { get; set; }
        public Type AdapterType { get; set; }
    }

    /// <summary>
    /// Discovery mechanisms for adapter auto-discovery.
    /// </summary>
    [Flags]
    public enum DiscoveryMechanisms
    {
        None = 0,
        ConfigFileScanning = 1,
        AssemblyScanning = 2,
        PluginFolderLoading = 4,
        All = ConfigFileScanning | AssemblyScanning | PluginFolderLoading
    }

    /// <summary>
    /// Options for adapter auto-discovery.
    /// </summary>
    public class HalDiscoveryOptions
    {
        /// <summary>
        /// Gets or sets the folder to scan for adapter configuration files.
        /// </summary>
        public string AdaptersFolder { get; set; }

        /// <summary>
        /// Gets or sets the folder to scan for plugin DLLs.
        /// </summary>
        public string PluginsFolder { get; set; }

        /// <summary>
        /// Gets or sets the enabled discovery mechanisms.
        /// </summary>
        public DiscoveryMechanisms EnabledMechanisms { get; set; } = DiscoveryMechanisms.None;

        /// <summary>
        /// Gets or sets whether hot-reload is enabled for plugins.
        /// </summary>
        public bool EnableHotReload { get; set; } = false;

        /// <summary>
        /// Gets or sets the file patterns to match when scanning for configuration files.
        /// </summary>
        public string[] ConfigFilePatterns { get; set; } = { "*-sdk.json", "*.adapter.json" };

        /// <summary>
        /// Gets or sets whether to run discovery automatically on startup.
        /// </summary>
        public bool DiscoverOnStartup { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to validate adapters during discovery.
        /// </summary>
        public bool ValidateOnDiscovery { get; set; } = true;

        /// <summary>
        /// Gets whether any discovery mechanism is enabled.
        /// </summary>
        public bool IsEnabled => EnabledMechanisms != DiscoveryMechanisms.None;
    }
}
