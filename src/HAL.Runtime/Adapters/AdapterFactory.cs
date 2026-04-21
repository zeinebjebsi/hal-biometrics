using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HAL.Configuration.Loader;
using HAL.Configuration.Models;
using HAL.Contracts;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Adapters
{
    public class AdapterFactory : IDisposable
    {
        private readonly Dictionary<string, SdkDefinition> _configurations;
        private readonly Dictionary<string, string> _libraryPaths;
        private readonly Dictionary<string, Type> _adapterTypes;
        private readonly IConfigurationLoader _configLoader;
        private readonly ILoggerFactory _loggerFactory;
        private bool _disposed;

        public AdapterFactory(ILoggerFactory loggerFactory = null)
        {
            _configurations = new Dictionary<string, SdkDefinition>(StringComparer.OrdinalIgnoreCase);
            _libraryPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _adapterTypes = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
            _configLoader = new JsonConfigurationLoader();
            _loggerFactory = loggerFactory;
        }

        public void RegisterAdapter(string vendorName, string configPath, string libraryPath = null)
        {
            if (string.IsNullOrEmpty(vendorName))
                throw new ArgumentNullException(nameof(vendorName));

            if (string.IsNullOrEmpty(configPath))
                throw new ArgumentNullException(nameof(configPath));

            var config = _configLoader.Load(configPath);

            if (!_configLoader.ValidateConfiguration(config, out var errors))
            {
                throw new InvalidOperationException(
                    $"Invalid configuration for {vendorName}: {string.Join(", ", errors)}");
            }

            _configurations[vendorName] = config;

            if (!string.IsNullOrEmpty(libraryPath))
            {
                _libraryPaths[vendorName] = libraryPath;
            }
        }

        public void RegisterAdapter(string vendorName, SdkDefinition config, string libraryPath = null)
        {
            if (string.IsNullOrEmpty(vendorName))
                throw new ArgumentNullException(nameof(vendorName));

            if (config == null)
                throw new ArgumentNullException(nameof(config));

            _configurations[vendorName] = config;

            if (!string.IsNullOrEmpty(libraryPath))
            {
                _libraryPaths[vendorName] = libraryPath;
            }
        }

        /// <summary>
        /// Registers a type-based adapter for automatic instantiation.
        /// Used by adapter discovery for compiled adapter types.
        /// </summary>
        /// <param name="vendorName">The vendor name for this adapter.</param>
        /// <param name="adapterType">The adapter type (must implement IDeviceAdapter).</param>
        /// <param name="libraryPath">Optional path to native library.</param>
        public void RegisterAdapterType(string vendorName, Type adapterType, string libraryPath = null)
        {
            if (string.IsNullOrEmpty(vendorName))
                throw new ArgumentNullException(nameof(vendorName));

            if (adapterType == null)
                throw new ArgumentNullException(nameof(adapterType));

            if (!typeof(IDeviceAdapter).IsAssignableFrom(adapterType))
                throw new ArgumentException($"Type {adapterType.Name} must implement IDeviceAdapter", nameof(adapterType));

            _adapterTypes[vendorName] = adapterType;

            if (!string.IsNullOrEmpty(libraryPath))
            {
                _libraryPaths[vendorName] = libraryPath;
            }
        }

        /// <summary>
        /// Registers a type-based adapter for automatic instantiation.
        /// </summary>
        public void RegisterAdapterType<TAdapter>(string vendorName, string libraryPath = null)
            where TAdapter : IDeviceAdapter
        {
            RegisterAdapterType(vendorName, typeof(TAdapter), libraryPath);
        }

        public IAdapter CreateAdapter(string vendorName)
        {
            // First check for type-based adapters
            if (_adapterTypes.TryGetValue(vendorName, out var adapterType))
            {
                return CreateTypedAdapter(vendorName, adapterType);
            }

            // Fall back to config-based adapters
            if (!_configurations.TryGetValue(vendorName, out var config))
            {
                throw new InvalidOperationException($"No adapter registered for vendor: {vendorName}");
            }

            var logger = _loggerFactory?.CreateLogger($"HAL.Adapter.{vendorName}");
            var adapter = new DynamicAdapter(config, logger);

            var libraryPath = _libraryPaths.ContainsKey(vendorName)
                ? _libraryPaths[vendorName]
                : null;

            adapter.Initialize(libraryPath);

            return adapter;
        }

        private object CreateTypedAdapterInstance(Type adapterType)
        {
            var logger = _loggerFactory?.CreateLogger(adapterType);

            // Try to find a constructor that accepts ILogger
            var loggerConstructor = adapterType.GetConstructor(new[] { typeof(ILogger) });
            if (loggerConstructor != null)
            {
                return loggerConstructor.Invoke(new object[] { logger });
            }

            // Try ILoggerFactory
            var loggerFactoryConstructor = adapterType.GetConstructor(new[] { typeof(ILoggerFactory) });
            if (loggerFactoryConstructor != null)
            {
                return loggerFactoryConstructor.Invoke(new object[] { _loggerFactory });
            }

            // Try parameterless constructor
            var defaultConstructor = adapterType.GetConstructor(Type.EmptyTypes);
            if (defaultConstructor != null)
            {
                return defaultConstructor.Invoke(null);
            }

            // Try any public constructor and pass nulls
            var constructors = adapterType.GetConstructors();
            if (constructors.Length > 0)
            {
                var ctor = constructors[0];
                var parameters = ctor.GetParameters();
                var args = new object[parameters.Length];
                return ctor.Invoke(args);
            }

            throw new InvalidOperationException(
                $"Cannot create adapter {adapterType.Name}: no suitable constructor found");
        }

        private IAdapter CreateTypedAdapter(string vendorName, Type adapterType)
        {
            var instance = CreateTypedAdapterInstance(adapterType);

            // If it implements IAdapter, return directly
            if (instance is IAdapter adapter)
            {
                return adapter;
            }

            // If it only implements IDeviceAdapter, wrap it
            if (instance is IDeviceAdapter deviceAdapter)
            {
                // Return the device adapter - callers should use CreateDeviceAdapter for pure IDeviceAdapter types
                throw new InvalidOperationException(
                    $"Adapter {adapterType.Name} only implements IDeviceAdapter. Use CreateDeviceAdapter instead.");
            }

            throw new InvalidOperationException(
                $"Adapter {adapterType.Name} does not implement IAdapter or IDeviceAdapter");
        }

        /// <summary>
        /// Creates an IDeviceAdapter for the specified vendor.
        /// This supports both type-based and config-based adapters.
        /// </summary>
        public IDeviceAdapter CreateDeviceAdapter(string vendorName)
        {
            // First check for type-based adapters
            if (_adapterTypes.TryGetValue(vendorName, out var adapterType))
            {
                var instance = CreateTypedAdapterInstance(adapterType);

                if (instance is IDeviceAdapter deviceAdapter)
                {
                    return deviceAdapter;
                }

                throw new InvalidOperationException(
                    $"Adapter {adapterType.Name} does not implement IDeviceAdapter");
            }

            // Fall back to config-based adapters (DynamicAdapter implements IDeviceAdapter)
            if (!_configurations.TryGetValue(vendorName, out var config))
            {
                throw new InvalidOperationException($"No adapter registered for vendor: {vendorName}");
            }

            var logger = _loggerFactory?.CreateLogger($"HAL.Adapter.{vendorName}");
            var adapter = new DynamicAdapter(config, logger);

            var libraryPath = _libraryPaths.ContainsKey(vendorName)
                ? _libraryPaths[vendorName]
                : null;

            adapter.Initialize(libraryPath);

            return adapter;
        }

        public TAdapter CreateAdapter<TAdapter>(string vendorName) where TAdapter : class, IAdapter
        {
            return CreateAdapter(vendorName) as TAdapter;
        }

        /// <summary>
        /// Creates a strongly-typed IDeviceAdapter for the specified vendor.
        /// </summary>
        public TAdapter CreateDeviceAdapter<TAdapter>(string vendorName) where TAdapter : class, IDeviceAdapter
        {
            return CreateDeviceAdapter(vendorName) as TAdapter;
        }

        public bool IsVendorRegistered(string vendorName)
        {
            return _configurations.ContainsKey(vendorName) || _adapterTypes.ContainsKey(vendorName);
        }

        public IEnumerable<string> GetRegisteredVendors()
        {
            var vendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in _configurations.Keys)
                vendors.Add(key);
            foreach (var key in _adapterTypes.Keys)
                vendors.Add(key);
            return vendors;
        }

        public SdkDefinition GetConfiguration(string vendorName)
        {
            return _configurations.TryGetValue(vendorName, out var config) ? config : null;
        }

        /// <summary>
        /// Gets the adapter type for a vendor (if registered as type-based).
        /// </summary>
        public Type GetAdapterType(string vendorName)
        {
            return _adapterTypes.TryGetValue(vendorName, out var type) ? type : null;
        }

        /// <summary>
        /// Checks if a vendor is registered as a type-based adapter.
        /// </summary>
        public bool IsTypedAdapter(string vendorName)
        {
            return _adapterTypes.ContainsKey(vendorName);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _configurations.Clear();
            _libraryPaths.Clear();
            _adapterTypes.Clear();
            _disposed = true;
        }
    }
}
