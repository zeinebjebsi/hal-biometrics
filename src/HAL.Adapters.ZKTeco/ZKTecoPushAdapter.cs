using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HAL.Configuration.Models;
using HAL.Contracts;
using HAL.Core.Enums;
using HAL.Core.Events;
using HAL.Core.Interfaces;
using HAL.Core.Models;
using HAL.Core.Results;
using HAL.Kernel;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Capabilities.Domains;
using HAL.Runtime.Adapters;
using KernelDeviceInfo = HAL.Kernel.Models.DeviceInfo;
using KernelResult = HAL.Kernel.Results.OperationResult;
using KernelDeviceStatus = HAL.Kernel.Enums.DeviceStatus;

namespace HAL.Adapters.ZKTeco
{
    /// <summary>
    /// ZKTeco adapter using Push SDK (zkemkeeper.dll)
    /// For standalone fingerprint/face devices.
    /// Implements IDeviceAdapter for capability-based operations.
    /// </summary>
    public class ZKTecoPushAdapter : IAdapter, IDeviceAdapter, ITimeAttendanceDevice, IAccessControlDevice, IRealTimeDevice, IDisposable
    {
        private const int MACHINE_NUMBER = 1;
        private dynamic _zkemkeeper;
        private string _deviceId;
        private string _ipAddress;
        private int _port;
        private string _commPassword = "0";
        private DeviceStatus _status;
        private bool _isListening;
        private bool _disposed;
        private readonly ZKTecoCapabilities _legacyCapabilities;
        private readonly Dictionary<string, ICapability> _capabilityCache;
        private DeviceIdentity _identity;
        private readonly SemaphoreSlim _sdkLock = new SemaphoreSlim(1, 1);

        // Keep-alive: pings the device every 3 minutes to prevent silent TCP disconnects.
        private Timer _keepAliveTimer;
        private int _reconnectAttempts;
        private const int MAX_RECONNECT = 3;
        private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromMinutes(3);

        // Process-wide lock: serialises SetCommPassword + Connect_Net across ALL adapter
        // instances.  The CZKEM DLL keeps commPassword as process-wide state, so two
        // simultaneous connection attempts can corrupt each other's password setting.
        private static readonly object _globalSdkConnectLock = new object();

        // Legacy properties
        public string DeviceId => _deviceId;
        public string IpAddress => _ipAddress;
        public int Port => _port;
        public string VendorName => "ZKTeco";
        public DeviceStatus Status => _status;
        public IDeviceCapabilities Capabilities => _legacyCapabilities;
        public bool IsListening => _isListening;
        public IntPtr Handle => IntPtr.Zero; // Push SDK doesn't use native handle

        // IDeviceAdapter properties
        public DeviceIdentity Identity => _identity;
        KernelDeviceStatus IDeviceAdapter.Status => (KernelDeviceStatus)(int)_status;
        IEnumerable<ICapability> IDeviceAdapter.Capabilities => _capabilityCache.Values;

        public event EventHandler<AttendanceEvent> OnAttendance;
        public event EventHandler<AccessEvent> OnAccess;
        public event EventHandler<AlarmEvent> OnAlarm;
        public event EventHandler<DoorEvent> OnDoor;
        public event EventHandler<ConnectionEvent> OnConnection;

        public ZKTecoPushAdapter()
        {
            _legacyCapabilities = new ZKTecoCapabilities();
            _capabilityCache = new Dictionary<string, ICapability>();
            _status = DeviceStatus.Disconnected;
            InitializeCapabilities();
        }

        private void InitializeCapabilities()
        {
            // Push SDK supports biometrics (fingerprint/face enrollment)
            _capabilityCache[AttendanceCapabilities.AttendanceRead] = new CapabilityDefinition(
                AttendanceCapabilities.AttendanceRead, AttendanceCategories.Attendance)
            {
                Description = "Read attendance logs from device",
                Operations = new[] { "getAll", "clear" }
            };

            _capabilityCache[AttendanceCapabilities.AttendanceUsers] = new CapabilityDefinition(
                AttendanceCapabilities.AttendanceUsers, AttendanceCategories.UserManagement)
            {
                Description = "User management operations",
                Operations = new[] { "getAll", "get", "add", "update", "delete" }
            };

            _capabilityCache[AttendanceCapabilities.BiometricEnroll] = new CapabilityDefinition(
                AttendanceCapabilities.BiometricEnroll, AttendanceCategories.Biometric)
            {
                Description = "Biometric enrollment operations",
                IsSupported = true, // Push SDK supports enrollment
                Operations = new[] { "enroll", "getTemplate", "setTemplate", "deleteTemplate" }
            };

            _capabilityCache[AccessControlCapabilities.DoorControl] = new CapabilityDefinition(
                AccessControlCapabilities.DoorControl, AccessControlCategories.DoorControl)
            {
                Description = "Door control operations",
                Operations = new[] { "open", "lock", "unlock" }
            };

            _capabilityCache[StandardCapabilities.DeviceInfo] = new CapabilityDefinition(
                StandardCapabilities.DeviceInfo, CapabilityCategories.DeviceManagement)
            {
                Description = "Get device information",
                Operations = new[] { "get" }
            };

            _capabilityCache[StandardCapabilities.DeviceTime] = new CapabilityDefinition(
                StandardCapabilities.DeviceTime, CapabilityCategories.DeviceManagement)
            {
                Description = "Device time synchronization",
                Operations = new[] { "sync" }
            };

            _capabilityCache[StandardCapabilities.DeviceReboot] = new CapabilityDefinition(
                StandardCapabilities.DeviceReboot, CapabilityCategories.DeviceManagement)
            {
                Description = "Reboot device",
                Operations = new[] { "reboot" }
            };

            _capabilityCache[StandardCapabilities.RealTimeEvents] = new CapabilityDefinition(
                StandardCapabilities.RealTimeEvents, CapabilityCategories.Events)
            {
                Description = "Real-time event streaming",
                Operations = new[] { "start", "stop" }
            };
        }

