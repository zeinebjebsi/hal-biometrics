using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    /// <summary>
    /// Extended device operations beyond the basic IDevice interface.
    /// Includes power management, time control, network configuration, and enrollment.
    /// </summary>
    public interface IExtendedDevice : IDevice
    {
        #region Power Management

        /// <summary>
        /// Power off the device (shut down completely).
        /// </summary>
        Task<OperationResult> PowerOffAsync(CancellationToken ct = default);

        /// <summary>
        /// Enable or disable the device for user interaction.
        /// When disabled, users cannot punch or operate the device.
        /// </summary>
        Task<OperationResult> EnableDeviceAsync(bool enable, CancellationToken ct = default);

        #endregion

        #region Time Management

        /// <summary>
        /// Get the current date and time from the device.
        /// </summary>
        Task<OperationResult<DateTime>> GetDeviceTimeAsync(CancellationToken ct = default);

        /// <summary>
        /// Set the device date and time.
        /// </summary>
        Task<OperationResult> SetDeviceTimeAsync(DateTime time, CancellationToken ct = default);

        #endregion

        #region Network Configuration

        /// <summary>
        /// Get the device's IP address as configured on the device.
        /// </summary>
        Task<OperationResult<string>> GetDeviceIpAsync(CancellationToken ct = default);

        /// <summary>
        /// Set the device's IP address.
        /// </summary>
        Task<OperationResult> SetDeviceIpAsync(string ipAddress, CancellationToken ct = default);

        /// <summary>
        /// Set the communication password for the device.
        /// </summary>
        Task<OperationResult> SetCommPasswordAsync(string password, CancellationToken ct = default);

        #endregion

        #region Data Management

        /// <summary>
        /// Refresh the device data cache.
        /// </summary>
        Task<OperationResult> RefreshDataAsync(CancellationToken ct = default);

        /// <summary>
        /// Clear all data from the device (users, logs, biometrics).
        /// USE WITH CAUTION.
        /// </summary>
        Task<OperationResult> ClearAllDataAsync(CancellationToken ct = default);

        /// <summary>
        /// Get the last error code from the device.
        /// </summary>
        Task<OperationResult<int>> GetLastErrorCodeAsync(CancellationToken ct = default);

        #endregion

        #region Device Information Extended

        /// <summary>
        /// Get the device platform/model identifier.
        /// </summary>
        Task<OperationResult<string>> GetPlatformAsync(CancellationToken ct = default);

        /// <summary>
        /// Get the device vendor/manufacturer name.
        /// </summary>
        Task<OperationResult<string>> GetVendorNameAsync(CancellationToken ct = default);

        /// <summary>
        /// Get the SDK version.
        /// </summary>
        Task<OperationResult<string>> GetSdkVersionAsync(CancellationToken ct = default);

        #endregion
    }
}
