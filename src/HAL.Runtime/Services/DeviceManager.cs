using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Contracts;
using HAL.Core.Interfaces;
using HAL.Core.Results;
using HAL.Runtime.Adapters;
using HAL.Runtime.Connection;

namespace HAL.Runtime.Services
{
    public class DeviceManager : IDeviceManager
    {
        private readonly AdapterFactory _adapterFactory;
        private readonly ConnectionManager _connectionManager;
        private bool _disposed;

        public DeviceManager(AdapterFactory adapterFactory, ConnectionManager connectionManager)
        {
            _adapterFactory = adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
        }

        public IReadOnlyDictionary<string, IDevice> ConnectedDevices
        {
            get
            {
                var devices = new Dictionary<string, IDevice>();
                foreach (var kvp in _connectionManager.ConnectedDevices)
                {
                    if (kvp.Value is IDevice device)
                    {
                        devices[kvp.Key] = device;
                    }
                }
                return devices;
            }
        }

        public Task<OperationResult<IDevice>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            CancellationToken ct = default)
        {
            return ConnectAsync(ipAddress, port, vendorName, null, ct);
        }

        public async Task<OperationResult<IDevice>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct = default)
        {
            var result = await _connectionManager.ConnectAsync(ipAddress, port, vendorName, options, ct);

            if (result.Success && result.Data is IDevice device)
            {
                return OperationResult<IDevice>.Ok(device);
            }

            return OperationResult<IDevice>.Fail(result.ErrorMessage);
        }

        public Task<OperationResult<TDevice>> ConnectAsync<TDevice>(
            string ipAddress,
            int port,
            string vendorName,
            CancellationToken ct = default) where TDevice : class, IDevice
        {
            return ConnectAsync<TDevice>(ipAddress, port, vendorName, null, ct);
        }

        public async Task<OperationResult<TDevice>> ConnectAsync<TDevice>(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct = default) where TDevice : class, IDevice
        {
            var result = await ConnectAsync(ipAddress, port, vendorName, options, ct);

            if (result.Success && result.Data is TDevice typedDevice)
            {
                return OperationResult<TDevice>.Ok(typedDevice);
            }

            if (result.Success)
            {
                return OperationResult<TDevice>.Fail(
                    $"Device does not implement {typeof(TDevice).Name}");
            }

            return OperationResult<TDevice>.Fail(result.ErrorMessage);
        }

        public Task<OperationResult> DisconnectAsync(string deviceId, CancellationToken ct = default)
        {
            return _connectionManager.DisconnectAsync(deviceId, ct);
        }

        public Task<OperationResult> DisconnectAllAsync(CancellationToken ct = default)
        {
            return _connectionManager.DisconnectAllAsync(ct);
        }

        public IDevice GetDevice(string deviceId)
        {
            return _connectionManager.GetDevice(deviceId) as IDevice;
        }

        public TDevice GetDevice<TDevice>(string deviceId) where TDevice : class, IDevice
        {
            return _connectionManager.GetDevice<TDevice>(deviceId);
        }

        public async Task<OperationResult<TDevice>> GetDeviceWithReconnectAsync<TDevice>(string deviceId) where TDevice : class, IDevice
        {
            var device = _connectionManager.GetDevice<TDevice>(deviceId);
            
            if (device == null)
            {
                return OperationResult<TDevice>.Fail($"Device not found: {deviceId}");
            }

            // Check if device supports connection validation
            if (device is IDeviceAdapter adapter)
            {
                // Check if connection is still valid
                var validResult = await adapter.IsConnectionValidAsync();
                
                if (!validResult.Success || !validResult.Data)
                {
                    // Connection is stale, try to reconnect
                    var reconnectResult = await adapter.EnsureConnectedOrReconnectAsync();
                    
                    if (!reconnectResult.Success)
                    {
                        return OperationResult<TDevice>.Fail(
                            $"Device connection lost and reconnect failed: {reconnectResult.ErrorMessage}");
                    }
                }
            }

            return OperationResult<TDevice>.Ok(device);
        }

        public bool IsConnected(string deviceId)
        {
            return _connectionManager.IsConnected(deviceId);
        }

        public IEnumerable<string> GetSupportedVendors()
        {
            return _connectionManager.GetSupportedVendors();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _connectionManager?.Dispose();
            _adapterFactory?.Dispose();
            _disposed = true;
        }
    }
}
