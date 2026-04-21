using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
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
using Microsoft.Extensions.Logging;
using KernelDeviceInfo = HAL.Kernel.Models.DeviceInfo;
using KernelResult = HAL.Kernel.Results.OperationResult;
using KernelDeviceStatus = HAL.Kernel.Enums.DeviceStatus;

namespace HAL.Adapters.ZKTeco
{
    /// <summary>
    /// ZKTeco device adapter implementing both legacy IAdapter and new IDeviceAdapter interfaces.
    /// Supports capability-based operations while maintaining backward compatibility.
    /// </summary>
    public class ZKTecoAdapter : IAdapter, IDeviceAdapter, ITimeAttendanceDevice, IAccessControlDevice, IRealTimeDevice, IExtendedDevice, IEnrollmentDevice
    {
        private readonly ILogger _logger;
        private readonly ZKTecoCapabilities _legacyCapabilities;
        private readonly Dictionary<string, ICapability> _capabilityCache;
        private DeviceIdentity _identity;
        private IntPtr _handle;
        private string _deviceId;
        private string _ipAddress;
        private int _port;
        private DeviceStatus _status;
        private bool _isListening;
        private ZKTecoNative.RealTimeEventCallback _eventCallback;
        private GCHandle _callbackHandle;
        private bool _disposed;
        
        // Bridge mode for 64-bit support
        private readonly bool _useBridge;
        private ZKTecoBridgeClient _bridgeClient;
        
        // Auto-reconnect support
        private readonly object _reconnectLock = new object();
        private int _reconnectAttempts = 0;
        private const int MaxReconnectAttempts = 3;

        // Legacy properties (IAdapter)
        public string DeviceId => _deviceId;
        public string IpAddress => _ipAddress;
        public int Port => _port;
        public string VendorName => "ZKTeco";
        public DeviceStatus Status => _status;
        public IDeviceCapabilities Capabilities => _legacyCapabilities;
        public SdkDefinition Configuration => null;
        public IntPtr Handle => _handle;
        public bool IsListening => _isListening;

        // IDeviceAdapter properties
        public DeviceIdentity Identity => _identity;
        KernelDeviceStatus IDeviceAdapter.Status => (KernelDeviceStatus)(int)_status;
        IEnumerable<ICapability> IDeviceAdapter.Capabilities => _capabilityCache.Values;

        public event EventHandler<AttendanceEvent> OnAttendance;
        public event EventHandler<AccessEvent> OnAccess;
        public event EventHandler<AlarmEvent> OnAlarm;
        public event EventHandler<DoorEvent> OnDoor;
        public event EventHandler<ConnectionEvent> OnConnection;

        public ZKTecoAdapter(ILogger<ZKTecoAdapter> logger = null)
        {
            _logger = logger;
            _legacyCapabilities = new ZKTecoCapabilities();
            _capabilityCache = new Dictionary<string, ICapability>();
            _status = DeviceStatus.Disconnected;
            
            // Check if we need to use bridge mode (64-bit process)
            _useBridge = IntPtr.Size == 8;
            if (_useBridge)
            {
                _logger?.LogInformation("ZKTecoAdapter running in bridge mode (64-bit process)");
                _bridgeClient = new ZKTecoBridgeClient();
            }
            
            InitializeCapabilities();
        }

        /// <summary>
        /// Initializes the capability definitions for this adapter.
        /// </summary>
        private void InitializeCapabilities()
        {
            // Attendance domain capabilities
            _capabilityCache[AttendanceCapabilities.AttendanceRead] = new CapabilityDefinition(
                AttendanceCapabilities.AttendanceRead, AttendanceCategories.Attendance)
            {
                Description = "Read attendance logs from device",
                Operations = new[] { "getAll", "getNew", "clear" }
            };

            _capabilityCache[AttendanceCapabilities.AttendanceUsers] = new CapabilityDefinition(
                AttendanceCapabilities.AttendanceUsers, AttendanceCategories.UserManagement)
            {
                Description = "User management operations",
                Operations = new[] { "getAll", "get", "add", "update", "delete", "deleteAll" }
            };

            _capabilityCache[AttendanceCapabilities.BiometricEnroll] = new CapabilityDefinition(
                AttendanceCapabilities.BiometricEnroll, AttendanceCategories.Biometric)
            {
                Description = "Biometric enrollment operations",
                IsSupported = false, // ZKTeco inBio doesn't support biometric enrollment
                Operations = new[] { "enroll", "getTemplate", "setTemplate", "deleteTemplate" }
            };

            // Access Control domain capabilities
            _capabilityCache[AccessControlCapabilities.DoorControl] = new CapabilityDefinition(
                AccessControlCapabilities.DoorControl, AccessControlCategories.DoorControl)
            {
                Description = "Door control operations",
                Operations = new[] { "open", "lock", "unlock", "getStatus" }
            };

            _capabilityCache[AccessControlCapabilities.AccessRules] = new CapabilityDefinition(
                AccessControlCapabilities.AccessRules, AccessControlCategories.AccessControl)
            {
                Description = "Access control rules management",
                Operations = new[] { "getAll", "add", "update", "delete" }
            };

            _capabilityCache[AccessControlCapabilities.TimeZones] = new CapabilityDefinition(
                AccessControlCapabilities.TimeZones, AccessControlCategories.AccessControl)
            {
                Description = "Time zone management",
                Operations = new[] { "getAll", "add", "update", "delete" }
            };

            _capabilityCache[AccessControlCapabilities.Alarms] = new CapabilityDefinition(
                AccessControlCapabilities.Alarms, AccessControlCategories.Security)
            {
                Description = "Alarm management",
                Operations = new[] { "getAll", "clear" }
            };

            // Device management capabilities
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
                Operations = new[] { "sync", "get", "set" }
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

        /// <summary>
        /// Checks if the device supports a specific capability.
        /// </summary>
        public bool HasCapability(string capabilityId)
        {
            return _capabilityCache.TryGetValue(capabilityId, out var cap) && cap.IsSupported;
        }

        /// <summary>
        /// Gets a specific capability definition.
        /// </summary>
        public ICapability GetCapability(string capabilityId)
        {
            _capabilityCache.TryGetValue(capabilityId, out var cap);
            return cap;
        }

        /// <summary>
        /// Explicit interface implementation for IDeviceAdapter.ConnectAsync using DeviceIdentity.
        /// </summary>
        async Task<KernelResult> IDeviceAdapter.ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options, CancellationToken ct)
        {
            if (identity == null)
                return KernelResult.Fail("DeviceIdentity cannot be null");

            _identity = identity;

            // Route based on connection type
            OperationResult result;
            if (!string.IsNullOrEmpty(identity.IpAddress))
            {
                result = await ConnectAsync(identity.IpAddress, identity.Port, options, ct);
            }
            else if (!string.IsNullOrEmpty(identity.ConnectionUri))
            {
                try
                {
                    var uri = new Uri(identity.ConnectionUri);
                    var ip = uri.Host;
                    var port = uri.Port > 0 ? uri.Port : 4370;
                    result = await ConnectAsync(ip, port, options, ct);
                }
                catch (Exception ex)
                {
                    return KernelResult.Fail($"Invalid connection URI: {ex.Message}");
                }
            }
            else if (!string.IsNullOrEmpty(identity.SerialPort))
            {
                return KernelResult.Fail("Serial port connections not supported by ZKTeco Pull SDK");
            }
            else
            {
                return KernelResult.Fail("No valid connection parameters in DeviceIdentity");
            }

            return result.Success ? KernelResult.Ok() : KernelResult.Fail(result.ErrorMessage);
        }

        /// <summary>
        /// Explicit interface implementation for IDeviceAdapter.ConnectAsync using IP/port.
        /// </summary>
        async Task<KernelResult> IDeviceAdapter.ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct)
        {
            var result = await ConnectAsync(ipAddress, port, options, ct);
            return result.Success ? KernelResult.Ok() : KernelResult.Fail(result.ErrorMessage);
        }

