using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Interfaces;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IDeviceManager : IDisposable
    {
        IReadOnlyDictionary<string, IDevice> ConnectedDevices { get; }

        Task<OperationResult<IDevice>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            CancellationToken ct = default);

        Task<OperationResult<IDevice>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct = default);

        Task<OperationResult<TDevice>> ConnectAsync<TDevice>(
            string ipAddress,
            int port,
            string vendorName,
            CancellationToken ct = default) where TDevice : class, IDevice;

        Task<OperationResult<TDevice>> ConnectAsync<TDevice>(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options,
            CancellationToken ct = default) where TDevice : class, IDevice;

        Task<OperationResult> DisconnectAsync(string deviceId, CancellationToken ct = default);
        Task<OperationResult> DisconnectAllAsync(CancellationToken ct = default);

        IDevice GetDevice(string deviceId);
        TDevice GetDevice<TDevice>(string deviceId) where TDevice : class, IDevice;

        /// <summary>
        /// Gets a device and validates/reconnects if the connection is stale.
        /// This is recommended for operations that require a live connection.
        /// </summary>
        Task<OperationResult<TDevice>> GetDeviceWithReconnectAsync<TDevice>(string deviceId) where TDevice : class, IDevice;

        bool IsConnected(string deviceId);

        IEnumerable<string> GetSupportedVendors();
    }
}
