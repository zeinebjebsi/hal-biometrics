using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Configuration.Models;
using HAL.Core.Enums;
using HAL.Core.Events;
using HAL.Core.Interfaces;
using HAL.Core.Models;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Adapters
{
    /// <summary>
    /// Configuration-driven adapter for COM-based SDKs (like zkemkeeper.dll).
    /// Uses ComInvoker to dynamically invoke COM methods based on configuration.
    /// </summary>
    public class DynamicComAdapter : IAdapter, ITimeAttendanceDevice, IAccessControlDevice, IRealTimeDevice, IExtendedDevice, IEnrollmentDevice
    {
        private readonly SdkDefinition _config;
        private readonly ComInvoker _invoker;
        private readonly ILogger _logger;
        private readonly DeviceCapabilitiesImpl _capabilities;

        private string _deviceId;
        private string _ipAddress;
        private int _port;
        private DeviceStatus _status;
        private bool _isListening;
        private bool _disposed;

        public string DeviceId => _deviceId;
        public string IpAddress => _ipAddress;
        public int Port => _port;
        public string VendorName => _config.Sdk?.Name ?? "Unknown";
        public DeviceStatus Status => _status;
        public IDeviceCapabilities Capabilities => _capabilities;
        public SdkDefinition Configuration => _config;
        public IntPtr Handle => IntPtr.Zero; // COM doesn't use handles
        public bool IsListening => _isListening;
        public ComInvoker ComInvoker => _invoker;

        public event EventHandler<AttendanceEvent> OnAttendance;
        public event EventHandler<AccessEvent> OnAccess;
        public event EventHandler<AlarmEvent> OnAlarm;
        public event EventHandler<DoorEvent> OnDoor;
        public event EventHandler<ConnectionEvent> OnConnection;

        public DynamicComAdapter(SdkDefinition config, ILogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _invoker = new ComInvoker(config, logger);
            _capabilities = new DeviceCapabilitiesImpl(config);
            _status = DeviceStatus.Disconnected;
        }

        public void Initialize(string libraryPath = null)
        {
            // COM objects don't need explicit initialization with a library path
            var result = _invoker.Initialize();
            if (!result.Success)
            {
                throw new InvalidOperationException(result.ErrorMessage);
            }
        }

        public async Task<OperationResult> ConnectAsync(CancellationToken ct = default)
        {
            return await ConnectAsync(_ipAddress, _port, ct);
        }

        public async Task<OperationResult> ConnectAsync(string ipAddress, int port, CancellationToken ct = default)
        {
            return await ConnectAsync(ipAddress, port, null, ct);
        }

        public async Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct = default)
        {
            _ipAddress = ipAddress;
            _port = port;
            _deviceId = $"{VendorName}_{ipAddress}_{port}";

            _status = DeviceStatus.Connecting;
            RaiseConnectionEvent(DeviceStatus.Disconnected, DeviceStatus.Connecting);

            var result = await _invoker.ConnectAsync(ipAddress, port, options);

            if (result.Success)
            {
                _status = DeviceStatus.Connected;
                RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Connected);
            }
            else
            {
                _status = DeviceStatus.Error;
                RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Error, result.ErrorMessage);
            }

            return result;
        }

        public async Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            var previousStatus = _status;
            var result = await _invoker.DisconnectAsync();

            _status = DeviceStatus.Disconnected;
            RaiseConnectionEvent(previousStatus, DeviceStatus.Disconnected);

            return result;
        }

        public async Task<OperationResult<DeviceInfo>> GetInfoAsync(CancellationToken ct = default)
        {
            var result = await _invoker.GetDeviceInfoAsync();
            if (result.Success)
            {
                result.Data.IpAddress = _ipAddress;
            }
            return result;
        }

        public Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default)
        {
            return GetInfoAsync(ct);
        }

        public Task<OperationResult> SyncTimeAsync(CancellationToken ct = default)
        {
            return _invoker.SyncTimeAsync();
        }

        public Task<OperationResult> RebootAsync(CancellationToken ct = default)
        {
            return _invoker.RebootAsync();
        }

        #region ITimeAttendanceDevice

        public Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(CancellationToken ct = default)
        {
            return _invoker.GetUsersAsync();
        }

        public Task<OperationResult<Person>> GetUserAsync(string userId, CancellationToken ct = default)
        {
            // Get all users and filter - not ideal but works for most cases
            return Task.Run(async () =>
            {
                var result = await _invoker.GetUsersAsync();
                if (!result.Success)
                    return OperationResult<Person>.Fail(result.ErrorMessage);

                foreach (var user in result.Data)
                {
                    if (user.Id == userId)
                        return OperationResult<Person>.Ok(user);
                }

                return OperationResult<Person>.Fail("User not found");
            }, ct);
        }

        public Task<OperationResult> AddUserAsync(Person person, CancellationToken ct = default)
        {
            return _invoker.AddUserAsync(person);
        }

        public Task<OperationResult> UpdateUserAsync(Person person, CancellationToken ct = default)
        {
            return _invoker.AddUserAsync(person); // Same as add for most ZKTeco devices
        }

        public Task<OperationResult> DeleteUserAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.DeleteUserAsync(userId);
        }

        public Task<OperationResult> DeleteAllUsersAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented"));
        }

        public Task<OperationResult<int>> GetUserCountAsync(CancellationToken ct = default)
        {
            return _invoker.GetUserCountAsync();
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            return _invoker.GetLogsAsync(from, to);
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(string userId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            return Task.Run(async () =>
            {
                var result = await _invoker.GetLogsAsync(from, to);
                if (!result.Success)
                    return result;

                var filtered = new List<AttendanceLog>();
                foreach (var log in result.Data)
                {
                    if (log.UserId == userId)
                        filtered.Add(log);
                }

                return OperationResult<IEnumerable<AttendanceLog>>.Ok(filtered);
            }, ct);
        }

        public Task<OperationResult> ClearLogsAsync(CancellationToken ct = default)
        {
            return _invoker.ClearLogsAsync();
        }

        public Task<OperationResult<int>> GetLogCountAsync(CancellationToken ct = default)
        {
            return _invoker.GetLogCountAsync();
        }

        public Task<OperationResult> SetBiometricAsync(string userId, BiometricTemplate template, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented"));
        }

        public Task<OperationResult<BiometricTemplate>> GetBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<BiometricTemplate>.Fail("Not implemented"));
        }

        public Task<OperationResult<IEnumerable<BiometricTemplate>>> GetAllBiometricsAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<IEnumerable<BiometricTemplate>>.Ok(new List<BiometricTemplate>()));
        }

        public Task<OperationResult> DeleteBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented"));
        }

        public Task<OperationResult> DeleteAllBiometricsAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented"));
        }

        #endregion

        #region IAccessControlDevice

        public Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(CancellationToken ct = default)
        {
            // Standalone devices typically have one door
            return Task.FromResult(OperationResult<IEnumerable<Door>>.Ok(new List<Door>
            {
                new Door { Id = 1, Name = "Main Door" }
            }));
        }

        public Task<OperationResult<Door>> GetDoorAsync(int doorId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<Door>.Ok(new Door { Id = doorId, Name = $"Door {doorId}" }));
        }

        public Task<OperationResult> OpenDoorAsync(int doorId, int delaySeconds = 5, CancellationToken ct = default)
        {
            return _invoker.OpenDoorAsync(doorId, delaySeconds);
        }

        public Task<OperationResult> LockDoorAsync(int doorId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> UnlockDoorAsync(int doorId, CancellationToken ct = default)
        {
            return _invoker.OpenDoorAsync(doorId, 0);
        }

        public Task<OperationResult> SetDoorConfigAsync(Door door, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> SetAccessRuleAsync(AccessRule rule, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<AccessRule>> GetAccessRuleAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<AccessRule>.Ok(new AccessRule { UserId = userId }));
        }

        public Task<OperationResult> DeleteAccessRuleAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> DeleteAllAccessRulesAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<IEnumerable<AccessTimeZone>>> GetTimeZonesAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<IEnumerable<AccessTimeZone>>.Ok(new List<AccessTimeZone>()));
        }

        public Task<OperationResult> SetTimeZoneAsync(AccessTimeZone timeZone, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> DeleteTimeZoneAsync(int timeZoneId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> EnableFirstCardUnlockAsync(int doorId, string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> DisableFirstCardUnlockAsync(int doorId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Ok());
        }

        #endregion

        #region IRealTimeDevice

        public Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default)
        {
            _isListening = true;
            return _invoker.StartRealTimeEventsAsync();
        }

        public Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default)
        {
            _isListening = false;
            return _invoker.StopRealTimeEventsAsync();
        }

        #endregion

        #region IExtendedDevice

        public Task<OperationResult> PowerOffAsync(CancellationToken ct = default)
        {
            return _invoker.PowerOffAsync();
        }

        public Task<OperationResult> EnableDeviceAsync(bool enable, CancellationToken ct = default)
        {
            return _invoker.EnableDeviceAsync(enable);
        }

        public Task<OperationResult<DateTime>> GetDeviceTimeAsync(CancellationToken ct = default)
        {
            return _invoker.GetDeviceTimeAsync();
        }

        public Task<OperationResult> SetDeviceTimeAsync(DateTime time, CancellationToken ct = default)
        {
            return _invoker.SetDeviceTimeAsync(time);
        }

        public Task<OperationResult<string>> GetDeviceIpAsync(CancellationToken ct = default)
        {
            return _invoker.GetDeviceIpAsync();
        }

        public Task<OperationResult> SetDeviceIpAsync(string ipAddress, CancellationToken ct = default)
        {
            return _invoker.SetDeviceIpAsync(ipAddress);
        }

        public Task<OperationResult> SetCommPasswordAsync(string password, CancellationToken ct = default)
        {
            return _invoker.SetCommPasswordAsync(password);
        }

        public Task<OperationResult> RefreshDataAsync(CancellationToken ct = default)
        {
            return _invoker.RefreshDataAsync();
        }

        public Task<OperationResult> ClearAllDataAsync(CancellationToken ct = default)
        {
            return _invoker.ClearAllDataAsync();
        }

        public Task<OperationResult<int>> GetLastErrorCodeAsync(CancellationToken ct = default)
        {
            return _invoker.GetLastErrorCodeAsync();
        }

        public Task<OperationResult<string>> GetPlatformAsync(CancellationToken ct = default)
        {
            return _invoker.GetPlatformAsync();
        }

        public Task<OperationResult<string>> GetVendorNameAsync(CancellationToken ct = default)
        {
            return _invoker.GetVendorNameAsync();
        }

        public Task<OperationResult<string>> GetSdkVersionAsync(CancellationToken ct = default)
        {
            return _invoker.GetSdkVersionAsync();
        }

        #endregion

        #region IEnrollmentDevice

        public Task<OperationResult<int>> GetFingerprintCountAsync(CancellationToken ct = default)
        {
            return _invoker.GetFingerprintCountAsync();
        }

        public Task<OperationResult> StartFingerprintEnrollAsync(string userId, int fingerIndex, CancellationToken ct = default)
        {
            return _invoker.StartFingerprintEnrollAsync(userId, fingerIndex);
        }

        public Task<OperationResult> CancelEnrollmentAsync(CancellationToken ct = default)
        {
            return _invoker.CancelEnrollmentAsync();
        }

        public Task<OperationResult<byte[]>> GetFingerprintTemplateAsync(string userId, int fingerIndex, CancellationToken ct = default)
        {
            return _invoker.GetFingerprintTemplateAsync(userId, fingerIndex);
        }

        public Task<OperationResult> SetFingerprintTemplateAsync(string userId, int fingerIndex, byte[] template, CancellationToken ct = default)
        {
            return _invoker.SetFingerprintTemplateAsync(userId, fingerIndex, template);
        }

        public Task<OperationResult> DeleteFingerprintAsync(string userId, int fingerIndex, CancellationToken ct = default)
        {
            return _invoker.DeleteFingerprintAsync(userId, fingerIndex);
        }

        public Task<OperationResult> DeleteAllFingerprintsAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.DeleteAllFingerprintsAsync(userId);
        }

        public Task<OperationResult<int>> GetFaceCountAsync(CancellationToken ct = default)
        {
            return _invoker.GetFaceCountAsync();
        }

        public Task<OperationResult> StartFaceEnrollAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.StartFaceEnrollAsync(userId);
        }

        public Task<OperationResult<byte[]>> GetFaceTemplateAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.GetFaceTemplateAsync(userId);
        }

        public Task<OperationResult> SetFaceTemplateAsync(string userId, byte[] template, CancellationToken ct = default)
        {
            return _invoker.SetFaceTemplateAsync(userId, template);
        }

        public Task<OperationResult> DeleteFaceAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.DeleteFaceAsync(userId);
        }

        public Task<OperationResult<string>> GetCardNumberAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.GetCardNumberAsync(userId);
        }

        public Task<OperationResult> SetCardNumberAsync(string userId, string cardNumber, CancellationToken ct = default)
        {
            return _invoker.SetCardNumberAsync(userId, cardNumber);
        }

        public Task<OperationResult> DeleteCardAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.DeleteCardAsync(userId);
        }

        public Task<OperationResult<byte[]>> CaptureImageAsync(CancellationToken ct = default)
        {
            return _invoker.CaptureImageAsync();
        }

        #endregion

        public Task<OperationResult<T>> InvokeAsync<T>(string section, string operation, params object[] parameters)
        {
            return Task.FromResult(OperationResult<T>.Fail("Direct invocation not supported for COM adapter"));
        }

        public Task<OperationResult> InvokeAsync(string section, string operation, params object[] parameters)
        {
            return Task.FromResult(OperationResult.Fail("Direct invocation not supported for COM adapter"));
        }

        #region Real-time Scanning

        public Task<OperationResult<string>> ReadCardAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<string>.Fail("ReadCardAsync not implemented for COM adapter"));
        }

        public Task<OperationResult<byte[]>> ScanFingerprintAsync(int fingerIndex, int qualityThreshold, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<byte[]>.Fail("ScanFingerprintAsync not implemented for COM adapter"));
        }

        public Task<OperationResult<byte[]>> ScanFaceAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<byte[]>.Fail("ScanFaceAsync not implemented for COM adapter"));
        }

        #endregion

        private void RaiseConnectionEvent(DeviceStatus previous, DeviceStatus current, string errorMessage = null)
        {
            OnConnection?.Invoke(this, new ConnectionEvent
            {
                DeviceId = _deviceId,
                PreviousStatus = previous,
                CurrentStatus = current,
                ErrorMessage = errorMessage
            });
        }

        public void Dispose()
        {
            if (_disposed) return;

            _invoker?.Dispose();
            _disposed = true;
        }
    }
}