        /// <summary>
        /// Explicit interface implementation for IDeviceAdapter.DisconnectAsync.
        /// </summary>
        async Task<KernelResult> IDeviceAdapter.DisconnectAsync(CancellationToken ct)
        {
            var result = await DisconnectAsync(ct);
            return result.Success ? KernelResult.Ok() : KernelResult.Fail(result.ErrorMessage);
        }

        /// <summary>
        /// Explicit interface implementation for IDeviceAdapter.GetDeviceInfoAsync returning Kernel DeviceInfo.
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<KernelDeviceInfo>> IDeviceAdapter.GetDeviceInfoAsync(CancellationToken ct)
        {
            var result = await GetDeviceInfoAsync(ct);
            if (!result.Success)
            {
                return HAL.Kernel.Results.OperationResult<KernelDeviceInfo>.Fail(result.ErrorMessage);
            }

            // Convert Core DeviceInfo to Kernel DeviceInfo
            var kernelInfo = new KernelDeviceInfo
            {
                SerialNumber = result.Data.SerialNumber,
                Model = result.Data.Model,
                Manufacturer = result.Data.Manufacturer,
                FirmwareVersion = result.Data.FirmwareVersion,
                MacAddress = result.Data.MacAddress
            };

            // Store connection info in properties
            if (!string.IsNullOrEmpty(result.Data.IpAddress))
            {
                kernelInfo.SetProperty(HAL.Kernel.Models.DeviceStatistics.IpAddress, result.Data.IpAddress);
            }

            return HAL.Kernel.Results.OperationResult<KernelDeviceInfo>.Ok(kernelInfo);
        }