        #region IDeviceAdapter Implementation

        public bool HasCapability(string capabilityId)
        {
            return _capabilityCache.TryGetValue(capabilityId, out var cap) && cap.IsSupported;
        }

        public ICapability GetCapability(string capabilityId)
        {
            _capabilityCache.TryGetValue(capabilityId, out var cap);
            return cap;
        }

        async Task<KernelResult> IDeviceAdapter.ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options, CancellationToken ct)
        {
            if (identity == null)
                return KernelResult.Fail("DeviceIdentity cannot be null");

            _identity = identity;

            string commPassword = null;
            if (options != null)
            {
                if (options.TryGetValue("commPassword", out var cpwd)) commPassword = cpwd?.ToString();
                else if (options.TryGetValue("password", out var pwd)) commPassword = pwd?.ToString();
            }

            if (!string.IsNullOrEmpty(identity.IpAddress))
            {
                var result = await ConnectAsync(identity.IpAddress, identity.Port, commPassword, ct);
                return result.Success ? KernelResult.Ok() : KernelResult.Fail(result.ErrorMessage);
            }

            return KernelResult.Fail("No valid connection parameters in DeviceIdentity");
        }

        async Task<KernelResult> IDeviceAdapter.ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct)
        {
            string commPassword = null;
            if (options != null)
            {
                if (options.TryGetValue("commPassword", out var cpwd)) commPassword = cpwd?.ToString();
                else if (options.TryGetValue("password", out var pwd)) commPassword = pwd?.ToString();
            }
            var result = await ConnectAsync(ipAddress, port, commPassword, ct);
            return result.Success ? KernelResult.Ok() : KernelResult.Fail(result.ErrorMessage);
        }

        async Task<KernelResult> IDeviceAdapter.DisconnectAsync(CancellationToken ct)
        {
            var result = await DisconnectAsync(ct);
            return result.Success ? KernelResult.Ok() : KernelResult.Fail(result.ErrorMessage);
        }

        async Task<HAL.Kernel.Results.OperationResult<KernelDeviceInfo>> IDeviceAdapter.GetDeviceInfoAsync(CancellationToken ct)
        {
            var result = await GetInfoAsync(ct);
            if (!result.Success)
            {
                return HAL.Kernel.Results.OperationResult<KernelDeviceInfo>.Fail(result.ErrorMessage);
            }

            var kernelInfo = new KernelDeviceInfo
            {
                SerialNumber = result.Data.SerialNumber,
                Model = result.Data.Model,
                Manufacturer = result.Data.Manufacturer,
                FirmwareVersion = result.Data.FirmwareVersion,
                MacAddress = result.Data.MacAddress
            };

            if (!string.IsNullOrEmpty(result.Data.IpAddress))
            {
                kernelInfo.SetProperty(HAL.Kernel.Models.DeviceStatistics.IpAddress, result.Data.IpAddress);
            }

            return HAL.Kernel.Results.OperationResult<KernelDeviceInfo>.Ok(kernelInfo);
        }

        async Task<HAL.Kernel.Results.OperationResult<T>> IDeviceAdapter.ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters, CancellationToken ct)
        {
            if (!HasCapability(capabilityId))
            {
                return HAL.Kernel.Results.OperationResult<T>.Fail($"Capability not supported: {capabilityId}");
            }

            try
            {
                object result = await ExecuteCapabilityOperationAsync(capabilityId, operation, parameters, ct);

                if (result is T typedResult)
                {
                    return HAL.Kernel.Results.OperationResult<T>.Ok(typedResult);
                }

                if (result == null)
                {
                    return HAL.Kernel.Results.OperationResult<T>.Ok(default);
                }

                return HAL.Kernel.Results.OperationResult<T>.Fail($"Result type mismatch: expected {typeof(T).Name}");
            }
            catch (Exception ex)
            {
                return HAL.Kernel.Results.OperationResult<T>.Fail(ex.Message);
            }
        }

        async Task<KernelResult> IDeviceAdapter.ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters, CancellationToken ct)
        {
            if (!HasCapability(capabilityId))
            {
                return KernelResult.Fail($"Capability not supported: {capabilityId}");
            }

            try
            {
                await ExecuteCapabilityOperationAsync(capabilityId, operation, parameters, ct);
                return KernelResult.Ok();
            }
            catch (Exception ex)
            {
                return KernelResult.Fail(ex.Message);
            }
        }

        private async Task<object> ExecuteCapabilityOperationAsync(string capabilityId, string operation, IDictionary<string, object> parameters, CancellationToken ct)
        {
            parameters = parameters ?? new Dictionary<string, object>();

            switch (capabilityId)
            {
                case AttendanceCapabilities.AttendanceRead:
                    switch (operation)
                    {
                        case "getAll":
                            var from = parameters.TryGetValue("from", out var f) ? (DateTime?)f : null;
                            var to = parameters.TryGetValue("to", out var t) ? (DateTime?)t : null;
                            var logsResult = await GetLogsAsync(from, to, ct);
                            if (!logsResult.Success) throw new Exception(logsResult.ErrorMessage);
                            return logsResult.Data;
                        case "clear":
                            var clearResult = await ClearLogsAsync(ct);
                            if (!clearResult.Success) throw new Exception(clearResult.ErrorMessage);
                            return null;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

                case AttendanceCapabilities.AttendanceUsers:
                    switch (operation)
                    {
                        case "getAll":
                            var usersResult = await GetUsersAsync(ct);
                            if (!usersResult.Success) throw new Exception(usersResult.ErrorMessage);
                            return usersResult.Data;
                        case "get":
                            var userId = parameters["userId"]?.ToString();
                            var userResult = await GetUserAsync(userId, ct);
                            if (!userResult.Success) throw new Exception(userResult.ErrorMessage);
                            return userResult.Data;
                        case "add":
                        case "update":
                            var person = parameters["user"] as Person;
                            var addResult = await AddUserAsync(person, ct);
                            if (!addResult.Success) throw new Exception(addResult.ErrorMessage);
                            return null;
                        case "delete":
                            var delUserId = parameters["userId"]?.ToString();
                            var delResult = await DeleteUserAsync(delUserId, ct);
                            if (!delResult.Success) throw new Exception(delResult.ErrorMessage);
                            return null;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

                case AccessControlCapabilities.DoorControl:
                    var doorId = parameters.TryGetValue("doorId", out var d) ? Convert.ToInt32(d) : 1;
                    switch (operation)
                    {
                        case "open":
                            var delay = parameters.TryGetValue("delay", out var dl) ? Convert.ToInt32(dl) : 5;
                            var openResult = await OpenDoorAsync(doorId, delay, ct);
                            if (!openResult.Success) throw new Exception(openResult.ErrorMessage);
                            return null;
                        case "lock":
                            var lockResult = await LockDoorAsync(doorId, ct);
                            if (!lockResult.Success) throw new Exception(lockResult.ErrorMessage);
                            return null;
                        case "unlock":
                            var unlockResult = await UnlockDoorAsync(doorId, ct);
                            if (!unlockResult.Success) throw new Exception(unlockResult.ErrorMessage);
                            return null;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

                case StandardCapabilities.DeviceInfo:
                    if (operation == "get")
                    {
                        var infoResult = await GetInfoAsync(ct);
                        if (!infoResult.Success) throw new Exception(infoResult.ErrorMessage);
                        return infoResult.Data;
                    }
                    throw new NotSupportedException($"Operation not supported: {operation}");

                case StandardCapabilities.DeviceTime:
                    if (operation == "sync")
                    {
                        var syncResult = await SyncTimeAsync(ct);
                        if (!syncResult.Success) throw new Exception(syncResult.ErrorMessage);
                        return null;
                    }
                    throw new NotSupportedException($"Operation not supported: {operation}");

                case StandardCapabilities.DeviceReboot:
                    if (operation == "reboot")
                    {
                        var rebootResult = await RebootAsync(ct);
                        if (!rebootResult.Success) throw new Exception(rebootResult.ErrorMessage);
                        return null;
                    }
                    throw new NotSupportedException($"Operation not supported: {operation}");

                case StandardCapabilities.RealTimeEvents:
                    switch (operation)
                    {
                        case "start":
                            var startResult = await StartRealTimeEventsAsync(ct);
                            if (!startResult.Success) throw new Exception(startResult.ErrorMessage);
                            return null;
                        case "stop":
                            var stopResult = await StopRealTimeEventsAsync(ct);
                            if (!stopResult.Success) throw new Exception(stopResult.ErrorMessage);
                            return null;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

                default:
                    throw new NotSupportedException($"Capability not implemented: {capabilityId}");
            }
        }

        #endregion

        public Task<OperationResult> ConnectAsync(CancellationToken ct = default)
        {
            return ConnectAsync(_ipAddress, _port, ct);
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, CancellationToken ct = default)
        {
            return ConnectAsync(ipAddress, port, null, ct);
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, string commPassword, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    // Validate architecture
                    if (!SdkArchitecture.ValidateArchitecture())
                    {
                        _status = DeviceStatus.Error;
                        return OperationResult.Fail(SdkArchitecture.GetArchitectureErrorMessage());
                    }

                    _ipAddress = ipAddress;
                    _port = port;
                    _commPassword = string.IsNullOrWhiteSpace(commPassword) ? "0" : commPassword;
                    // Keep the public DeviceId format consistent with other ZKTeco adapters:
                    // ZKTeco_{ip}_{port} (without "Push" in the middle), so that
                    // API routes like /api/devices/ZKTeco_192.168.1.193_4371/users
                    // continue to work and the registry can find the device.
                    _deviceId = $"ZKTeco_{ipAddress}_{port}";

                    // Initialize identity if not already set
                    if (_identity == null)
                    {
                        _identity = new DeviceIdentity
                        {
                            DeviceId = _deviceId,
                            VendorName = VendorName,
                            IpAddress = ipAddress,
                            Port = port
                        };
                    }

                    _status = DeviceStatus.Connecting;
                    RaiseConnectionEvent(DeviceStatus.Disconnected, DeviceStatus.Connecting);

                    // Create COM object for zkemkeeper
                    var zkemType = Type.GetTypeFromProgID("zkemkeeper.ZKEM");
                    if (zkemType == null)
                    {
                        _status = DeviceStatus.Error;
                        return OperationResult.Fail("zkemkeeper.ZKEM COM object not registered. Please register zkemkeeper.dll using regsvr32.");
                    }

                    _zkemkeeper = Activator.CreateInstance(zkemType);

                    // Always explicitly set commPassword — even to 0 — so that process-wide
                    // CZKEM DLL state from a previous device connection does not leak into
                    // this connection.  Omitting the call when password is absent caused
                    // device 2 to inherit device 1's CommKey and fail with error -307.
                    int commKeyInt = 0;
                    if (!string.IsNullOrEmpty(_commPassword) && _commPassword != "0")
                    {
                        if (int.TryParse(_commPassword, out var parsed))
                            commKeyInt = parsed;
                        else
                            System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Failed to parse commPassword: '{_commPassword}', using 0");
                    }

                    // Hold the process-wide lock so SetCommPassword + Connect_Net is atomic
                    // across all adapter instances (CZKEM commPassword state is process-wide).
                    bool connected;
                    lock (_globalSdkConnectLock)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Setting commPassword: {commKeyInt} (raw: '{_commPassword}')");
                        _zkemkeeper.SetCommPassword(commKeyInt);

                        // Connect to device
                        System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Connecting to {ipAddress}:{port}");
                        connected = _zkemkeeper.Connect_Net(ipAddress, port);
                    }

                    if (!connected)
                    {
                        int errorCode = 0;
                        try { _zkemkeeper.GetLastError(ref errorCode); } catch { }

                        // -307 with a non-zero CommKey: auto-retry with CommKey=0.
                        // Handles devices that were factory-reset (CommKey reverts to 0).
                        if (errorCode == -307 && commKeyInt != 0)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] -307 with CommKey={commKeyInt}, retrying with CommKey=0...");
                            bool retried;
                            lock (_globalSdkConnectLock)
                            {
                                _zkemkeeper.SetCommPassword(0);
                                retried = _zkemkeeper.Connect_Net(ipAddress, port);
                            }
                            if (retried)
                            {
                                System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Connected with CommKey=0 (device was reset to factory defaults)");
                                _commPassword = "0";
                                _status = DeviceStatus.Connected;
                                _reconnectAttempts = 0;
                                RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Connected);
                                _keepAliveTimer?.Dispose();
                                _keepAliveTimer = new Timer(KeepAliveCallback, null, KeepAliveInterval, KeepAliveInterval);
                                return OperationResult.Ok();
                            }
                        }

                        _status = DeviceStatus.Error;
                        var errorMsg = errorCode switch
                        {
                            -307 => commKeyInt != 0
                                ? $"Wrong Comm Key. The device rejected both CommKey={commKeyInt} and CommKey=0. On the device go to: Menu → Comm → Comm Pwd (or Menu → System → Comm Key) and either note the correct value, or set it to 0. Then reconnect with that value."
                                : $"Wrong Comm Key. The device rejected CommKey=0. On the device go to: Menu → Comm → Comm Pwd (or Menu → System → Comm Key) and set it to 0, or enter the correct key when connecting.",
                            -1 => "Connection failed - device may be offline or unreachable",
                            -2 => "Connection failed - invalid IP address or port",
                            _ => $"Connection failed with error code: {errorCode}"
                        };
                        var msg = $"Failed to connect to device {ipAddress}:{port}. {errorMsg}";
                        System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] {msg}");
                        RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Error, msg);
                        return OperationResult.Fail(msg);
                    }

                    _status = DeviceStatus.Connected;
                    _reconnectAttempts = 0;
                    RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Connected);

                    // Start keep-alive: lightweight ping every 3 minutes to prevent silent TCP drops
                    _keepAliveTimer?.Dispose();
                    _keepAliveTimer = new Timer(KeepAliveCallback, null, KeepAliveInterval, KeepAliveInterval);
                    System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Keep-alive started for {ipAddress}:{port}");

                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _status = DeviceStatus.Error;
                    var msg = $"Connection error to {ipAddress}:{port}. Exception: {ex.GetType().Name}: {ex.Message}. StackTrace: {ex.StackTrace}";
                    return OperationResult.Fail(msg);
                }
            }, ct);
        }

        public Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    _keepAliveTimer?.Dispose();
                    _keepAliveTimer = null;

                    if (_zkemkeeper != null)
                    {
                        _zkemkeeper.Disconnect();
                    }

                    var previousStatus = _status;
                    _status = DeviceStatus.Disconnected;
                    RaiseConnectionEvent(previousStatus, DeviceStatus.Disconnected);

                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        /// <summary>
        /// Checks if the SDK connection is still valid by querying device status.
        /// This is used to detect stale connections before operations.
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<bool>> IDeviceAdapter.IsConnectionValidAsync(CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // Check if adapter is in connected state
                    if (_status != DeviceStatus.Connected)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] IsConnectionValid: Status is {_status}, not Connected");
                        return HAL.Kernel.Results.OperationResult<bool>.Ok(false);
                    }

                    // Check if COM object exists
                    if (_zkemkeeper == null)
                    {
                        System.Diagnostics.Debug.WriteLine("[ZKTecoPushAdapter] IsConnectionValid: COM object is null");
                        return HAL.Kernel.Results.OperationResult<bool>.Ok(false);
                    }

                    // Try to query device status to verify connection is alive
                    try
                    {
                        int deviceStatus = 0;
                        bool result = _zkemkeeper.GetDeviceStatus(MACHINE_NUMBER, 1, ref deviceStatus);
                        
                        if (!result)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] IsConnectionValid: GetDeviceStatus failed");
                            return HAL.Kernel.Results.OperationResult<bool>.Ok(false);
                        }

                        return HAL.Kernel.Results.OperationResult<bool>.Ok(true);
                    }
                    catch
                    {
                        return HAL.Kernel.Results.OperationResult<bool>.Ok(false);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] IsConnectionValid: Outer exception: {ex.Message}");
                    return HAL.Kernel.Results.OperationResult<bool>.Fail(ex);
                }
            }, ct);
        }

        async Task<HAL.Kernel.Results.OperationResult> IDeviceAdapter.EnsureConnectedOrReconnectAsync(CancellationToken ct)
        {
            return await Task.Run(async () =>
            {
                try
                {
                    // Check if already valid
                    var validResult = await ((IDeviceAdapter)this).IsConnectionValidAsync(ct);
                    if (validResult.Success && validResult.Data)
                    {
                        return HAL.Kernel.Results.OperationResult.Ok();
                    }

                    // Connection is stale - try to reconnect
                    System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Connection stale, attempting reconnect...");
                    
                    // Disconnect first
                    try
                    {
                        _zkemkeeper?.Disconnect();
                    } catch { }

                    // Reconnect with stored credentials
                    if (!string.IsNullOrEmpty(_ipAddress) && _port > 0)
                    {
                        var result = await ConnectAsync(_ipAddress, _port, null, ct);
                        return result.Success
                            ? HAL.Kernel.Results.OperationResult.Ok()
                            : HAL.Kernel.Results.OperationResult.Fail(result.ErrorMessage);
                    }

                    return HAL.Kernel.Results.OperationResult.Fail("Cannot reconnect - no connection info stored");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] EnsureConnectedOrReconnect error: {ex.Message}");
                    return HAL.Kernel.Results.OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<DeviceInfo>> GetInfoAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var info = new DeviceInfo
                    {
                        Manufacturer = "ZKTeco",
                        IpAddress = _ipAddress
                    };

                    // COM interop requires string by ref for output parameters
                    string serialNumber = "";
                    try
                    {
                        if (_zkemkeeper.GetSerialNumber(MACHINE_NUMBER, out serialNumber))
                        {
                            info.SerialNumber = serialNumber;
                        }
                    }
                    catch { /* Some devices don't support this */ }

                    string mac = "";
                    try
                    {
                        if (_zkemkeeper.GetDeviceMAC(MACHINE_NUMBER, out mac))
                        {
                            info.MacAddress = mac;
                        }
                    }
                    catch { /* Some devices don't support this */ }

                    string firmware = "";
                    try
                    {
                        if (_zkemkeeper.GetFirmwareVersion(MACHINE_NUMBER, out firmware))
                        {
                            info.FirmwareVersion = firmware;
                        }
                    }
                    catch { /* Some devices don't support this */ }

                    string productCode = "";
                    try
                    {
                        if (_zkemkeeper.GetProductCode(MACHINE_NUMBER, out productCode))
                        {
                            info.Model = productCode;
                        }
                    }
                    catch { /* Some devices don't support this */ }

                    return OperationResult<DeviceInfo>.Ok(info);
                }
                catch (Exception ex)
                {
                    return OperationResult<DeviceInfo>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<int>> GetUserCountAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                return ExecuteWithReconnect(() =>
                {
                    try
                    {
                        int count = 0;
                        if (_zkemkeeper.GetDeviceStatus(MACHINE_NUMBER, ZKTecoNativePush.StatusCodes.UserCount, ref count))
                        {
                            return OperationResult<int>.Ok(count);
                        }
                        return OperationResult<int>.Fail("Failed to get user count", "CONNECT_TIMEOUT");
                    }
                    catch (Exception ex)
                    {
                        return OperationResult<int>.Fail(ex);
                    }
                }, ct).GetAwaiter().GetResult();
            }, ct);
        }

        public Task<OperationResult<int>> GetLogCountAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                return ExecuteWithReconnect(() =>
                {
                    try
                    {
                        int count = 0;
                        if (_zkemkeeper.GetDeviceStatus(MACHINE_NUMBER, ZKTecoNativePush.StatusCodes.AttLogCount, ref count))
                        {
                            return OperationResult<int>.Ok(count);
                        }
                        return OperationResult<int>.Fail("Failed to get log count", "CONNECT_TIMEOUT");
                    }
                    catch (Exception ex)
                    {
                        return OperationResult<int>.Fail(ex);
                    }
                }, ct).GetAwaiter().GetResult();
            }, ct);
        }

        public Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(CancellationToken ct = default)
        {
            return Task.Run(async () =>
            {
                var result = await ExecuteWithReconnect(() =>
                {
                    try
                    {
                        var users = new List<Person>();

                        _zkemkeeper.EnableDevice(MACHINE_NUMBER, false);

                        if (_zkemkeeper.ReadAllUserID(MACHINE_NUMBER))
                        {
                            string enrollNumber = "";
                            string name = "";
                            string password = "";
                            int privilege = 0;
                            bool enabled = false;

                            while (_zkemkeeper.SSR_GetAllUserInfo(MACHINE_NUMBER, ref enrollNumber, ref name, ref password, ref privilege, ref enabled))
                            {
                                users.Add(new Person
                                {
                                    Id = enrollNumber,
                                    Name = name,
                                    Privilege = (UserPrivilege)privilege,
                                    Enabled = enabled
                                });

                                enrollNumber = "";
                                name = "";
                                password = "";
                            }
                        }

                        _zkemkeeper.EnableDevice(MACHINE_NUMBER, true);

                        return OperationResult<IEnumerable<Person>>.Ok(users);
                    }
                    catch (Exception ex)
                    {
                        try { _zkemkeeper.EnableDevice(MACHINE_NUMBER, true); } catch { }
                        return OperationResult<IEnumerable<Person>>.Fail(ex);
                    }
                }, ct);

                if (result.Success)
                {
                    var count = result.Data is ICollection<Person> col ? col.Count : (result.Data?.Count() ?? 0);
                    if (count > 500)
                    {
                        await Task.Delay(2000, ct);
                    }
                }

                return result;
            }, ct);
        }

        public Task<OperationResult<Person>> GetUserAsync(string userId, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var name = new StringBuilder(64);
                    var password = new StringBuilder(16);
                    int privilege = 0;
                    bool enabled = false;

                    if (!int.TryParse(userId, out var enrollNumber))
                    {
                        return OperationResult<Person>.Fail("Invalid user ID");
                    }

                    if (_zkemkeeper.GetUserInfo(MACHINE_NUMBER, enrollNumber, name, password, ref privilege, ref enabled))
                    {
                        return OperationResult<Person>.Ok(new Person
                        {
                            Id = userId,
                            Name = name.ToString(),
                            Privilege = (UserPrivilege)privilege,
                            Enabled = enabled
                        });
                    }

                    return OperationResult<Person>.Fail("User not found");
                }
                catch (Exception ex)
                {
                    return OperationResult<Person>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> AddUserAsync(Person person, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    _zkemkeeper.EnableDevice(MACHINE_NUMBER, false);

                    var result = _zkemkeeper.SSR_SetUserInfo(
                        MACHINE_NUMBER,
                        person.Id,
                        person.Name ?? "",
                        "",
                        (int)person.Privilege,
                        person.Enabled);

                    _zkemkeeper.EnableDevice(MACHINE_NUMBER, true);

                    return result
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to add user");
                }
                catch (Exception ex)
                {
                    try { _zkemkeeper.EnableDevice(MACHINE_NUMBER, true); } catch { }
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> UpdateUserAsync(Person person, CancellationToken ct = default)
        {
            return AddUserAsync(person, ct);
        }

        public Task<OperationResult> DeleteUserAsync(string userId, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                var deleteResult = ExecuteWithReconnect(() =>
                {
                    try
                    {
                        _zkemkeeper.EnableDevice(MACHINE_NUMBER, false);

                        // BackupNumber 12 means delete all data for user
                        var result = _zkemkeeper.SSR_DeleteEnrollData(MACHINE_NUMBER, userId, 12);
                        if (!result)
                        {
                            // Fallback for some firmware variants.
                            try { result = _zkemkeeper.DeleteEnrollData(MACHINE_NUMBER, userId, 12); } catch { }
                        }

                        _zkemkeeper.EnableDevice(MACHINE_NUMBER, true);

                        return result
                            ? OperationResult<bool>.Ok(true)
                            : OperationResult<bool>.Fail("Failed to delete user from device");
                    }
                    catch (Exception ex)
                    {
                        try { _zkemkeeper.EnableDevice(MACHINE_NUMBER, true); } catch { }
                        return OperationResult<bool>.Fail(ex);
                    }
                }, ct).GetAwaiter().GetResult();

                return deleteResult.Success
                    ? OperationResult.Ok()
                    : OperationResult.Fail(deleteResult.ErrorMessage ?? "Failed to delete user", deleteResult.ErrorCode);
            }, ct);
        }

        public Task<OperationResult> DeleteAllUsersAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented"));
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                return ExecuteWithReconnect(() =>
                {
                    try
                    {
                        var logs = new List<AttendanceLog>();

                        _zkemkeeper.EnableDevice(MACHINE_NUMBER, false);

                        if (_zkemkeeper.ReadGeneralLogData(MACHINE_NUMBER))
                        {
                            string enrollNumber = "";
                            int verifyMode = 0, inOutMode = 0;
                            int year = 0, month = 0, day = 0, hour = 0, minute = 0, second = 0;
                            int workCode = 0;

                            while (_zkemkeeper.SSR_GetGeneralLogData(
                                MACHINE_NUMBER,
                                ref enrollNumber,
                                ref verifyMode,
                                ref inOutMode,
                                ref year,
                                ref month,
                                ref day,
                                ref hour,
                                ref minute,
                                ref second,
                                ref workCode))
                            {
                                var timestamp = new DateTime(year, month, day, hour, minute, second);

                                if (from.HasValue && timestamp < from.Value)
                                {
                                    enrollNumber = "";
                                    continue;
                                }
                                if (to.HasValue && timestamp > to.Value)
                                {
                                    enrollNumber = "";
                                    continue;
                                }

                                logs.Add(new AttendanceLog
                                {
                                    DeviceId = _deviceId,
                                    UserId = enrollNumber,
                                    Timestamp = timestamp,
                                    VerifyMode = (VerifyMode)verifyMode,
                                    State = (AttendanceState)inOutMode
                                });

                                enrollNumber = "";
                            }
                        }
                        else
                        {
                            // ReadGeneralLogData returned false — check if it's a connection
                            // error (non-zero SDK error code) which should trigger a reconnect,
                            // or simply no logs on the device (error code 0).
                            int sdkError = 0;
                            try { _zkemkeeper.GetLastError(ref sdkError); } catch { }
                            _zkemkeeper.EnableDevice(MACHINE_NUMBER, true);
                            if (sdkError != 0)
                            {
                                System.Diagnostics.Debug.WriteLine(
                                    $"[ZKTecoPushAdapter] ReadGeneralLogData failed for {_deviceId}, SDK error: {sdkError}");
                                return OperationResult<IEnumerable<AttendanceLog>>.Fail(
                                    $"Failed to read attendance logs (SDK error {sdkError}). Reconnect will be attempted.",
                                    "CONNECT_TIMEOUT");
                            }
                            // No SDK error → device genuinely has no logs
                            return OperationResult<IEnumerable<AttendanceLog>>.Ok(logs);
                        }

                        _zkemkeeper.EnableDevice(MACHINE_NUMBER, true);

                        return OperationResult<IEnumerable<AttendanceLog>>.Ok(logs);
                    }
                    catch (Exception ex)
                    {
                        try { _zkemkeeper.EnableDevice(MACHINE_NUMBER, true); } catch { }
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail(ex);
                    }
                }, ct).GetAwaiter().GetResult();
            }, ct);
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(string userId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            return Task.Run(async () =>
            {
                var result = await GetLogsAsync(from, to, ct);
                if (!result.Success)
                {
                    return result;
                }

                var filtered = new List<AttendanceLog>();
                foreach (var log in result.Data)
                {
                    if (log.UserId == userId)
                    {
                        filtered.Add(log);
                    }
                }

                return OperationResult<IEnumerable<AttendanceLog>>.Ok(filtered);
            }, ct);
        }

        public Task<OperationResult> ClearLogsAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    _zkemkeeper.EnableDevice(MACHINE_NUMBER, false);
                    var result = _zkemkeeper.ClearGLog(MACHINE_NUMBER);
                    _zkemkeeper.EnableDevice(MACHINE_NUMBER, true);

                    return result
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to clear logs");
                }
                catch (Exception ex)
                {
                    try { _zkemkeeper.EnableDevice(MACHINE_NUMBER, true); } catch { }
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(CancellationToken ct = default)
        {
            // Standalone devices typically have one door/relay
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
            // In a 64-bit host process, zkemkeeper.dll (32-bit COM) cannot be invoked directly.
            // Route through the 32-bit bridge process instead.
            if (Environment.Is64BitProcess)
                return OpenDoorViaBridgeAsync(doorId, delaySeconds, ct);

            return Task.Run(() =>
            {
                try
                {
                    // ACUnlock(MachineNumber, DoorNumber) — doorId is the relay/door number.
                    // The hold time is configured on the device. Do NOT pass delaySeconds here.
                    var result = _zkemkeeper.ACUnlock(MACHINE_NUMBER, doorId);
                    return result
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to open door — device returned false (check relay wiring or door number)");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        private async Task<OperationResult> OpenDoorViaBridgeAsync(int doorId, int delaySeconds, CancellationToken ct)
        {
            using (var bridgeClient = new ZKTecoBridgeClient())
            {
                var ready = await bridgeClient.EnsureBridgeRunningAsync();
                if (!ready)
                    return OperationResult.Fail(bridgeClient.LastErrorMessage ?? "Bridge unavailable");
                return await bridgeClient.OpenDoorAsync(_deviceId, doorId, delaySeconds, ct);
            }
        }

        public Task<OperationResult> LockDoorAsync(int doorId, CancellationToken ct = default)
        {
            if (Environment.Is64BitProcess)
                return LockDoorViaBridgeAsync(doorId, ct);

            return Task.FromResult(OperationResult.Ok());
        }

        private async Task<OperationResult> LockDoorViaBridgeAsync(int doorId, CancellationToken ct)
        {
            using (var bridgeClient = new ZKTecoBridgeClient())
            {
                var ready = await bridgeClient.EnsureBridgeRunningAsync();
                if (!ready)
                    return OperationResult.Fail(bridgeClient.LastErrorMessage ?? "Bridge unavailable");
                return await bridgeClient.LockDoorAsync(_deviceId, doorId, ct);
            }
        }

        public Task<OperationResult> UnlockDoorAsync(int doorId, CancellationToken ct = default)
        {
            return OpenDoorAsync(doorId, 0, ct);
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

        public Task<OperationResult> SyncTimeAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = _zkemkeeper.SetDeviceTime(MACHINE_NUMBER);
                    return result
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to sync time");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> RebootAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = _zkemkeeper.RestartDevice(MACHINE_NUMBER);
                    return result
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to reboot device");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = _zkemkeeper.RegEvent(MACHINE_NUMBER,
                        ZKTecoNativePush.EventMasks.OnAttTransaction |
                        ZKTecoNativePush.EventMasks.OnDoor |
                        ZKTecoNativePush.EventMasks.OnAlarm);

                    _isListening = result;

                    return result
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to start real-time events");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default)
        {
            _isListening = false;
            return Task.FromResult(OperationResult.Ok());
        }

        private void KeepAliveCallback(object state)
        {
            if (_disposed || _status != DeviceStatus.Connected || _zkemkeeper == null) return;
            if (_sdkLock.CurrentCount == 0) return;
            Task.Run(async () =>
            {
                try
                {
                    var acquired = await _sdkLock.WaitAsync(1000);
                    if (!acquired) return;
                    try
                    {
                        int y = 0, mo = 0, d = 0, h = 0, mi = 0, s = 0;
                        bool alive = _zkemkeeper.GetDeviceTime(MACHINE_NUMBER, ref y, ref mo, ref d, ref h, ref mi, ref s);
                        if (!alive)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ZKTeco] Keepalive failed {_ipAddress}");
                            try { _zkemkeeper.Disconnect(); } catch { }
                            await Task.Delay(1000);
                            _zkemkeeper.Connect_Net(_ipAddress, _port);
                        }
                    }
                    finally
                    {
                        _sdkLock.Release();
                    }
                }
                catch { }
            });
        }

        private async Task<OperationResult<T>> ExecuteWithReconnect<T>(
            Func<OperationResult<T>> sdkCall,
            CancellationToken ct)
        {
            var acquired = await _sdkLock.WaitAsync(180000, ct);
            if (!acquired)
            {
                return OperationResult<T>.Fail(
                    $"Device {_ipAddress}:{_port} SDK lock timeout after 180000ms",
                    "DEVICE_BUSY");
            }
            try
            {
                var result = sdkCall();
                if (result.Success) return result;

                var msg = (result.ErrorMessage ?? string.Empty).ToLowerInvariant();
                var code = (result.ErrorCode ?? string.Empty).ToLowerInvariant();
                bool isConnectionError =
                    code == "connect_timeout" ||
                    code == "device_offline" ||
                    code == "device_busy" ||
                    msg.Contains("timed out") ||
                    msg.Contains("timeout") ||
                    msg.Contains("connect");

                if (!isConnectionError) return result;

                System.Diagnostics.Debug.WriteLine($"[ZKTeco] Connection lost for {_ipAddress}:{_port}, reconnecting...");
                try
                {
                    try { _zkemkeeper?.Disconnect(); } catch { }
                    await Task.Delay(2000, ct);

                    // Use the same lock + always-set-CommPassword pattern as ConnectAsync
                    // to avoid process-wide CZKEM state leakage from other device adapters.
                    bool connected;
                    lock (_globalSdkConnectLock)
                    {
                        int commKeyInt = 0;
                        if (!string.IsNullOrEmpty(_commPassword) && _commPassword != "0")
                            int.TryParse(_commPassword, out commKeyInt);
                        _zkemkeeper.SetCommPassword(commKeyInt);
                        connected = _zkemkeeper != null && _zkemkeeper.Connect_Net(_ipAddress, _port);
                    }

                    if (!connected)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ZKTeco] Reconnect failed for {_ipAddress}:{_port}");
                        return result;
                    }

                    System.Diagnostics.Debug.WriteLine($"[ZKTeco] Reconnected to {_ipAddress}:{_port}, retrying...");
                    await Task.Delay(1000, ct);
                    return sdkCall();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ZKTeco] Reconnect error: {ex.Message}");
                    return result;
                }
            }
            finally
            {
                _sdkLock.Release();
            }
        }

        private async Task ReconnectAsync()
        {
            if (_reconnectAttempts >= MAX_RECONNECT || _disposed) return;
            _reconnectAttempts++;

            // Pause the timer during reconnect to avoid overlapping attempts
            _keepAliveTimer?.Change(Timeout.Infinite, Timeout.Infinite);

            try
            {
                System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Reconnect attempt {_reconnectAttempts}/{MAX_RECONNECT} for {_ipAddress}:{_port}");
                try { _zkemkeeper?.Disconnect(); } catch { }
                await Task.Delay(2000);

                var result = await ConnectAsync(_ipAddress, _port, _commPassword);
                if (result.Success)
                {
                    System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Reconnected to {_ipAddress}:{_port}");
                    // ConnectAsync resets _reconnectAttempts and restarts the timer
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Reconnect failed: {result.ErrorMessage}");
                    // Resume timer so next ping can trigger another attempt
                    _keepAliveTimer?.Change(KeepAliveInterval, KeepAliveInterval);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ZKTecoPushAdapter] Reconnect exception: {ex.Message}");
                _keepAliveTimer?.Change(KeepAliveInterval, KeepAliveInterval);
            }
        }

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

        // IAdapter implementation
        SdkDefinition IAdapter.Configuration => new SdkDefinition { Sdk = new SdkInfo { Name = "ZKTeco" } };

        Task<OperationResult> IAdapter.ConnectAsync(string ipAddress, int port, CancellationToken ct)
        {
            return ConnectAsync(ipAddress, port, ct);
        }

        Task<OperationResult> IAdapter.ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct)
        {
            string commPassword = null;
            if (options != null && options.TryGetValue("commPassword", out var pwd))
            {
                commPassword = pwd?.ToString();
            }
            return ConnectAsync(ipAddress, port, commPassword, ct);
        }

        Task<OperationResult<DeviceInfo>> IAdapter.GetDeviceInfoAsync(CancellationToken ct)
        {
            return GetInfoAsync(ct);
        }

        Task<OperationResult<T>> IAdapter.InvokeAsync<T>(string section, string operation, params object[] parameters)
        {
            // Not implemented for Push SDK
            return Task.FromResult(OperationResult<T>.Fail($"InvokeAsync not implemented for section: {section}, operation: {operation}"));
        }

        Task<OperationResult> IAdapter.InvokeAsync(string section, string operation, params object[] parameters)
        {
            // Not implemented for Push SDK
            return Task.FromResult(OperationResult.Fail($"InvokeAsync not implemented for section: {section}, operation: {operation}"));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _keepAliveTimer?.Dispose();
            _keepAliveTimer = null;
            _sdkLock?.Dispose();

            try
            {
                DisconnectAsync().Wait();
            }
            catch { }
        }
    }
}
