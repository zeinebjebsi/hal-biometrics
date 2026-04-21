using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Kernel;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Enums;
using HAL.Kernel.Models;
using HAL.Kernel.Results;

namespace HAL.Contracts
{
    /// <summary>
    /// Core adapter interface for communicating with hardware devices.
    /// Adapters provide capability-based access to device functionality.
    /// Connection-agnostic: supports TCP/IP, Serial, USB, RTSP, and other connection types.
    /// </summary>
    public interface IDeviceAdapter : IDisposable
    {
        /// <summary>
        /// The identity of the connected device.
        /// </summary>
        DeviceIdentity Identity { get; }

        /// <summary>
        /// The vendor name this adapter supports.
        /// </summary>
        string VendorName { get; }

        /// <summary>
        /// Current connection status of the device.
        /// </summary>
        DeviceStatus Status { get; }

        /// <summary>
        /// Native handle to the device (if applicable).
        /// </summary>
        IntPtr Handle { get; }

        /// <summary>
        /// List of capabilities supported by this device.
        /// </summary>
        IEnumerable<ICapability> Capabilities { get; }

        /// <summary>
        /// Connects to a device using the specified identity parameters.
        /// This is the primary connection method supporting all connection types.
        /// </summary>
        /// <param name="identity">Device identity containing connection parameters.</param>
        /// <param name="options">Optional additional connection parameters (e.g., password, timeout).</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult> ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options = null, CancellationToken ct = default);

        /// <summary>
        /// Connects to a device at the specified TCP/IP address (backward compatibility).
        /// </summary>
        /// <param name="ipAddress">IP address of the device.</param>
        /// <param name="port">Port number.</param>
        /// <param name="options">Optional connection parameters (e.g., password, timeout).</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options = null, CancellationToken ct = default);

        /// <summary>
        /// Disconnects from the device.
        /// </summary>
        Task<OperationResult> DisconnectAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets device information.
        /// </summary>
        Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default);

        /// <summary>
        /// Executes a capability-based operation on the device.
        /// </summary>
        /// <typeparam name="T">The expected return type.</typeparam>
        /// <param name="capabilityId">The capability to invoke (e.g., "attendance.read").</param>
        /// <param name="operation">The operation within the capability (e.g., "getAll").</param>
        /// <param name="parameters">Operation parameters.</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult<T>> ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default);

        /// <summary>
        /// Executes a capability-based operation without a return value.
        /// </summary>
        Task<OperationResult> ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default);

        /// <summary>
        /// Checks if the device supports a specific capability.
        /// </summary>
        bool HasCapability(string capabilityId);

        /// <summary>
        /// Gets a specific capability definition.
        /// </summary>
        ICapability GetCapability(string capabilityId);

        /// <summary>
        /// Checks if the connection to the device is still valid.
        /// Returns true if the connection is alive, false if it has been lost.
        /// </summary>
        Task<OperationResult<bool>> IsConnectionValidAsync(CancellationToken ct = default);

        /// <summary>
        /// Ensures the device is connected, reconnecting if necessary.
        /// This is useful for recovering from stale connections.
        /// </summary>
        Task<OperationResult> EnsureConnectedOrReconnectAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Extended adapter interface for adapters that support legacy section-based invocation.
    /// </summary>
    public interface ILegacyAdapter : IDeviceAdapter
    {
        /// <summary>
        /// Invokes a section-based operation (legacy API for backward compatibility).
        /// </summary>
        Task<OperationResult<T>> InvokeAsync<T>(string section, string operation, IDictionary<string, object> parameters);

        /// <summary>
        /// Invokes a section-based operation without return value (legacy API).
        /// </summary>
        Task<OperationResult> InvokeAsync(string section, string operation, IDictionary<string, object> parameters);
    }
}
