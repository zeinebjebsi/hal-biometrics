using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Kernel.Results;

namespace HAL.Contracts
{
    /// <summary>
    /// Registry for managing connected devices and their lifecycle.
    /// </summary>
    public interface IDeviceRegistry : IDisposable
    {
        /// <summary>
        /// Dictionary of all currently connected devices, keyed by device ID.
        /// </summary>
        IReadOnlyDictionary<string, IDeviceAdapter> ConnectedDevices { get; }

        /// <summary>
        /// Connects to a device via TCP/IP and registers it in the registry.
        /// </summary>
        /// <param name="ipAddress">IP address of the device.</param>
        /// <param name="port">Port number.</param>
        /// <param name="vendorName">The vendor name to select the appropriate adapter.</param>
        /// <param name="options">Optional connection parameters.</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult<IDeviceAdapter>> ConnectAsync(
            string ipAddress,
            int port,
            string vendorName,
            IDictionary<string, object> options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Connects to a device via serial port and registers it in the registry.
        /// </summary>
        /// <param name="serialPort">The serial port name (e.g., "COM3", "/dev/ttyUSB0").</param>
        /// <param name="baudRate">The baud rate for the serial connection.</param>
        /// <param name="vendorName">The vendor name to select the appropriate adapter.</param>
        /// <param name="options">Optional connection parameters (data bits, parity, stop bits, etc.).</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult<IDeviceAdapter>> ConnectSerialAsync(
            string serialPort,
            int baudRate,
            string vendorName,
            IDictionary<string, object> options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Connects to a device via URI and registers it in the registry.
        /// Supports HTTP, HTTPS, RTSP, and other URI-based connection schemes.
        /// </summary>
        /// <param name="connectionUri">The connection URI (e.g., "http://192.168.1.100:8080", "rtsp://camera:554/stream").</param>
        /// <param name="vendorName">The vendor name to select the appropriate adapter.</param>
        /// <param name="options">Optional connection parameters (authentication, timeout, etc.).</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult<IDeviceAdapter>> ConnectUriAsync(
            string connectionUri,
            string vendorName,
            IDictionary<string, object> options = null,
            CancellationToken ct = default);

        /// <summary>
        /// Disconnects a device and removes it from the registry.
        /// </summary>
        /// <param name="deviceId">The device ID to disconnect.</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult> DisconnectAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Disconnects all devices and clears the registry.
        /// </summary>
        Task<OperationResult> DisconnectAllAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets a connected device by its ID.
        /// </summary>
        /// <param name="deviceId">The device ID.</param>
        /// <returns>The device adapter, or null if not found.</returns>
        IDeviceAdapter GetDevice(string deviceId);

        /// <summary>
        /// Gets a connected device cast to a specific type.
        /// </summary>
        /// <typeparam name="TDevice">The expected device type.</typeparam>
        /// <param name="deviceId">The device ID.</param>
        /// <returns>The device adapter cast to the specified type, or null.</returns>
        TDevice GetDevice<TDevice>(string deviceId) where TDevice : class, IDeviceAdapter;

        /// <summary>
        /// Checks if a device is connected.
        /// </summary>
        bool IsConnected(string deviceId);

        /// <summary>
        /// Gets all devices that support a specific capability.
        /// </summary>
        /// <param name="capabilityId">The capability ID to search for.</param>
        IEnumerable<IDeviceAdapter> GetDevicesByCapability(string capabilityId);

        /// <summary>
        /// Gets the list of supported vendor names.
        /// </summary>
        IEnumerable<string> GetSupportedVendors();
    }
}
