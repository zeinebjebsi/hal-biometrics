using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Core.Enums;
using HAL.Core.Events;
using HAL.Core.Interfaces;
using HAL.Kernel.Capabilities;
using HAL.Runtime.Adapters;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Connection
{
    /// <summary>
    /// Manages device connections and provides both legacy IAdapter and new IDeviceAdapter access.
    /// Implements IDeviceRegistry for capability-based device management.
    /// </summary>
    public class ConnectionManager : IDeviceRegistry, IDisposable
    {
        private readonly AdapterFactory _adapterFactory;
        private readonly IAdapterSelector _adapterSelector;
        private readonly ConcurrentDictionary<string, IAdapter> _connectedDevices;
        private readonly ConcurrentDictionary<string, IDeviceAdapter> _pureDeviceAdapters;
        private readonly ILogger _logger;
        private bool _disposed;

        public event EventHandler<ConnectionEvent> OnConnectionChanged;

        public ConnectionManager(AdapterFactory adapterFactory, ILogger<ConnectionManager> logger = null)
            : this(adapterFactory, null, logger)
        {
        }

        public ConnectionManager(AdapterFactory adapterFactory, IAdapterSelector adapterSelector, ILogger<ConnectionManager> logger = null)
        {
            _adapterFactory = adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));
            _adapterSelector = adapterSelector;
            _connectedDevices = new ConcurrentDictionary<string, IAdapter>();
            _pureDeviceAdapters = new ConcurrentDictionary<string, IDeviceAdapter>();
            _logger = logger;
        }

        /// <summary>
        /// Gets connected devices as IAdapter (legacy API).
        /// </summary>
        public IReadOnlyDictionary<string, IAdapter> ConnectedAdapters =>
            new Dictionary<string, IAdapter>(_connectedDevices);

        /// <summary>
        /// Gets connected devices as IAdapter (backward compatible alias).
        /// </summary>
        public IReadOnlyDictionary<string, IAdapter> ConnectedDevices =>
            new Dictionary<string, IAdapter>(_connectedDevices);

        /// <summary>
        /// Gets connected devices as IDeviceAdapter (IDeviceRegistry implementation).
        /// Includes both IAdapter implementations that also implement IDeviceAdapter,
        /// and pure IDeviceAdapter instances.
        /// </summary>
        IReadOnlyDictionary<string, IDeviceAdapter> IDeviceRegistry.ConnectedDevices
        {
            get
            {
                var result = new Dictionary<string, IDeviceAdapter>();

                // Add IAdapter instances that also implement IDeviceAdapter
                foreach (var kvp in _connectedDevices)
                {
                    if (kvp.Value is IDeviceAdapter da)
                    {
                        result[kvp.Key] = da;
                    }
                }

                // Add pure IDeviceAdapter instances
                foreach (var kvp in _pureDeviceAdapters)
                {
                    result[kvp.Key] = kvp.Value;
                }

                return result;
            }
        }

        #region Legacy IAdapter API

        public Task<HAL.Core.Results.OperationResult<IAdapter>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            CancellationToken ct = default)
        {
            return ConnectAsync(ipAddress, port, vendorName, null, ct);
        }

        public Task<HAL.Core.Results.OperationResult<IAdapter>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct = default)
        {
            return ConnectAdapterAsync(ipAddress, port, vendorName, options, ct);
        }

        public async Task<HAL.Core.Results.OperationResult<IAdapter>> ConnectAdapterAsync(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct = default)
        {
            try
            {
                // Use adapter selector to determine the actual vendor name
                var actualVendorName = vendorName;
                if (_adapterSelector != null)
                {
                    var selectorOptions = options != null 
                        ? new Dictionary<string, object>(options) 
                        : new Dictionary<string, object>();
                    actualVendorName = _adapterSelector.SelectVendor(vendorName, selectorOptions);
                    _logger?.LogInformation("[ConnectionManager] AdapterSelector: {RequestedVendor} -> {ActualVendor}", vendorName, actualVendorName);
                }
                
                if (!_adapterFactory.IsVendorRegistered(actualVendorName))
                {
                    return HAL.Core.Results.OperationResult<IAdapter>.Fail($"Vendor not registered: {actualVendorName}");
                }

                var adapter = _adapterFactory.CreateAdapter(actualVendorName);
                var result = await adapter.ConnectAsync(ipAddress, port, options, ct);

                if (result.Success)
                {
                    var deviceId = GenerateDeviceId(vendorName, ipAddress, port);
                    _connectedDevices[deviceId] = adapter;

                    if (adapter is DynamicAdapter dynamicAdapter)
                    {
                        dynamicAdapter.OnConnection += (s, e) => OnConnectionChanged?.Invoke(s, e);
                    }

                    _logger?.LogInformation("Connected to {Vendor} device at {IP}:{Port}",
                        vendorName, ipAddress, port);

                    return HAL.Core.Results.OperationResult<IAdapter>.Ok(adapter);
                }

                adapter.Dispose();
                return HAL.Core.Results.OperationResult<IAdapter>.Fail(result.ErrorMessage);
            }
            catch (OperationCanceledException)
            {
                return HAL.Core.Results.OperationResult<IAdapter>.Fail(
                    $"Connection timed out/cancelled for {vendorName} at {ipAddress}:{port}",
                    "CONNECT_TIMEOUT");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to connect to {Vendor} device at {IP}:{Port}",
                    vendorName, ipAddress, port);
                return HAL.Core.Results.OperationResult<IAdapter>.Fail(ex);
            }
        }

        #endregion

        #region IDeviceRegistry Implementation

        /// <summary>
        /// Connects to a device and registers it in the registry (IDeviceRegistry implementation).
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<IDeviceAdapter>> IDeviceRegistry.ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct)
        {
            try
            {
                IDeviceAdapter deviceAdapter;
                
                // Use adapter selector to determine the actual vendor name
                var actualVendorName = vendorName;
                if (_adapterSelector != null)
                {
                    var selectorOptions = options != null 
                        ? new Dictionary<string, object>(options) 
                        : new Dictionary<string, object>();
                    actualVendorName = _adapterSelector.SelectVendor(vendorName, selectorOptions);
                    _logger?.LogInformation("[ConnectionManager] AdapterSelector: {RequestedVendor} -> {ActualVendor}", vendorName, actualVendorName);
                }
                
                if (!_adapterFactory.IsVendorRegistered(actualVendorName))
                {
                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail($"Vendor not registered: {actualVendorName}");
                }
                else if (_adapterFactory.IsTypedAdapter(actualVendorName))
                {
                    deviceAdapter = _adapterFactory.CreateDeviceAdapter(actualVendorName);
                }
                else
                {
                    var adapter = _adapterFactory.CreateAdapter(actualVendorName);
                    if (adapter is IDeviceAdapter da)
                    {
                        deviceAdapter = da;
                    }
                    else
                    {
                        return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(
                            $"Adapter for vendor {actualVendorName} does not implement IDeviceAdapter");
                    }
                }
                
                _logger?.LogInformation("[ConnectionManager] Created adapter {AdapterType} for vendor {Vendor}", deviceAdapter.GetType().Name, actualVendorName);

                var result = await deviceAdapter.ConnectAsync(ipAddress, port, options, ct);

                if (result.Success)
                {
                    var deviceId = GenerateDeviceId(vendorName, ipAddress, port);

                    // Store as IAdapter for backward compatibility if possible
                    if (deviceAdapter is IAdapter adapter)
                    {
                        _connectedDevices[deviceId] = adapter;

                        if (adapter is DynamicAdapter dynamicAdapter)
                        {
                            dynamicAdapter.OnConnection += (s, e) => OnConnectionChanged?.Invoke(s, e);
                        }
                    }
                    else
                    {
                        // Store pure IDeviceAdapter in separate dictionary
                        _pureDeviceAdapters[deviceId] = deviceAdapter;
                    }

                    _logger?.LogInformation("Connected to {Vendor} device at {IP}:{Port} via IDeviceRegistry",
                        vendorName, ipAddress, port);

                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Ok(deviceAdapter);
                }

                deviceAdapter.Dispose();
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(result.ErrorMessage);
            }
            catch (OperationCanceledException)
            {
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(
                    $"Connection timed out/cancelled for {vendorName} at {ipAddress}:{port}",
                    "CONNECT_TIMEOUT");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to connect to {Vendor} device at {IP}:{Port}",
                    vendorName, ipAddress, port);
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(ex);
            }
        }

        /// <summary>
        /// Connects to a device via serial port (IDeviceRegistry implementation).
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<IDeviceAdapter>> IDeviceRegistry.ConnectSerialAsync(
            string serialPort,
            int baudRate,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct)
        {
            try
            {
                if (!_adapterFactory.IsVendorRegistered(vendorName))
                {
                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail($"Vendor not registered: {vendorName}");
                }

                IDeviceAdapter deviceAdapter;
                if (_adapterFactory.IsTypedAdapter(vendorName))
                {
                    deviceAdapter = _adapterFactory.CreateDeviceAdapter(vendorName);
                }
                else
                {
                    var adapter = _adapterFactory.CreateAdapter(vendorName);
                    if (adapter is IDeviceAdapter da)
                    {
                        deviceAdapter = da;
                    }
                    else
                    {
                        return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(
                            $"Adapter for vendor {vendorName} does not implement IDeviceAdapter");
                    }
                }

                // Build connection options with serial parameters
                var serialOptions = options != null
                    ? new Dictionary<string, object>(options)
                    : new Dictionary<string, object>();
                serialOptions["connectionType"] = "serial";
                serialOptions["serialPort"] = serialPort;
                serialOptions["baudRate"] = baudRate;

                var result = await deviceAdapter.ConnectAsync(serialPort, baudRate, serialOptions, ct);

                if (result.Success)
                {
                    var deviceId = GenerateSerialDeviceId(vendorName, serialPort);

                    if (deviceAdapter is IAdapter adapter)
                    {
                        _connectedDevices[deviceId] = adapter;

                        if (adapter is DynamicAdapter dynamicAdapter)
                        {
                            dynamicAdapter.OnConnection += (s, e) => OnConnectionChanged?.Invoke(s, e);
                        }
                    }
                    else
                    {
                        _pureDeviceAdapters[deviceId] = deviceAdapter;
                    }

                    _logger?.LogInformation("Connected to {Vendor} device via serial {Port}@{BaudRate}",
                        vendorName, serialPort, baudRate);

                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Ok(deviceAdapter);
                }

                deviceAdapter.Dispose();
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(result.ErrorMessage);
            }
            catch (OperationCanceledException)
            {
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(
                    $"Serial connection timed out/cancelled for {vendorName} on {serialPort}",
                    "CONNECT_TIMEOUT");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to connect to {Vendor} device via serial {Port}",
                    vendorName, serialPort);
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(ex);
            }
        }

        /// <summary>
        /// Connects to a device via URI (IDeviceRegistry implementation).
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<IDeviceAdapter>> IDeviceRegistry.ConnectUriAsync(
            string connectionUri,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct)
        {
            try
            {
                if (!_adapterFactory.IsVendorRegistered(vendorName))
                {
                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail($"Vendor not registered: {vendorName}");
                }

                IDeviceAdapter deviceAdapter;
                if (_adapterFactory.IsTypedAdapter(vendorName))
                {
                    deviceAdapter = _adapterFactory.CreateDeviceAdapter(vendorName);
                }
                else
                {
                    var adapter = _adapterFactory.CreateAdapter(vendorName);
                    if (adapter is IDeviceAdapter da)
                    {
                        deviceAdapter = da;
                    }
                    else
                    {
                        return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(
                            $"Adapter for vendor {vendorName} does not implement IDeviceAdapter");
                    }
                }

                // Build connection options with URI
                var uriOptions = options != null
                    ? new Dictionary<string, object>(options)
                    : new Dictionary<string, object>();
                uriOptions["connectionType"] = "uri";
                uriOptions["connectionUri"] = connectionUri;

                // Parse URI to extract host/port for compatibility with existing ConnectAsync
                Uri uri;
                if (Uri.TryCreate(connectionUri, UriKind.Absolute, out uri))
                {
                    var result = await deviceAdapter.ConnectAsync(uri.Host, uri.Port > 0 ? uri.Port : 80, uriOptions, ct);

                    if (result.Success)
                    {
                        var deviceId = GenerateUriDeviceId(vendorName, connectionUri);

                        if (deviceAdapter is IAdapter adapter)
                        {
                            _connectedDevices[deviceId] = adapter;

                            if (adapter is DynamicAdapter dynamicAdapter)
                            {
                                dynamicAdapter.OnConnection += (s, e) => OnConnectionChanged?.Invoke(s, e);
                            }
                        }
                        else
                        {
                            _pureDeviceAdapters[deviceId] = deviceAdapter;
                        }

                        _logger?.LogInformation("Connected to {Vendor} device via URI {Uri}",
                            vendorName, connectionUri);

                        return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Ok(deviceAdapter);
                    }

                    deviceAdapter.Dispose();
                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(result.ErrorMessage);
                }
                else
                {
                    deviceAdapter.Dispose();
                    return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail($"Invalid connection URI: {connectionUri}");
                }
            }
            catch (OperationCanceledException)
            {
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(
                    $"URI connection timed out/cancelled for {vendorName} on {connectionUri}",
                    "CONNECT_TIMEOUT");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to connect to {Vendor} device via URI {Uri}",
                    vendorName, connectionUri);
                return HAL.Kernel.Results.OperationResult<IDeviceAdapter>.Fail(ex);
            }
        }

        /// <summary>
        /// Disconnects a device by ID (IDeviceRegistry implementation).
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult> IDeviceRegistry.DisconnectAsync(string deviceId, CancellationToken ct)
        {
            var result = await DisconnectAsync(deviceId, ct);
            return result.Success
                ? HAL.Kernel.Results.OperationResult.Ok()
                : HAL.Kernel.Results.OperationResult.Fail(result.ErrorMessage);
        }

        /// <summary>
        /// Gets a device by ID as IDeviceAdapter (IDeviceRegistry implementation).
        /// Checks both legacy IAdapter dictionary and pure IDeviceAdapter dictionary.
        /// </summary>
        IDeviceAdapter IDeviceRegistry.GetDevice(string deviceId)
        {
            // First check legacy adapters
            if (_connectedDevices.TryGetValue(deviceId, out var adapter) && adapter is IDeviceAdapter da)
            {
                return da;
            }

            // Then check pure IDeviceAdapter dictionary
            if (_pureDeviceAdapters.TryGetValue(deviceId, out var pureAdapter))
            {
                return pureAdapter;
            }

            return null;
        }

        /// <summary>
        /// Gets a device by ID as a specific IDeviceAdapter type (IDeviceRegistry implementation).
        /// Checks both legacy IAdapter dictionary and pure IDeviceAdapter dictionary.
        /// </summary>
        TDevice IDeviceRegistry.GetDevice<TDevice>(string deviceId)
        {
            // First check legacy adapters
            if (_connectedDevices.TryGetValue(deviceId, out var adapter) && adapter is TDevice typedAdapter)
            {
                return typedAdapter;
            }

            // Then check pure IDeviceAdapter dictionary
            if (_pureDeviceAdapters.TryGetValue(deviceId, out var pureAdapter) && pureAdapter is TDevice typedPureAdapter)
            {
                return typedPureAdapter;
            }

            return null;
        }

        /// <summary>
        /// Gets all devices that support a specific capability.
        /// Includes both legacy IAdapter and pure IDeviceAdapter instances.
        /// </summary>
        public IEnumerable<IDeviceAdapter> GetDevicesByCapability(string capabilityId)
        {
            // From legacy adapters that implement IDeviceAdapter
            var fromLegacy = _connectedDevices.Values
                .OfType<IDeviceAdapter>()
                .Where(d => d.HasCapability(capabilityId));

            // From pure IDeviceAdapter instances
            var fromPure = _pureDeviceAdapters.Values
                .Where(d => d.HasCapability(capabilityId));

            return fromLegacy.Concat(fromPure);
        }

        /// <summary>
        /// Gets the list of supported vendor names from the adapter factory.
        /// Filters internal adapter names (e.g., HikvisionWeb, HikvisionNative) to show public vendor names (e.g., Hikvision).
        /// </summary>
        public IEnumerable<string> GetSupportedVendors()
        {
            var vendors = _adapterFactory.GetRegisteredVendors().ToList();
            var result = new List<string>();

            // Track if we have Hikvision adapters
            bool hasHikvisionWeb = vendors.Contains("HikvisionWeb");
            bool hasHikvisionNative = vendors.Contains("HikvisionNative");

            foreach (var vendor in vendors)
            {
                // Filter out internal Hikvision adapter names
                if (vendor == "HikvisionWeb" || vendor == "HikvisionNative" || vendor == "HikvisionPush")
                {
                    // Add "Hikvision" only once
                    if (!result.Contains("Hikvision"))
                    {
                        result.Add("Hikvision");
                    }
                }
                else
                {
                    result.Add(vendor);
                }
            }

            return result;
        }

        #endregion

        #region Shared Methods

        public async Task<HAL.Core.Results.OperationResult> DisconnectAsync(string deviceId, CancellationToken ct = default)
        {
            // Try legacy adapters first
            if (_connectedDevices.TryRemove(deviceId, out var adapter))
            {
                try
                {
                    var result = await adapter.DisconnectAsync(ct);
                    adapter.Dispose();

                    _logger?.LogInformation("Disconnected from device {DeviceId}", deviceId);
                    return result;
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error disconnecting from device {DeviceId}", deviceId);
                    return HAL.Core.Results.OperationResult.Fail(ex);
                }
            }

            // Try pure IDeviceAdapter instances
            if (_pureDeviceAdapters.TryRemove(deviceId, out var pureAdapter))
            {
                try
                {
                    var result = await pureAdapter.DisconnectAsync(ct);
                    pureAdapter.Dispose();

                    _logger?.LogInformation("Disconnected from pure IDeviceAdapter {DeviceId}", deviceId);
                    return result.Success
                        ? HAL.Core.Results.OperationResult.Ok()
                        : HAL.Core.Results.OperationResult.Fail(result.ErrorMessage);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error disconnecting from device {DeviceId}", deviceId);
                    return HAL.Core.Results.OperationResult.Fail(ex);
                }
            }

            return HAL.Core.Results.OperationResult.Fail($"Device not found: {deviceId}");
        }

        public async Task<HAL.Core.Results.OperationResult> DisconnectAllAsync(CancellationToken ct = default)
        {
            var errors = new List<string>();

            // Disconnect legacy adapters
            foreach (var deviceId in _connectedDevices.Keys.ToList())
            {
                var result = await DisconnectAsync(deviceId, ct);
                if (!result.Success)
                {
                    errors.Add($"{deviceId}: {result.ErrorMessage}");
                }
            }

            // Disconnect pure IDeviceAdapter instances
            foreach (var deviceId in _pureDeviceAdapters.Keys.ToList())
            {
                var result = await DisconnectAsync(deviceId, ct);
                if (!result.Success)
                {
                    errors.Add($"{deviceId}: {result.ErrorMessage}");
                }
            }

            if (errors.Count > 0)
            {
                return HAL.Core.Results.OperationResult.Fail(string.Join("; ", errors));
            }

            return HAL.Core.Results.OperationResult.Ok();
        }

        /// <summary>
        /// Disconnects all devices (IDeviceRegistry implementation).
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult> IDeviceRegistry.DisconnectAllAsync(CancellationToken ct)
        {
            var result = await DisconnectAllAsync(ct);
            return result.Success
                ? HAL.Kernel.Results.OperationResult.Ok()
                : HAL.Kernel.Results.OperationResult.Fail(result.ErrorMessage);
        }

        /// <summary>
        /// Gets a connected adapter by device ID (legacy API).
        /// </summary>
        public IAdapter GetAdapter(string deviceId)
        {
            return _connectedDevices.TryGetValue(deviceId, out var adapter) ? adapter : null;
        }

        /// <summary>
        /// Gets a connected adapter cast to a specific type (legacy API).
        /// </summary>
        public TDevice GetAdapter<TDevice>(string deviceId) where TDevice : class, IDevice
        {
            var adapter = GetAdapter(deviceId);
            return adapter as TDevice;
        }

        /// <summary>
        /// Gets a connected device by ID (backward compatible alias for GetAdapter).
        /// </summary>
        public IAdapter GetDevice(string deviceId) => GetAdapter(deviceId);

        /// <summary>
        /// Gets a connected device cast to a specific type (backward compatible alias).
        /// </summary>
        public TDevice GetDevice<TDevice>(string deviceId) where TDevice : class, IDevice
            => GetAdapter<TDevice>(deviceId);

        public bool IsConnected(string deviceId)
        {
            // Check legacy adapters
            if (_connectedDevices.TryGetValue(deviceId, out var adapter))
            {
                return adapter.Status == DeviceStatus.Connected;
            }

            // Check pure IDeviceAdapter instances
            if (_pureDeviceAdapters.TryGetValue(deviceId, out var pureAdapter))
            {
                return pureAdapter.Status == HAL.Kernel.Enums.DeviceStatus.Connected;
            }

            return false;
        }

        public IEnumerable<string> GetConnectedDeviceIds()
        {
            return _connectedDevices.Keys.Concat(_pureDeviceAdapters.Keys);
        }

        /// <summary>
        /// Generates a consistent device ID from TCP/IP connection parameters.
        /// </summary>
        private static string GenerateDeviceId(string vendorName, string ipAddress, int port)
        {
            return $"{vendorName}_{ipAddress}_{port}";
        }

        /// <summary>
        /// Generates a consistent device ID from serial connection parameters.
        /// </summary>
        private static string GenerateSerialDeviceId(string vendorName, string serialPort)
        {
            // Normalize serial port name (remove slashes for cross-platform compatibility)
            var normalizedPort = serialPort.Replace("/", "_").Replace("\\", "_");
            return $"{vendorName}_serial_{normalizedPort}";
        }

        /// <summary>
        /// Generates a consistent device ID from URI connection.
        /// </summary>
        private static string GenerateUriDeviceId(string vendorName, string connectionUri)
        {
            // Create a stable hash-based ID from the URI
            var uriHash = connectionUri.GetHashCode().ToString("X8");
            return $"{vendorName}_uri_{uriHash}";
        }

        #endregion

        public void Dispose()
        {
            if (_disposed) return;

            // Dispose legacy adapters
            foreach (var adapter in _connectedDevices.Values)
            {
                try
                {
                    adapter.Dispose();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error disposing adapter");
                }
            }

            // Dispose pure IDeviceAdapter instances
            foreach (var adapter in _pureDeviceAdapters.Values)
            {
                try
                {
                    adapter.Dispose();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error disposing pure IDeviceAdapter");
                }
            }

            _connectedDevices.Clear();
            _pureDeviceAdapters.Clear();
            _disposed = true;
        }
    }
}