        /// <summary>
        /// Explicit interface implementation for IDeviceAdapter.ExecuteAsync with typed result.
        /// Routes to the appropriate legacy method based on capability and operation.
        /// </summary>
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
                _logger?.LogError(ex, "Error executing capability {Capability}.{Operation}", capabilityId, operation);
                return HAL.Kernel.Results.OperationResult<T>.Fail(ex.Message);
            }
        }

        /// <summary>
        /// Explicit interface implementation for IDeviceAdapter.ExecuteAsync without return value.
        /// </summary>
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
                _logger?.LogError(ex, "Error executing capability {Capability}.{Operation}", capabilityId, operation);
                return KernelResult.Fail(ex.Message);
            }
        }

        /// <summary>
        /// Routes capability operations to legacy methods.
        /// </summary>
        private async Task<object> ExecuteCapabilityOperationAsync(string capabilityId, string operation, IDictionary<string, object> parameters, CancellationToken ct)
        {
            parameters = parameters ?? new Dictionary<string, object>();

            switch (capabilityId)
            {
                // Attendance capabilities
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
                        case "deleteAll":
                            var delAllResult = await DeleteAllUsersAsync(ct);
                            if (!delAllResult.Success) throw new Exception(delAllResult.ErrorMessage);
                            return null;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

                // Door control capabilities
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
                        case "getStatus":
                            var doorsResult = await GetDoorsAsync(ct);
                            if (!doorsResult.Success) throw new Exception(doorsResult.ErrorMessage);
                            return doorsResult.Data;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

                // Device management capabilities
                case StandardCapabilities.DeviceInfo:
                    if (operation == "get")
                    {
                        var infoResult = await GetDeviceInfoAsync(ct);
                        if (!infoResult.Success) throw new Exception(infoResult.ErrorMessage);
                        return infoResult.Data;
                    }
                    throw new NotSupportedException($"Operation not supported: {operation}");

                case StandardCapabilities.DeviceTime:
                    switch (operation)
                    {
                        case "sync":
                            var syncResult = await SyncTimeAsync(ct);
                            if (!syncResult.Success) throw new Exception(syncResult.ErrorMessage);
                            return null;
                        case "get":
                            var getTimeResult = await GetDeviceTimeAsync(ct);
                            if (!getTimeResult.Success) throw new Exception(getTimeResult.ErrorMessage);
                            return getTimeResult.Data;
                        case "set":
                            var time = (DateTime)parameters["time"];
                            var setTimeResult = await SetDeviceTimeAsync(time, ct);
                            if (!setTimeResult.Success) throw new Exception(setTimeResult.ErrorMessage);
                            return null;
                        default:
                            throw new NotSupportedException($"Operation not supported: {operation}");
                    }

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

        private string _commPassword;

        public Task<OperationResult> ConnectAsync(CancellationToken ct = default)
        {
            return ConnectAsync(_ipAddress, _port, ct);
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, CancellationToken ct = default)
        {
            return ConnectAsync(ipAddress, port, (IDictionary<string, object>)null, ct);
        }

        public async Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct = default)
        {
            // If using bridge mode (64-bit), delegate to bridge client
            if (_useBridge)
            {
                return await ConnectViaBridgeAsync(ipAddress, port, options, ct);
            }
            
            try
            {
                // Validate architecture (32-bit only)
                if (!SdkArchitecture.ValidateArchitecture())
                {
                    _status = DeviceStatus.Error;
                    return OperationResult.Fail(SdkArchitecture.GetArchitectureErrorMessage());
                }

                _ipAddress = ipAddress;
                _port = port;
                
                // Extract commPassword from options (ZKTeco specific)
                _commPassword = null;
                if (options != null)
                {
                    if (options.TryGetValue("commPassword", out var commPwd) && commPwd != null)
                        _commPassword = commPwd.ToString();
                    else if (options.TryGetValue("password", out var pwd) && pwd != null)
                        _commPassword = pwd.ToString();
                }
                
                _deviceId = $"ZKTeco_{ipAddress}_{port}";
                _reconnectAttempts = 0; // Reset reconnect counter on new connection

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

                // Build connection string with extended timeout (60 seconds)
                var connectionString = $"protocol=TCP,ipaddress={ipAddress},port={port},timeout=60000";

                // Append all options to connection string
                if (options != null)
                {
                    foreach (var opt in options)
                    {
                        if (opt.Key == "ipAddress" || opt.Key == "port")
                            continue;
                        // Add commPassword as password for ZKTeco SDK compatibility
                        if (opt.Key == "commPassword" && !string.IsNullOrEmpty(opt.Value?.ToString()))
                        {
                            connectionString += $",password={opt.Value}";
                        }
                        else if (!string.IsNullOrEmpty(opt.Value?.ToString()))
                        {
                            connectionString += $",{opt.Key}={opt.Value}";
                        }
                    }
                }

                _logger?.LogInformation("Connecting to ZKTeco device at {IP}:{Port} with CommPassword: {HasPwd}", ipAddress, port, !string.IsNullOrEmpty(_commPassword));
                
                // Use cancellation token registration
                using (ct.Register(() => { 
                    _logger?.LogWarning("Connection cancelled by token"); 
                }))
                {
                    _handle = ZKTecoNative.Connect(connectionString);
                }

                if (_handle == IntPtr.Zero)
                {
                    _status = DeviceStatus.Error;
                    var errorMsg = GetLastError();
                    RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Error, errorMsg);
                    return OperationResult.Fail($"Failed to connect to device: {errorMsg}");
                }

                _status = DeviceStatus.Connected;
                RaiseConnectionEvent(DeviceStatus.Connecting, DeviceStatus.Connected);

                _logger?.LogInformation("Connected to ZKTeco device at {IP}:{Port}", ipAddress, port);
                return OperationResult.Ok();
            }
            catch (OperationCanceledException)
            {
                _status = DeviceStatus.Disconnected;
                _logger?.LogWarning("Connection operation cancelled");
                return OperationResult.Fail("Connection cancelled");
            }
            catch (Exception ex)
            {
                _status = DeviceStatus.Error;
                _logger?.LogError(ex, "Error connecting to device");
                return OperationResult.Fail(ex);
            }
        }

        #region Bridge Mode (64-bit support)

        private async Task<OperationResult> ConnectViaBridgeAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct)
        {
            try
            {
                _logger?.LogInformation("Connecting via ZKTeco Bridge...");
                _logger?.LogInformation("Expected bridge location: {Path}", ZKTecoBridgeClient.GetBridgePath());
                
                // Ensure bridge is running
                var bridgeReady = await _bridgeClient.EnsureBridgeRunningAsync();
                if (!bridgeReady)
                {
                    _status = DeviceStatus.Error;
                    var errorMsg = _bridgeClient.LastErrorMessage ?? "Unknown error";
                    var bridgePath = ZKTecoBridgeClient.GetBridgePath();
                    var bridgeWorkingDir = ZKTecoBridgeClient.GetBridgeWorkingDirectory();
                    _logger?.LogError("Failed to start ZKTeco Bridge: {Error}. Path: {Path}, WorkingDir: {WorkingDir}", errorMsg, bridgePath, bridgeWorkingDir);
                    return OperationResult.Fail($"Failed to start ZKTeco Bridge: {errorMsg}. Make sure HAL.ZKTecoBridge.exe exists at: {bridgePath} (working directory: {bridgeWorkingDir})");
                }

                _ipAddress = ipAddress;
                _port = port;
                _commPassword = options != null && options.TryGetValue("commPassword", out var pwd) ? pwd?.ToString() : null;
                _deviceId = $"ZKTeco_{ipAddress}_{port}";
                _reconnectAttempts = 0; // Reset reconnect counter on new connection
                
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
                
                var result = await _bridgeClient.ConnectAsync(_deviceId, ipAddress, port, options?.ToDictionary(k => k.Key, v => v.Value));
                
                if (result.Success)
                {
                    _status = DeviceStatus.Connected;
                    _logger?.LogInformation("Connected to ZKTeco device via bridge at {IP}:{Port}", ipAddress, port);
                }
                else
                {
                    _status = DeviceStatus.Error;
                }
                
                return result;
            }
            catch (Exception ex)
            {
                _status = DeviceStatus.Error;
                _logger?.LogError(ex, "Error connecting via bridge");
                return OperationResult.Fail(ex);
            }
        }

        private async Task<OperationResult<IEnumerable<Person>>> GetUsersViaBridgeAsync(CancellationToken ct)
        {
            _logger?.LogInformation("[ZKTecoAdapter] GetUsersViaBridgeAsync - DeviceId: {DeviceId}, IP: {IP}, Port: {Port}, HasCommPassword: {HasPwd}", 
                _deviceId, _ipAddress, _port, !string.IsNullOrEmpty(_commPassword));
            
            // Step 1: Ensure bridge is running
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
            {
                _logger?.LogError("[ZKTecoAdapter] Bridge health check failed: {Error}", healthResult.ErrorMessage);
                return OperationResult<IEnumerable<Person>>.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            }
            
            // Step 2: Try to get users
            _logger?.LogInformation("[ZKTecoAdapter] Calling GetUsers for device {DeviceId}...", _deviceId);
            var result = await _bridgeClient.GetUsersAsync(_deviceId, ct);
            
            // Step 3: If device not connected, try to reconnect
            if (!result.Success && (result.ErrorMessage?.Contains("not connected") == true || result.ErrorMessage?.Contains("not found") == true))
            {
                _logger?.LogWarning("[ZKTecoAdapter] Device {DeviceId} not connected in bridge, attempting reconnect...", _deviceId);
                _logger?.LogInformation("[ZKTecoAdapter] Reconnect info - IP: {IP}, Port: {Port}, HasCommPassword: {HasPwd}", 
                    _ipAddress, _port, !string.IsNullOrEmpty(_commPassword));
                
                if (string.IsNullOrEmpty(_ipAddress) || _port == 0)
                {
                    _logger?.LogError("[ZKTecoAdapter] Cannot reconnect - no connection info stored. Device needs to be reconnected.");
                    return OperationResult<IEnumerable<Person>>.Fail("Device not connected. Please reconnect the device.");
                }
                
                var reconnectResult = await ReconnectToBridgeAsync(ct);
                if (!reconnectResult.Success)
                {
                    return OperationResult<IEnumerable<Person>>.Fail($"Device disconnected and reconnect failed: {reconnectResult.ErrorMessage}");
                }
                
                // Retry GetUsers after reconnect
                _logger?.LogInformation("[ZKTecoAdapter] Retrying GetUsers after reconnect...");
                result = await _bridgeClient.GetUsersAsync(_deviceId, ct);
            }
            
            return result;
        }
        
        /// <summary>
        /// Reconnects the device to the bridge using stored connection info.
        /// </summary>
        private async Task<OperationResult> ReconnectToBridgeAsync(CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_ipAddress) || _port == 0)
            {
                return OperationResult.Fail("No connection info available for reconnect");
            }
            
            _logger?.LogInformation("[ZKTecoAdapter] Reconnecting to bridge - IP: {IP}, Port: {Port}", _ipAddress, _port);
            
            var options = new Dictionary<string, object>();
            if (!string.IsNullOrEmpty(_commPassword))
                options["commPassword"] = _commPassword;
            
            var result = await _bridgeClient.ConnectAsync(_deviceId, _ipAddress, _port, options);
            
            if (result.Success)
            {
                _logger?.LogInformation("[ZKTecoAdapter] Reconnect successful for device {DeviceId}", _deviceId);
                _status = DeviceStatus.Connected;
            }
            else
            {
                _logger?.LogError("[ZKTecoAdapter] Reconnect failed for device {DeviceId}: {Error}", _deviceId, result.ErrorMessage);
                _status = DeviceStatus.Error;
            }
            
            return result;
        }

        private async Task<OperationResult> AddUserViaBridgeAsync(Person person, CancellationToken ct)
        {
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
                return OperationResult.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            return await _bridgeClient.AddUserAsync(_deviceId, person);
        }

        private async Task<OperationResult> UpdateUserViaBridgeAsync(Person person, CancellationToken ct)
        {
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
                return OperationResult.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            return await _bridgeClient.UpdateUserAsync(_deviceId, person);
        }

        private async Task<OperationResult> DeleteUserViaBridgeAsync(string userId, CancellationToken ct)
        {
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
                return OperationResult.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            return await _bridgeClient.DeleteUserAsync(_deviceId, userId);
        }

        private async Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsViaBridgeAsync(DateTime? start, DateTime? end, CancellationToken ct)
        {
            _logger?.LogInformation("[ZKTecoAdapter] GetLogsViaBridgeAsync - DeviceId: {DeviceId}, IP: {IP}, Port: {Port}", 
                _deviceId, _ipAddress, _port);
            
            // Step 1: Ensure bridge is running
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
            {
                _logger?.LogError("[ZKTecoAdapter] Bridge health check failed: {Error}", healthResult.ErrorMessage);
                return OperationResult<IEnumerable<AttendanceLog>>.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            }
            
            // Step 2: Try to get attendance logs
            _logger?.LogInformation("[ZKTecoAdapter] Calling GetAttendance for device {DeviceId}...", _deviceId);
            var result = await _bridgeClient.GetAttendanceAsync(_deviceId, start, end);
            
            // Step 3: If device not connected, try to reconnect
            if (!result.Success && (result.ErrorMessage?.Contains("not connected") == true || result.ErrorMessage?.Contains("not found") == true))
            {
                _logger?.LogWarning("[ZKTecoAdapter] Device {DeviceId} not connected in bridge, attempting reconnect...", _deviceId);
                
                if (string.IsNullOrEmpty(_ipAddress) || _port == 0)
                {
                    _logger?.LogError("[ZKTecoAdapter] Cannot reconnect - no connection info stored. Device needs to be reconnected.");
                    return OperationResult<IEnumerable<AttendanceLog>>.Fail("Device not connected. Please reconnect the device.");
                }
                
                var reconnectResult = await ReconnectToBridgeAsync(ct);
                if (!reconnectResult.Success)
                {
                    return OperationResult<IEnumerable<AttendanceLog>>.Fail($"Device disconnected and reconnect failed: {reconnectResult.ErrorMessage}");
                }
                
                // Retry GetAttendance after reconnect
                _logger?.LogInformation("[ZKTecoAdapter] Retrying GetAttendance after reconnect...");
                result = await _bridgeClient.GetAttendanceAsync(_deviceId, start, end);
            }
            
            if (result.Success && result.Data != null)
            {
                var logs = result.Data.Select(a => new AttendanceLog
                {
                    UserId = a.UserId,
                    Timestamp = a.Timestamp,
                    State = a.State,
                    VerifyMode = a.VerifyMode
                });
                return OperationResult<IEnumerable<AttendanceLog>>.Ok(logs);
            }
            return OperationResult<IEnumerable<AttendanceLog>>.Fail(result.ErrorMessage, result.ErrorCode);
        }

        private async Task<OperationResult> SyncTimeViaBridgeAsync(CancellationToken ct)
        {
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
                return OperationResult.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            return await _bridgeClient.SyncTimeAsync(_deviceId);
        }

        private async Task<OperationResult<DeviceInfo>> GetDeviceInfoViaBridgeAsync(CancellationToken ct)
        {
            _logger?.LogInformation("[ZKTecoAdapter] GetDeviceInfoViaBridgeAsync - Checking bridge health...");
            var healthResult = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!healthResult.Success)
            {
                _logger?.LogError("[ZKTecoAdapter] Bridge health check failed: {Error}", healthResult.ErrorMessage);
                return OperationResult<DeviceInfo>.Fail($"Bridge unavailable: {healthResult.ErrorMessage}");
            }
            _logger?.LogInformation("[ZKTecoAdapter] Bridge is alive, calling GetDeviceInfo...");
            return await _bridgeClient.GetDeviceInfoAsync(_deviceId);
        }

        #endregion

        private string GetLastError()
        {
            try
            {
                // If we have a valid handle, use SDK's PullLastError
                if (_handle != IntPtr.Zero)
                {
                    var errorBuffer = new StringBuilder(256);
                    var result = ZKTecoNative.PullLastError(_handle, errorBuffer, errorBuffer.Capacity);
                    if (result >= 0 && errorBuffer.Length > 0)
                    {
                        return errorBuffer.ToString();
                    }
                }

                // Fall back to Win32 error
                var win32Error = Marshal.GetLastWin32Error();
                switch (win32Error)
                {
                    case 0:
                        return "Connection refused or device not responding";
                    case 10060:
                        return "Connection timed out - check IP address and network";
                    case 10061:
                        return "Connection refused - device may be offline or port blocked";
                    case 10065:
                        return "No route to host - check network configuration";
                    default:
                        return $"Connection failed (Error {win32Error})";
                }
            }
            catch (Exception ex)
            {
                return $"Error getting last error: {ex.Message}";
            }
        }

        #region Auto-Reconnect Support

        /// <summary>
        /// Checks if the connection is still valid by querying device status.
        /// </summary>
        private bool IsConnectionValid()
        {
            if (_handle == IntPtr.Zero || _status != DeviceStatus.Connected)
                return false;

            try
            {
                // Try to get device time as a lightweight health check
                var bufferPtr = IntPtr.Zero;
                var result = ZKTecoNative.GetDeviceParam(_handle, ref bufferPtr, 256, "DateTime");
                if (bufferPtr != IntPtr.Zero)
                    ZKTecoNative.FreeData(bufferPtr);
                
                return result >= 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Ensures connection is valid, attempting auto-reconnect if needed.
        /// Returns true if connection is valid (either originally or after reconnect).
        /// </summary>
        private async Task<OperationResult> EnsureConnectedAsync(CancellationToken ct = default)
        {
            // Check if already connected
            if (IsConnectionValid())
            {
                _reconnectAttempts = 0; // Reset counter on successful connection
                return OperationResult.Ok();
            }

            lock (_reconnectLock)
            {
                // Double-check after acquiring lock
                if (IsConnectionValid())
                    return OperationResult.Ok();

                if (_reconnectAttempts >= MaxReconnectAttempts)
                {
                    _logger?.LogError("Max reconnection attempts ({MaxAttempts}) exceeded for device {DeviceId}", 
                        MaxReconnectAttempts, _deviceId);
                    return OperationResult.Fail($"Connection lost and max reconnection attempts ({MaxReconnectAttempts}) exceeded. Please reconnect manually.");
                }

                _reconnectAttempts++;
                _logger?.LogWarning("Connection lost for device {DeviceId}, attempting auto-reconnect (attempt {Attempt}/{MaxAttempts})", 
                    _deviceId, _reconnectAttempts, MaxReconnectAttempts);
            }

            // Perform reconnect
            try
            {
                // Disconnect first to clean up
                if (_handle != IntPtr.Zero)
                {
                    try { ZKTecoNative.Disconnect(_handle); } catch { }
                    _handle = IntPtr.Zero;
                }

                // Reconnect with stored credentials
                var options = new Dictionary<string, object>();
                if (!string.IsNullOrEmpty(_commPassword))
                    options["password"] = _commPassword;

                var result = await ConnectAsync(_ipAddress, _port, options, ct);
                
                if (result.Success)
                {
                    _logger?.LogInformation("Auto-reconnect successful for device {DeviceId}", _deviceId);
                    _reconnectAttempts = 0; // Reset counter on successful reconnect
                    return OperationResult.Ok();
                }
                else
                {
                    _logger?.LogError("Auto-reconnect failed for device {DeviceId}: {Error}", 
                        _deviceId, result.ErrorMessage);
                    return OperationResult.Fail($"Connection lost. Auto-reconnect failed: {result.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Exception during auto-reconnect for device {DeviceId}", _deviceId);
                return OperationResult.Fail($"Connection lost. Auto-reconnect error: {ex.Message}");
            }
        }

        #endregion

        #region IDeviceAdapter Connection Validation

        Task<HAL.Kernel.Results.OperationResult<bool>> IDeviceAdapter.IsConnectionValidAsync(CancellationToken ct)
        {
            // For bridge mode, just check status - the bridge maintains the connection
            // For direct mode, check native handle
            bool isValid = _useBridge 
                ? _status == DeviceStatus.Connected 
                : IsConnectionValid();
            
            return Task.FromResult(HAL.Kernel.Results.OperationResult<bool>.Ok(isValid));
        }

        async Task<HAL.Kernel.Results.OperationResult> IDeviceAdapter.EnsureConnectedOrReconnectAsync(CancellationToken ct)
        {
            // For bridge mode
            if (_useBridge)
            {
                var validResult = await ((IDeviceAdapter)this).IsConnectionValidAsync(ct);
                if (validResult.Success && validResult.Data)
                {
                    return HAL.Kernel.Results.OperationResult.Ok();
                }
                
                // Try to reconnect via bridge
                var result = await ReconnectToBridgeAsync(ct);
                return result.Success
                    ? HAL.Kernel.Results.OperationResult.Ok()
                    : HAL.Kernel.Results.OperationResult.Fail(result.ErrorMessage);
            }
            
            // Direct mode - use existing EnsureConnectedAsync
            var directResult = await EnsureConnectedAsync(ct);
            return directResult.Success
                ? HAL.Kernel.Results.OperationResult.Ok()
                : HAL.Kernel.Results.OperationResult.Fail(directResult.ErrorMessage);
        }

        #endregion

        public Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    if (_handle != IntPtr.Zero)
                    {
                        if (_isListening)
                        {
                            ZKTecoNative.StopRTLog(_handle);
                            _isListening = false;
                        }

                        ZKTecoNative.Disconnect(_handle);
                        _handle = IntPtr.Zero;
                    }

                    if (_callbackHandle.IsAllocated)
                    {
                        _callbackHandle.Free();
                    }

                    var previousStatus = _status;
                    _status = DeviceStatus.Disconnected;
                    RaiseConnectionEvent(previousStatus, DeviceStatus.Disconnected);

                    _logger?.LogInformation("Disconnected from device {DeviceId}", _deviceId);
                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error disconnecting from device");
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<DeviceInfo>> GetInfoAsync(CancellationToken ct = default)
        {
            return GetDeviceInfoAsync(ct);
        }

        public async Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return await GetDeviceInfoViaBridgeAsync(ct);
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceParam(
                        _handle,
                        ref bufferPtr,
                        4096,
                        "~SerialNumber,MAC,FirmwareVersion,ProductName");

                    if (result <= 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<DeviceInfo>.Fail("Failed to get device info");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    var info = ParseDeviceInfo(data);
                    info.IpAddress = _ipAddress;

                    return OperationResult<DeviceInfo>.Ok(info);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error getting device info");
                    return OperationResult<DeviceInfo>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<T>> InvokeAsync<T>(string section, string operation, params object[] parameters)
        {
            return Task.FromResult(OperationResult<T>.Fail("Direct invoke not supported in typed adapter"));
        }

        public Task<OperationResult> InvokeAsync(string section, string operation, params object[] parameters)
        {
            return Task.FromResult(OperationResult.Fail("Direct invoke not supported in typed adapter"));
        }

        public Task<OperationResult> SyncTimeAsync(CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return SyncTimeViaBridgeAsync(ct);
            }
            
            return Task.Run(() =>
            {
                try
                {
                    var now = DateTime.Now;
                    var timeStr = $"DateTime={now:yyyy-MM-dd HH:mm:ss}";
                    var result = ZKTecoNative.SetDeviceParam(_handle, timeStr);

                    return result >= 0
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
            if (_useBridge)
                return _bridgeClient.RebootAsync(_deviceId);

            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.Restart,
                        0, 0, 0, 0, string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to reboot device");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        #region User Management

        public async Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return await GetUsersViaBridgeAsync(ct);
            }
            
            // Ensure connection is valid (with auto-reconnect)
            var connectionResult = await EnsureConnectedAsync(ct);
            if (!connectionResult.Success)
            {
                return OperationResult<IEnumerable<Person>>.Fail(connectionResult.ErrorMessage);
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    // First get the count to calculate proper buffer size
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        ZKTecoNative.Tables.User,
                        string.Empty,
                        string.Empty);

                    if (count < 0)
                    {
                        return OperationResult<IEnumerable<Person>>.Fail($"Failed to get user count: {GetLastError()}");
                    }

                    if (count == 0)
                    {
                        return OperationResult<IEnumerable<Person>>.Ok(new List<Person>());
                    }

                    // Calculate buffer size: ~200 bytes per user record, minimum 4KB
                    var bufferSize = Math.Max(count * 200, 4096);

                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        bufferSize,
                        ZKTecoNative.Tables.User,
                        "CardNo,Pin,Name,Privilege,Password",
                        string.Empty,
                        string.Empty);

                    if (result < 0)
                    {
                        return OperationResult<IEnumerable<Person>>.Fail($"Failed to get users: {GetLastError()}");
                    }

                    var users = new List<Person>();

                    if (bufferPtr != IntPtr.Zero)
                    {
                        var data = Marshal.PtrToStringAnsi(bufferPtr);
                        ZKTecoNative.FreeData(bufferPtr);

                        users = ParseUsers(data);
                    }

                    return OperationResult<IEnumerable<Person>>.Ok(users);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error getting users");
                    return OperationResult<IEnumerable<Person>>.Fail(ex);
                }
            }, ct);
        }

        public async Task<OperationResult<Person>> GetUserAsync(string userId, CancellationToken ct = default)
        {
            if (_useBridge)
            {
                // Bridge mode doesn't have individual GetUser, get all and filter
                var usersResult = await _bridgeClient.GetUsersAsync(_deviceId, ct);
                if (!usersResult.Success)
                    return OperationResult<Person>.Fail(usersResult.ErrorMessage);
                
                var user = usersResult.Data?.FirstOrDefault(u => u.Id == userId);
                if (user == null)
                    return OperationResult<Person>.Fail($"User not found: {userId}");
                
                return OperationResult<Person>.Ok(user);
            }
            
            // Ensure connection is valid (with auto-reconnect)
            var connectionResult = await EnsureConnectedAsync(ct);
            if (!connectionResult.Success)
            {
                return OperationResult<Person>.Fail(connectionResult.ErrorMessage);
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        0,
                        ZKTecoNative.Tables.User,
                        "CardNo,Pin,Name,Privilege,Password",
                        $"Pin={userId}",
                        string.Empty);

                    if (result < 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<Person>.Fail($"User not found: {userId}");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    var users = ParseUsers(data);
                    if (users.Count == 0)
                    {
                        return OperationResult<Person>.Fail($"User not found: {userId}");
                    }

                    return OperationResult<Person>.Ok(users[0]);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error getting user {UserId}", userId);
                    return OperationResult<Person>.Fail(ex);
                }
            }, ct);
        }

        public async Task<OperationResult> AddUserAsync(Person person, CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return await AddUserViaBridgeAsync(person, ct);
            }
            
            // Ensure connection is valid (with auto-reconnect)
            var connectionResult = await EnsureConnectedAsync(ct);
            if (!connectionResult.Success)
            {
                return connectionResult;
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    var data = $"CardNo={person.CardNumber}\tPin={person.Id}\tName={person.Name}\tPrivilege={(int)person.Privilege}";
                    var result = ZKTecoNative.SetDeviceData(
                        _handle,
                        ZKTecoNative.Tables.User,
                        data,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to add user");
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error adding user {UserId}", person.Id);
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public async Task<OperationResult> UpdateUserAsync(Person person, CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return await UpdateUserViaBridgeAsync(person, ct);
            }
            return await AddUserAsync(person, ct);
        }

        public async Task<OperationResult> DeleteUserAsync(string userId, CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return await DeleteUserViaBridgeAsync(userId, ct);
            }
            
            // Ensure connection is valid (with auto-reconnect)
            var connectionResult = await EnsureConnectedAsync(ct);
            if (!connectionResult.Success)
            {
                return connectionResult;
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.DeleteDeviceData(
                        _handle,
                        ZKTecoNative.Tables.User,
                        $"Pin={userId}",
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to delete user");
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error deleting user {UserId}", userId);
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> DeleteAllUsersAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.DeleteDeviceData(
                        _handle,
                        ZKTecoNative.Tables.User,
                        string.Empty,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to delete all users");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public async Task<OperationResult<int>> GetUserCountAsync(CancellationToken ct = default)
        {
            // In bridge mode (64-bit process), the native SDK handle is not used.
            // Counts must be retrieved via the bridge so the UI doesn't show 0.
            if (_useBridge)
            {
                var usersResult = await GetUsersViaBridgeAsync(ct);
                if (usersResult.Success && usersResult.Data != null)
                {
                    return OperationResult<int>.Ok(usersResult.Data.Count());
                }

                return OperationResult<int>.Fail(usersResult.ErrorMessage ?? "Failed to get users from bridge", usersResult.ErrorCode);
            }

            return await Task.Run(() =>
            {
                try
                {
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        ZKTecoNative.Tables.User,
                        string.Empty,
                        string.Empty);

                    return OperationResult<int>.Ok(count);
                }
                catch (Exception ex)
                {
                    return OperationResult<int>.Fail(ex);
                }
            }, ct);
        }

        #endregion

        #region Attendance Logs

        public async Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default)
        {
            if (_useBridge)
            {
                return await GetLogsViaBridgeAsync(from, to, ct);
            }
            
            // Ensure connection is valid (with auto-reconnect)
            var connectionResult = await EnsureConnectedAsync(ct);
            if (!connectionResult.Success)
            {
                return OperationResult<IEnumerable<AttendanceLog>>.Fail(connectionResult.ErrorMessage);
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    var filter = BuildDateFilter(from, to);

                    // First get the count to calculate proper buffer size
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        ZKTecoNative.Tables.Transaction,
                        filter,
                        string.Empty);

                    if (count < 0)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail($"Failed to get log count: {GetLastError()}");
                    }

                    if (count == 0)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Ok(new List<AttendanceLog>());
                    }

                    // Calculate buffer size: ~100 bytes per log record, minimum 4KB
                    var bufferSize = Math.Max(count * 100, 4096);

                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        bufferSize,
                        ZKTecoNative.Tables.Transaction,
                        "CardNo,Pin,Verified,Time_second,Status",
                        filter,
                        string.Empty);

                    if (result < 0)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail($"Failed to get logs: {GetLastError()}");
                    }

                    var logs = new List<AttendanceLog>();

                    if (bufferPtr != IntPtr.Zero)
                    {
                        var data = Marshal.PtrToStringAnsi(bufferPtr);
                        ZKTecoNative.FreeData(bufferPtr);

                        logs = ParseAttendanceLogs(data);
                    }

                    return OperationResult<IEnumerable<AttendanceLog>>.Ok(logs);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error getting logs");
                    return OperationResult<IEnumerable<AttendanceLog>>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(
            string userId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var filter = $"Pin={userId}";
                    if (from.HasValue || to.HasValue)
                    {
                        filter += "," + BuildDateFilter(from, to);
                    }

                    // First get the count to calculate proper buffer size
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        ZKTecoNative.Tables.Transaction,
                        filter,
                        string.Empty);

                    if (count < 0)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail($"Failed to get log count: {GetLastError()}");
                    }

                    if (count == 0)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Ok(new List<AttendanceLog>());
                    }

                    // Calculate buffer size: ~100 bytes per log record, minimum 4KB
                    var bufferSize = Math.Max(count * 100, 4096);

                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        bufferSize,
                        ZKTecoNative.Tables.Transaction,
                        "CardNo,Pin,Verified,Time_second,Status",
                        filter,
                        string.Empty);

                    if (result < 0)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail($"Failed to get logs: {GetLastError()}");
                    }

                    var logs = new List<AttendanceLog>();

                    if (bufferPtr != IntPtr.Zero)
                    {
                        var data = Marshal.PtrToStringAnsi(bufferPtr);
                        ZKTecoNative.FreeData(bufferPtr);

                        logs = ParseAttendanceLogs(data);
                    }

                    return OperationResult<IEnumerable<AttendanceLog>>.Ok(logs);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error getting logs for user {UserId}", userId);
                    return OperationResult<IEnumerable<AttendanceLog>>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> ClearLogsAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.DeleteDeviceData(
                        _handle,
                        ZKTecoNative.Tables.Transaction,
                        string.Empty,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to clear logs");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public async Task<OperationResult<int>> GetLogCountAsync(CancellationToken ct = default)
        {
            // In bridge mode (64-bit process), the native SDK handle is not used.
            // Counts must be retrieved via the bridge so the UI doesn't show 0.
            if (_useBridge)
            {
                var logsResult = await GetLogsViaBridgeAsync(null, null, ct);
                if (logsResult.Success && logsResult.Data != null)
                {
                    return OperationResult<int>.Ok(logsResult.Data.Count());
                }

                return OperationResult<int>.Fail(logsResult.ErrorMessage ?? "Failed to get attendance logs from bridge", logsResult.ErrorCode);
            }

            return await Task.Run(() =>
            {
                try
                {
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        ZKTecoNative.Tables.Transaction,
                        string.Empty,
                        string.Empty);

                    return OperationResult<int>.Ok(count);
                }
                catch (Exception ex)
                {
                    return OperationResult<int>.Fail(ex);
                }
            }, ct);
        }

        #endregion

        #region Door Control

        public Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<IEnumerable<Door>>.Ok(new List<Door>
            {
                new Door { Id = 1, Name = "Door 1" },
                new Door { Id = 2, Name = "Door 2" },
                new Door { Id = 3, Name = "Door 3" },
                new Door { Id = 4, Name = "Door 4" }
            }));
        }

        public Task<OperationResult<Door>> GetDoorAsync(int doorId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<Door>.Ok(new Door { Id = doorId, Name = $"Door {doorId}" }));
        }

        public Task<OperationResult> OpenDoorAsync(int doorId, int delaySeconds = 5, CancellationToken ct = default)
        {
            if (_useBridge)
                return OpenDoorViaBridgeAsync(doorId, delaySeconds, ct);

            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.Output,
                        doorId,
                        1,
                        delaySeconds,
                        0,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to open door");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        private async Task<OperationResult> OpenDoorViaBridgeAsync(int doorId, int delaySeconds, CancellationToken ct)
        {
            var health = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!health.Success)
                return OperationResult.Fail($"Bridge unavailable: {health.ErrorMessage}");
            return await _bridgeClient.OpenDoorAsync(_deviceId, doorId, delaySeconds, ct);
        }

        public Task<OperationResult> LockDoorAsync(int doorId, CancellationToken ct = default)
        {
            if (_useBridge)
                return LockDoorViaBridgeAsync(doorId, ct);

            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.EnableNormal,
                        doorId,
                        0,
                        0,
                        0,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to lock door");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        private async Task<OperationResult> LockDoorViaBridgeAsync(int doorId, CancellationToken ct)
        {
            var health = await _bridgeClient.EnsureBridgeAliveAsync();
            if (!health.Success)
                return OperationResult.Fail($"Bridge unavailable: {health.ErrorMessage}");
            return await _bridgeClient.LockDoorAsync(_deviceId, doorId, ct);
        }

        public Task<OperationResult> UnlockDoorAsync(int doorId, CancellationToken ct = default)
        {
            if (_useBridge)
                return OpenDoorViaBridgeAsync(doorId, 0, ct); // unlock = open with no auto-close delay

            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.EnablePassage,
                        doorId,
                        0,
                        0,
                        0,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to unlock door");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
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

        #region Biometrics

        public Task<OperationResult> SetBiometricAsync(string userId, BiometricTemplate template, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented in Pull SDK"));
        }

        public Task<OperationResult<BiometricTemplate>> GetBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<BiometricTemplate>.Fail("Not implemented in Pull SDK"));
        }

        public Task<OperationResult<IEnumerable<BiometricTemplate>>> GetAllBiometricsAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<IEnumerable<BiometricTemplate>>.Ok(new List<BiometricTemplate>()));
        }

        public Task<OperationResult> DeleteBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented in Pull SDK"));
        }

        public Task<OperationResult> DeleteAllBiometricsAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Not implemented in Pull SDK"));
        }

        #endregion

        #region Real-Time Events

        public async Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default)
        {
            if (_useBridge)
            {
                var bridgeReady = await _bridgeClient.EnsureBridgeRunningAsync();
                if (!bridgeReady)
                {
                    var errorMsg = _bridgeClient.LastErrorMessage ?? "Failed to start bridge";
                    return OperationResult.Fail($"Cannot start real-time events: {errorMsg}");
                }
                
                var result = await _bridgeClient.StartRealTimeEventsAsync(_deviceId);
                if (result.Success)
                {
                    _isListening = true;
                }
                return result;
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    _eventCallback = OnRealTimeEvent;
                    _callbackHandle = GCHandle.Alloc(_eventCallback);

                    var result = ZKTecoNative.SetRTLogCallback(_handle, _eventCallback);
                    if (result < 0)
                    {
                        return OperationResult.Fail("Failed to set event callback");
                    }

                    result = ZKTecoNative.StartRTLog(_handle);
                    if (result < 0)
                    {
                        return OperationResult.Fail("Failed to start real-time events");
                    }

                    _isListening = true;
                    _logger?.LogInformation("Started real-time events for device {DeviceId}", _deviceId);

                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error starting real-time events");
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public async Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default)
        {
            if (_useBridge)
            {
                var result = await _bridgeClient.StopRealTimeEventsAsync(_deviceId);
                if (result.Success)
                {
                    _isListening = false;
                }
                return result;
            }
            
            return await Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.StopRTLog(_handle);
                    _isListening = false;

                    if (_callbackHandle.IsAllocated)
                    {
                        _callbackHandle.Free();
                    }

                    _logger?.LogInformation("Stopped real-time events for device {DeviceId}", _deviceId);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to stop real-time events");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        private void OnRealTimeEvent(IntPtr handle, int eventType, string data)
        {
            try
            {
                _logger?.LogDebug("Received event: Type={Type}, Data={Data}", eventType, data);

                switch (eventType)
                {
                    case ZKTecoNative.EventTypes.Verify:
                        var attendanceEvent = ParseAttendanceEvent(data);
                        attendanceEvent.DeviceId = _deviceId;
                        OnAttendance?.Invoke(this, attendanceEvent);
                        break;

                    case ZKTecoNative.EventTypes.DoorSensor:
                        var doorEvent = ParseDoorEvent(data);
                        doorEvent.DeviceId = _deviceId;
                        OnDoor?.Invoke(this, doorEvent);
                        break;

                    case ZKTecoNative.EventTypes.Auxiliary:
                        var alarmEvent = ParseAlarmEvent(data);
                        alarmEvent.DeviceId = _deviceId;
                        OnAlarm?.Invoke(this, alarmEvent);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error processing real-time event");
            }
        }

        #endregion

        #region Parsing Helpers

        private DeviceInfo ParseDeviceInfo(string data)
        {
            var info = new DeviceInfo();
            var parts = data.Split(',');

            foreach (var part in parts)
            {
                var kv = part.Split('=');
                if (kv.Length == 2)
                {
                    switch (kv[0].Trim())
                    {
                        case "~SerialNumber":
                            info.SerialNumber = kv[1].Trim();
                            break;
                        case "MAC":
                            info.MacAddress = kv[1].Trim();
                            break;
                        case "FirmwareVersion":
                            info.FirmwareVersion = kv[1].Trim();
                            break;
                        case "ProductName":
                            info.Model = kv[1].Trim();
                            break;
                    }
                }
            }

            info.Manufacturer = "ZKTeco";
            return info;
        }

        private List<Person> ParseUsers(string data)
        {
            var users = new List<Person>();
            if (string.IsNullOrEmpty(data)) return users;

            var lines = data.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                var person = new Person();
                var fields = line.Split('\t');

                foreach (var field in fields)
                {
                    var kv = field.Split('=');
                    if (kv.Length == 2)
                    {
                        switch (kv[0].Trim())
                        {
                            case "Pin":
                                person.Id = kv[1].Trim();
                                break;
                            case "Name":
                                person.Name = kv[1].Trim();
                                break;
                            case "CardNo":
                                person.CardNumber = kv[1].Trim();
                                break;
                            case "Privilege":
                                if (int.TryParse(kv[1].Trim(), out var priv))
                                    person.Privilege = (UserPrivilege)priv;
                                break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(person.Id))
                    users.Add(person);
            }

            return users;
        }

        private List<AttendanceLog> ParseAttendanceLogs(string data)
        {
            var logs = new List<AttendanceLog>();
            if (string.IsNullOrEmpty(data)) return logs;

            var lines = data.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                var log = new AttendanceLog { DeviceId = _deviceId };
                var fields = line.Split('\t');

                foreach (var field in fields)
                {
                    var kv = field.Split('=');
                    if (kv.Length == 2)
                    {
                        switch (kv[0].Trim())
                        {
                            case "Pin":
                                log.UserId = kv[1].Trim();
                                break;
                            case "Time_second":
                                if (long.TryParse(kv[1].Trim(), out var seconds))
                                    log.Timestamp = DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime;
                                break;
                            case "Verified":
                                if (int.TryParse(kv[1].Trim(), out var verified))
                                    log.VerifyMode = (VerifyMode)verified;
                                break;
                            case "Status":
                                if (int.TryParse(kv[1].Trim(), out var status))
                                    log.State = (AttendanceState)status;
                                break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(log.UserId))
                    logs.Add(log);
            }

            return logs;
        }

        private AttendanceEvent ParseAttendanceEvent(string data)
        {
            var evt = new AttendanceEvent();
            var fields = data.Split(',');

            foreach (var field in fields)
            {
                var kv = field.Split('=');
                if (kv.Length == 2)
                {
                    switch (kv[0].Trim())
                    {
                        case "Pin":
                            evt.UserId = kv[1].Trim();
                            break;
                        case "Verified":
                            if (int.TryParse(kv[1].Trim(), out var verified))
                                evt.VerifyMode = (VerifyMode)verified;
                            break;
                        case "Status":
                            if (int.TryParse(kv[1].Trim(), out var status))
                                evt.State = (AttendanceState)status;
                            break;
                        case "Door":
                            if (int.TryParse(kv[1].Trim(), out var door))
                                evt.DoorId = door;
                            break;
                    }
                }
            }

            evt.Timestamp = DateTime.Now;
            return evt;
        }

        private DoorEvent ParseDoorEvent(string data)
        {
            var evt = new DoorEvent();
            var fields = data.Split(',');

            foreach (var field in fields)
            {
                var kv = field.Split('=');
                if (kv.Length == 2)
                {
                    switch (kv[0].Trim())
                    {
                        case "Door":
                            if (int.TryParse(kv[1].Trim(), out var door))
                                evt.DoorId = door;
                            break;
                        case "Status":
                            if (int.TryParse(kv[1].Trim(), out var status))
                                evt.CurrentState = status == 1 ? DoorState.Open : DoorState.Closed;
                            break;
                    }
                }
            }

            evt.Timestamp = DateTime.Now;
            return evt;
        }

        private AlarmEvent ParseAlarmEvent(string data)
        {
            var evt = new AlarmEvent();
            evt.Timestamp = DateTime.Now;
            evt.IsActive = true;
            return evt;
        }

        private string BuildDateFilter(DateTime? from, DateTime? to)
        {
            var filters = new List<string>();

            if (from.HasValue)
            {
                var fromSeconds = new DateTimeOffset(from.Value).ToUnixTimeSeconds();
                filters.Add($"Time_second>={fromSeconds}");
            }

            if (to.HasValue)
            {
                var toSeconds = new DateTimeOffset(to.Value).ToUnixTimeSeconds();
                filters.Add($"Time_second<={toSeconds}");
            }

            return string.Join(",", filters);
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

        #endregion

        #region IExtendedDevice Implementation

        public Task<OperationResult> PowerOffAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.PowerOff,
                        0, 0, 0, 0, string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to power off device");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> EnableDeviceAsync(bool enable, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        enable ? ZKTecoNative.Operations.EnableDevice : ZKTecoNative.Operations.DisableDevice,
                        0, 0, 0, 0, string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail($"Failed to {(enable ? "enable" : "disable")} device");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<DateTime>> GetDeviceTimeAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceParam(
                        _handle,
                        ref bufferPtr,
                        256,
                        "DateTime");

                    if (result <= 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<DateTime>.Fail("Failed to get device time");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    // Parse "DateTime=yyyy-MM-dd HH:mm:ss"
                    var parts = data.Split('=');
                    if (parts.Length == 2 && DateTime.TryParse(parts[1], out var dateTime))
                    {
                        return OperationResult<DateTime>.Ok(dateTime);
                    }

                    return OperationResult<DateTime>.Fail("Failed to parse device time");
                }
                catch (Exception ex)
                {
                    return OperationResult<DateTime>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> SetDeviceTimeAsync(DateTime time, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var timeStr = $"DateTime={time:yyyy-MM-dd HH:mm:ss}";
                    var result = ZKTecoNative.SetDeviceParam(_handle, timeStr);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to set device time");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<string>> GetDeviceIpAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceParam(
                        _handle,
                        ref bufferPtr,
                        256,
                        "IPAddress");

                    if (result <= 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<string>.Fail("Failed to get device IP");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    var parts = data.Split('=');
                    if (parts.Length == 2)
                    {
                        return OperationResult<string>.Ok(parts[1].Trim());
                    }

                    return OperationResult<string>.Fail("Failed to parse device IP");
                }
                catch (Exception ex)
                {
                    return OperationResult<string>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> SetDeviceIpAsync(string ipAddress, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var param = $"IPAddress={ipAddress}";
                    var result = ZKTecoNative.SetDeviceParam(_handle, param);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to set device IP");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> SetCommPasswordAsync(string password, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var param = $"CommPassword={password}";
                    var result = ZKTecoNative.SetDeviceParam(_handle, param);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to set communication password");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> RefreshDataAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.RefreshData,
                        0, 0, 0, 0, string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to refresh data");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> ClearAllDataAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.ControlDevice(
                        _handle,
                        ZKTecoNative.Operations.ClearData,
                        0, 0, 0, 0, string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to clear all data");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<int>> GetLastErrorCodeAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var errorBuffer = new StringBuilder(256);
                    var result = ZKTecoNative.PullLastError(_handle, errorBuffer, errorBuffer.Capacity);
                    return OperationResult<int>.Ok(result);
                }
                catch (Exception ex)
                {
                    return OperationResult<int>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<string>> GetPlatformAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceParam(
                        _handle,
                        ref bufferPtr,
                        256,
                        "~Platform");

                    if (result <= 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<string>.Fail("Failed to get platform");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    var parts = data.Split('=');
                    return OperationResult<string>.Ok(parts.Length == 2 ? parts[1].Trim() : data);
                }
                catch (Exception ex)
                {
                    return OperationResult<string>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<string>> GetVendorNameAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<string>.Ok("ZKTeco"));
        }

        public Task<OperationResult<string>> GetSdkVersionAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<string>.Ok("Pull SDK (plcommpro.dll)"));
        }

        #endregion

        #region IEnrollmentDevice Implementation

        public Task<OperationResult<int>> GetFingerprintCountAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        "templatev10",
                        string.Empty,
                        string.Empty);

                    return OperationResult<int>.Ok(Math.Max(0, count));
                }
                catch (Exception ex)
                {
                    return OperationResult<int>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> StartFingerprintEnrollAsync(string userId, int fingerIndex, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Fingerprint enrollment not supported in Pull SDK - use Push SDK (zkemkeeper)"));
        }

        public Task<OperationResult> CancelEnrollmentAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Enrollment not supported in Pull SDK - use Push SDK (zkemkeeper)"));
        }

        public Task<OperationResult<byte[]>> GetFingerprintTemplateAsync(string userId, int fingerIndex, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        4096,
                        "templatev10",
                        "Template,Size",
                        $"Pin={userId},FingerID={fingerIndex}",
                        string.Empty);

                    if (result < 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<byte[]>.Fail("Fingerprint template not found");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    // Parse template data
                    var fields = data.Split('\t');
                    foreach (var field in fields)
                    {
                        var kv = field.Split('=');
                        if (kv.Length == 2 && kv[0].Trim() == "Template")
                        {
                            var templateStr = kv[1].Trim();
                            var template = Convert.FromBase64String(templateStr);
                            return OperationResult<byte[]>.Ok(template);
                        }
                    }

                    return OperationResult<byte[]>.Fail("Template data not found in response");
                }
                catch (Exception ex)
                {
                    return OperationResult<byte[]>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> SetFingerprintTemplateAsync(string userId, int fingerIndex, byte[] template, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var templateBase64 = Convert.ToBase64String(template);
                    var data = $"Pin={userId}\tFingerID={fingerIndex}\tSize={template.Length}\tTemplate={templateBase64}";

                    var result = ZKTecoNative.SetDeviceData(
                        _handle,
                        "templatev10",
                        data,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to set fingerprint template");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> DeleteFingerprintAsync(string userId, int fingerIndex, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.DeleteDeviceData(
                        _handle,
                        "templatev10",
                        $"Pin={userId},FingerID={fingerIndex}",
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to delete fingerprint");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> DeleteAllFingerprintsAsync(string userId, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.DeleteDeviceData(
                        _handle,
                        "templatev10",
                        $"Pin={userId}",
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to delete all fingerprints");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<int>> GetFaceCountAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var count = ZKTecoNative.GetDeviceDataCount(
                        _handle,
                        "face",
                        string.Empty,
                        string.Empty);

                    return OperationResult<int>.Ok(Math.Max(0, count));
                }
                catch (Exception ex)
                {
                    return OperationResult<int>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> StartFaceEnrollAsync(string userId, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail("Face enrollment not supported in Pull SDK - use Push SDK (zkemkeeper)"));
        }

        public Task<OperationResult<byte[]>> GetFaceTemplateAsync(string userId, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        65536,
                        "face",
                        "Template,Size",
                        $"Pin={userId}",
                        string.Empty);

                    if (result < 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<byte[]>.Fail("Face template not found");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    var fields = data.Split('\t');
                    foreach (var field in fields)
                    {
                        var kv = field.Split('=');
                        if (kv.Length == 2 && kv[0].Trim() == "Template")
                        {
                            var templateStr = kv[1].Trim();
                            var template = Convert.FromBase64String(templateStr);
                            return OperationResult<byte[]>.Ok(template);
                        }
                    }

                    return OperationResult<byte[]>.Fail("Template data not found in response");
                }
                catch (Exception ex)
                {
                    return OperationResult<byte[]>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> SetFaceTemplateAsync(string userId, byte[] template, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var templateBase64 = Convert.ToBase64String(template);
                    var data = $"Pin={userId}\tSize={template.Length}\tTemplate={templateBase64}";

                    var result = ZKTecoNative.SetDeviceData(
                        _handle,
                        "face",
                        data,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to set face template");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> DeleteFaceAsync(string userId, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var result = ZKTecoNative.DeleteDeviceData(
                        _handle,
                        "face",
                        $"Pin={userId}",
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to delete face template");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult<string>> GetCardNumberAsync(string userId, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var bufferPtr = IntPtr.Zero;
                    var result = ZKTecoNative.GetDeviceData(
                        _handle,
                        ref bufferPtr,
                        256,
                        ZKTecoNative.Tables.User,
                        "CardNo",
                        $"Pin={userId}",
                        string.Empty);

                    if (result < 0 || bufferPtr == IntPtr.Zero)
                    {
                        return OperationResult<string>.Fail("User not found");
                    }

                    var data = Marshal.PtrToStringAnsi(bufferPtr);
                    ZKTecoNative.FreeData(bufferPtr);

                    var fields = data.Split('\t');
                    foreach (var field in fields)
                    {
                        var kv = field.Split('=');
                        if (kv.Length == 2 && kv[0].Trim() == "CardNo")
                        {
                            return OperationResult<string>.Ok(kv[1].Trim());
                        }
                    }

                    return OperationResult<string>.Ok(string.Empty);
                }
                catch (Exception ex)
                {
                    return OperationResult<string>.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> SetCardNumberAsync(string userId, string cardNumber, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    var data = $"Pin={userId}\tCardNo={cardNumber}";
                    var result = ZKTecoNative.SetDeviceData(
                        _handle,
                        ZKTecoNative.Tables.User,
                        data,
                        string.Empty);

                    return result >= 0
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to set card number");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            }, ct);
        }

        public Task<OperationResult> DeleteCardAsync(string userId, CancellationToken ct = default)
        {
            return SetCardNumberAsync(userId, string.Empty, ct);
        }

        public Task<OperationResult<byte[]>> CaptureImageAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<byte[]>.Fail("Image capture not supported in Pull SDK - use Push SDK (zkemkeeper)"));
        }

        #endregion

        #region Real-time Scanning

        public Task<OperationResult<string>> ReadCardAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<string>.Fail("ReadCardAsync not implemented for ZKTeco adapter"));
        }

        public Task<OperationResult<byte[]>> ScanFingerprintAsync(int fingerIndex, int qualityThreshold, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<byte[]>.Fail("ScanFingerprintAsync not implemented for ZKTeco adapter"));
        }

        public Task<OperationResult<byte[]>> ScanFaceAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<byte[]>.Fail("ScanFaceAsync not implemented for ZKTeco adapter"));
        }

        #endregion

        public void Dispose()
        {
            if (_disposed) return;

            DisconnectAsync().Wait();
            
            // Dispose bridge client if using bridge mode
            if (_useBridge && _bridgeClient != null)
            {
                _bridgeClient.Dispose();
                _bridgeClient = null;
            }
            
            _disposed = true;
        }
    }

    internal class ZKTecoCapabilities : IDeviceCapabilities
    {
        public DeviceCapability Capabilities =>
            DeviceCapability.Card |
            DeviceCapability.Attendance |
            DeviceCapability.AccessControl |
            DeviceCapability.DoorControl |
            DeviceCapability.RealTimeEvents |
            DeviceCapability.MultiDoor;

        public bool SupportsFingerprint => false;
        public bool SupportsFace => false;
        public bool SupportsCard => true;
        public bool SupportsPassword => true;
        public bool SupportsPalm => false;
        public bool SupportsAttendance => true;
        public bool SupportsAccessControl => true;
        public bool SupportsDoorControl => true;
        public bool SupportsAlarm => true;
        public bool SupportsRealTimeEvents => true;
        public bool SupportsMultiDoor => true;
        public bool SupportsVideo => false;

        public int MaxDoors => 4;
        public int MaxUsers => 30000;
        public int MaxFingerprints => 0;
        public int MaxFaces => 0;
        public int MaxCards => 30000;
    }
}
