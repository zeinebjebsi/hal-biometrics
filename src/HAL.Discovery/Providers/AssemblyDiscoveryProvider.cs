using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Discovery.Attributes;
using HAL.Discovery.Models;
using Microsoft.Extensions.Logging;

namespace HAL.Discovery.Providers
{
    /// <summary>
    /// Discovery provider that scans loaded assemblies for adapter types.
    /// Finds types with [HalAdapter] attribute or implementing IDeviceAdapter.
    /// </summary>
    public class AssemblyDiscoveryProvider : IDiscoveryProvider
    {
        private readonly ILogger<AssemblyDiscoveryProvider> _logger;

        public DiscoveryMechanism Mechanism => DiscoveryMechanism.AssemblyScanning;
        public DiscoveryOptions Options { get; set; }

        public AssemblyDiscoveryProvider(ILogger<AssemblyDiscoveryProvider> logger = null)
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

            if (!Options.ScanLoadedAssemblies)
            {
                _logger?.LogInformation("Assembly scanning is disabled");
                return Task.FromResult<IEnumerable<AdapterDescriptor>>(adapters);
            }

            _logger?.LogInformation("Scanning loaded assemblies for adapters");

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();

            foreach (var assembly in assemblies)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // Skip excluded assemblies
                if (Options.ShouldExcludeAssembly(assembly.GetName().Name))
                    continue;

                // Skip dynamic assemblies
                if (assembly.IsDynamic)
                    continue;

                try
                {
                    var discoveredFromAssembly = ScanAssembly(assembly, cancellationToken);
                    adapters.AddRange(discoveredFromAssembly);
                }
                catch (ReflectionTypeLoadException ex)
                {
                    _logger?.LogWarning("Could not load all types from assembly {Assembly}: {Message}",
                        assembly.GetName().Name, ex.Message);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error scanning assembly: {Assembly}", assembly.GetName().Name);
                }
            }

            return Task.FromResult<IEnumerable<AdapterDescriptor>>(adapters);
        }

        /// <summary>
        /// Scans a specific assembly for adapter types.
        /// </summary>
        public IEnumerable<AdapterDescriptor> ScanAssembly(Assembly assembly, CancellationToken cancellationToken = default)
        {
            var adapters = new List<AdapterDescriptor>();

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                // Get whatever types we can
                types = ex.Types.Where(t => t != null).ToArray();
            }

            foreach (var type in types)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // Skip abstract types and interfaces
                if (type.IsAbstract || type.IsInterface)
                    continue;

                var descriptor = TryCreateDescriptor(type, assembly);
                if (descriptor != null)
                {
                    if (Options?.ValidateOnDiscovery == true)
                    {
                        descriptor.IsValid = Validate(descriptor);
                    }
                    else
                    {
                        descriptor.IsValid = true;
                    }
                    adapters.Add(descriptor);
                    _logger?.LogInformation("Discovered adapter type: {Type} for vendor {Vendor}",
                        type.FullName, descriptor.VendorName);
                }
            }

            return adapters;
        }

        private AdapterDescriptor TryCreateDescriptor(Type type, Assembly assembly)
        {
            // Check for HalAdapter attribute
            var attribute = type.GetCustomAttribute<HalAdapterAttribute>();

            if (attribute != null)
            {
                return CreateDescriptorFromAttribute(type, assembly, attribute);
            }

            // Check if type implements IDeviceAdapter
            if (typeof(IDeviceAdapter).IsAssignableFrom(type))
            {
                return CreateDescriptorFromInterface(type, assembly);
            }

            return null;
        }

        private AdapterDescriptor CreateDescriptorFromAttribute(Type type, Assembly assembly, HalAdapterAttribute attribute)
        {
            string libraryPath = null;
            if (!string.IsNullOrEmpty(attribute.NativeLibraryPath))
            {
                libraryPath = attribute.NativeLibraryPath;
                if (!System.IO.Path.IsPathRooted(libraryPath))
                {
                    var assemblyDir = System.IO.Path.GetDirectoryName(assembly.Location);
                    libraryPath = System.IO.Path.Combine(assemblyDir, libraryPath);
                }
            }

            return new AdapterDescriptor
            {
                VendorName = attribute.VendorName,
                DiscoveredBy = DiscoveryMechanism.AssemblyScanning,
                SourceType = AdapterSourceType.CompiledType,
                AdapterType = type,
                AssemblyPath = assembly.Location,
                Metadata = attribute,
                LibraryPath = libraryPath,
                Priority = attribute.Priority
            };
        }

        private AdapterDescriptor CreateDescriptorFromInterface(Type type, Assembly assembly)
        {
            // Infer vendor name from type name
            var vendorName = InferVendorName(type.Name);

            return new AdapterDescriptor
            {
                VendorName = vendorName,
                DiscoveredBy = DiscoveryMechanism.AssemblyScanning,
                SourceType = AdapterSourceType.CompiledType,
                AdapterType = type,
                AssemblyPath = assembly.Location,
                Priority = -10 // Lower priority for adapters without explicit attribute
            };
        }

        /// <summary>
        /// Infers the vendor name from the type name.
        /// </summary>
        private string InferVendorName(string typeName)
        {
            // Remove common suffixes
            var suffixes = new[] { "Adapter", "DeviceAdapter", "Device", "Driver" };

            foreach (var suffix in suffixes)
            {
                if (typeName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return typeName.Substring(0, typeName.Length - suffix.Length);
                }
            }

            return typeName;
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

            if (descriptor.AdapterType == null)
            {
                descriptor.ValidationError = "Adapter type is required for compiled adapters";
                return false;
            }

            // Check if type is instantiable
            if (descriptor.AdapterType.IsAbstract || descriptor.AdapterType.IsInterface)
            {
                descriptor.ValidationError = "Adapter type must be a concrete class";
                return false;
            }

            // Check if type has a parameterless constructor or an appropriate constructor
            var constructors = descriptor.AdapterType.GetConstructors();
            if (constructors.Length == 0)
            {
                descriptor.ValidationError = "Adapter type must have at least one public constructor";
                return false;
            }

            // Check if native library exists (if specified)
            if (!string.IsNullOrEmpty(descriptor.LibraryPath) &&
                !System.IO.File.Exists(descriptor.LibraryPath))
            {
                descriptor.ValidationError = $"Native library not found: {descriptor.LibraryPath}";
                return false;
            }

            return true;
        }
    }
}
