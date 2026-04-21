using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HAL.Configuration.Loader;
using HAL.Configuration.Models;
using HAL.Discovery.Models;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace HAL.Discovery.Providers
{
    /// <summary>
    /// Discovery provider that scans for JSON configuration files in the adapters folder.
    /// </summary>
    public class ConfigFileDiscoveryProvider : IDiscoveryProvider
    {
        private readonly ILogger<ConfigFileDiscoveryProvider> _logger;

        public DiscoveryMechanism Mechanism => DiscoveryMechanism.ConfigFileScanning;
        public DiscoveryOptions Options { get; set; }

        public ConfigFileDiscoveryProvider(ILogger<ConfigFileDiscoveryProvider> logger = null)
        {
            _logger = logger;
        }

        public Task<IEnumerable<AdapterDescriptor>> DiscoverAsync(CancellationToken cancellationToken = default)
        {
            var adapters = new List<AdapterDescriptor>();

            if (Options == null)
            {
                _logger?.LogWarning("Discovery options not set, using defaults");
                Options = new DiscoveryOptions();
            }

            var adaptersFolder = Options.AdaptersFolder;

            if (!Directory.Exists(adaptersFolder))
            {
                _logger?.LogInformation("Adapters folder does not exist: {Folder}", adaptersFolder);
                return Task.FromResult<IEnumerable<AdapterDescriptor>>(adapters);
            }

            _logger?.LogInformation("Scanning adapters folder: {Folder}", adaptersFolder);

            foreach (var pattern in Options.ConfigFilePatterns)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                try
                {
                    var files = Directory.GetFiles(adaptersFolder, pattern, SearchOption.AllDirectories);

                    foreach (var filePath in files)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            break;

                        var descriptor = TryLoadConfigFile(filePath);
                        if (descriptor != null)
                        {
                            if (Options.ValidateOnDiscovery)
                            {
                                descriptor.IsValid = Validate(descriptor);
                            }
                            else
                            {
                                descriptor.IsValid = true;
                            }
                            adapters.Add(descriptor);
                            _logger?.LogInformation("Discovered adapter from config: {Vendor} at {Path}",
                                descriptor.VendorName, filePath);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error scanning for pattern {Pattern} in {Folder}", pattern, adaptersFolder);
                }
            }

            return Task.FromResult<IEnumerable<AdapterDescriptor>>(adapters);
        }

        private AdapterDescriptor TryLoadConfigFile(string filePath)
        {
            try
            {
                var json = File.ReadAllText(filePath);
                var config = JsonConvert.DeserializeObject<SdkDefinition>(json);

                if (config?.Sdk == null)
                {
                    _logger?.LogWarning("Invalid config file (no sdk section): {Path}", filePath);
                    return null;
                }

                var vendorName = config.Sdk.Name;
                if (string.IsNullOrWhiteSpace(vendorName))
                {
                    // Try to infer from filename
                    var fileName = Path.GetFileNameWithoutExtension(filePath);
                    vendorName = fileName.Replace("-sdk", "").Replace(".adapter", "");
                }

                // Resolve native library path
                string libraryPath = null;
                if (!string.IsNullOrEmpty(config.Sdk.NativeLibraryPath))
                {
                    libraryPath = config.Sdk.NativeLibraryPath;
                    if (!Path.IsPathRooted(libraryPath))
                    {
                        var configDir = Path.GetDirectoryName(filePath);
                        libraryPath = Path.Combine(configDir, libraryPath);
                    }
                }
                else if (!string.IsNullOrEmpty(config.Sdk.NativeLibrary))
                {
                    // Look for the library in the same directory as the config
                    var configDir = Path.GetDirectoryName(filePath);
                    var possiblePath = Path.Combine(configDir, config.Sdk.NativeLibrary);
                    if (File.Exists(possiblePath))
                    {
                        libraryPath = possiblePath;
                    }
                }

                // Extract supported capabilities
                var capabilities = new List<string>();
                if (config.Capabilities != null)
                {
                    foreach (var cap in config.Capabilities)
                    {
                        if (cap.IsSupported)
                            capabilities.Add(cap.Id);
                    }
                }
                // Check legacy sections
                if (config.Users != null) capabilities.Add("attendance.users");
                if (config.Attendance != null) capabilities.Add("attendance.read");
                if (config.Doors != null) capabilities.Add("door.control");
                if (config.AccessControl != null) capabilities.Add("access.rules");
                if (config.Biometrics != null) capabilities.Add("biometric.enroll");
                if (config.Alarms != null) capabilities.Add("security.alarms");
                if (config.Device != null) capabilities.Add("device.info");

                return new AdapterDescriptor
                {
                    VendorName = vendorName,
                    DiscoveredBy = DiscoveryMechanism.ConfigFileScanning,
                    SourceType = AdapterSourceType.ConfigurationFile,
                    ConfigPath = filePath,
                    Configuration = config,
                    LibraryPath = libraryPath,
                    SupportedCapabilities = capabilities,
                    Priority = 0 // Config-based adapters have default priority
                };
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to load config file: {Path}", filePath);
                return new AdapterDescriptor
                {
                    VendorName = Path.GetFileNameWithoutExtension(filePath),
                    DiscoveredBy = DiscoveryMechanism.ConfigFileScanning,
                    SourceType = AdapterSourceType.ConfigurationFile,
                    ConfigPath = filePath,
                    IsValid = false,
                    ValidationError = ex.Message
                };
            }
        }

        public bool Validate(AdapterDescriptor descriptor)
        {
            if (descriptor == null)
                return false;

            if (string.IsNullOrWhiteSpace(descriptor.VendorName))
            {
                descriptor.ValidationError = "Vendor name is required";
                return false;
            }

            if (descriptor.Configuration == null)
            {
                descriptor.ValidationError = "Configuration is required for config-based adapters";
                return false;
            }

            if (descriptor.Configuration.Sdk == null)
            {
                descriptor.ValidationError = "SDK section is required in configuration";
                return false;
            }

            // Check if native library exists (if specified and not COM)
            if (!descriptor.Configuration.Sdk.IsCom &&
                !string.IsNullOrEmpty(descriptor.LibraryPath) &&
                !File.Exists(descriptor.LibraryPath))
            {
                descriptor.ValidationError = $"Native library not found: {descriptor.LibraryPath}";
                return false;
            }

            return true;
        }
    }
}
