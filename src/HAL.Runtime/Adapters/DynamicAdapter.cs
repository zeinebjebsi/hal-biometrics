using System;
using System.Collections.Generic;
using System.Linq;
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
using Microsoft.Extensions.Logging;
using KernelDeviceInfo = HAL.Kernel.Models.DeviceInfo;
using KernelDeviceStatus = HAL.Kernel.Enums.DeviceStatus;
using KernelOperationResult = HAL.Kernel.Results.OperationResult;
using KernelOperationResultT = HAL.Kernel.Results.OperationResult<int>;
using DeviceStatistics = HAL.Kernel.Models.DeviceStatistics;

namespace HAL.Runtime.Adapters
{
    public class DynamicAdapter : IAdapter, IDeviceAdapter, ILegacyAdapter, ITimeAttendanceDevice, IAccessControlDevice, IRealTimeDevice
    {
        private readonly SdkDefinition _config;
        private readonly SdkInvoker _invoker;
        private readonly ILogger _logger;
        private readonly DeviceCapabilitiesImpl _capabilities;
        private readonly Dictionary<string, ICapability> _capabilityCache;

        private string _deviceId;
        private string _ipAddress;
        private int _port;
        private DeviceStatus _status;
        private bool _isListening;
        private bool _disposed;

        public string DeviceId => _deviceId;
        public string IpAddress => _ipAddress;
        public int Port => _port;
        public string VendorName => _config.Sdk.Name;
        public DeviceStatus Status => _status;
        public IDeviceCapabilities Capabilities => _capabilities;
        public SdkDefinition Configuration => _config;
        public IntPtr Handle => _invoker.Handle;
        public bool IsListening => _isListening;

        /// <summary>
        /// Device identity for capability-based operations.
        /// </summary>
        public DeviceIdentity Identity => DeviceIdentity.Create(VendorName, _ipAddress, _port);

        /// <summary>
        /// Gets all available capabilities for this device.
        /// </summary>
        public IEnumerable<ICapability> AvailableCapabilities => _capabilityCache.Values;

        public event EventHandler<AttendanceEvent> OnAttendance;
        public event EventHandler<AccessEvent> OnAccess;
        public event EventHandler<AlarmEvent> OnAlarm;
        public event EventHandler<DoorEvent> OnDoor;
        public event EventHandler<ConnectionEvent> OnConnection;

        public DynamicAdapter(SdkDefinition config, ILogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _invoker = new SdkInvoker(config, logger);
            _capabilities = new DeviceCapabilitiesImpl(config);
            _capabilityCache = new Dictionary<string, ICapability>();
            _status = DeviceStatus.Disconnected;

            // Initialize capability cache
            InitializeCapabilities();
        }

        private void InitializeCapabilities()
        {
            // Add capabilities from new config format
            if (_config.Capabilities != null)
            {
                foreach (var cap in _config.Capabilities)
                {
                    _capabilityCache[cap.Id] = new CapabilityDefinition
                    {
                        CapabilityId = cap.Id,
                        Category = cap.Category,
                        Description = cap.Description,
                        IsSupported = cap.IsSupported,
                        Operations = cap.Operations?.Keys ?? Enumerable.Empty<string>(),
                        Properties = cap.Properties ?? new Dictionary<string, object>()
                    };
                }
            }

            // Add legacy capabilities from domain sections
            AddLegacyCapability("attendance.users", "UserManagement", _config.Users);
            AddLegacyCapability("attendance.read", "Attendance", _config.Attendance);
            AddLegacyCapability("door.control", "DoorControl", _config.Doors);
            AddLegacyCapability("access.rules", "AccessControl", _config.AccessControl);
            AddLegacyCapability("biometric.enroll", "Biometric", _config.Biometrics);
            AddLegacyCapability("security.alarms", "Security", _config.Alarms);
            AddLegacyCapability("device.info", "DeviceManagement", _config.Device);
            AddLegacyCapability("events.realtime", "Events", _config.Events?.RealTime != null ? new OperationSection() : null);
        }

        private void AddLegacyCapability(string capabilityId, string category, OperationSection section)
        {
            if (section == null || _capabilityCache.ContainsKey(capabilityId)) return;

            _capabilityCache[capabilityId] = new CapabilityDefinition
            {
                CapabilityId = capabilityId,
                Category = category,
                IsSupported = true,
                Operations = section.Methods?.Keys ?? Enumerable.Empty<string>()
            };
        }

        public void Initialize(string libraryPath = null)
        {
            _invoker.Initialize(libraryPath);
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
            return await GetDeviceInfoAsync(ct);
        }

        public async Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default)
        {
            return await _invoker.InvokeAsync<DeviceInfo>("connection", "getInfo",
                new Dictionary<string, object>());
        }

        public Task<OperationResult> SyncTimeAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("connection", "syncTime", new Dictionary<string, object>());
        }

        public Task<OperationResult> RebootAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("connection", "reboot", new Dictionary<string, object>());
        }

        #region ITimeAttendanceDevice

        public Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<IEnumerable<Person>>("users", "getAll",
                new Dictionary<string, object>());
        }

        public Task<OperationResult<Person>> GetUserAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<Person>("users", "get",
                new Dictionary<string, object> { { "userId", userId } });
        }

        public Task<OperationResult> AddUserAsync(Person person, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("users", "add",
                new Dictionary<string, object> { { "person", person } });
        }

        public Task<OperationResult> UpdateUserAsync(Person person, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("users", "update",
                new Dictionary<string, object> { { "person", person } });
        }

        public Task<OperationResult> DeleteUserAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("users", "delete",
                new Dictionary<string, object> { { "userId", userId } });
        }

        public Task<OperationResult> DeleteAllUsersAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("users", "deleteAll", new Dictionary<string, object>());
        }

        public Task<OperationResult<int>> GetUserCountAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<int>("users", "count", new Dictionary<string, object>());
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<IEnumerable<AttendanceLog>>("attendance", "getLogs",
                new Dictionary<string, object> { { "from", from }, { "to", to } });
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(string userId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<IEnumerable<AttendanceLog>>("attendance", "getLogsByUser",
                new Dictionary<string, object> { { "userId", userId }, { "from", from }, { "to", to } });
        }

        public Task<OperationResult> ClearLogsAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("attendance", "clearLogs", new Dictionary<string, object>());
        }

        public Task<OperationResult<int>> GetLogCountAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<int>("attendance", "count", new Dictionary<string, object>());
        }

        public Task<OperationResult> SetBiometricAsync(string userId, BiometricTemplate template, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("biometrics", "set",
                new Dictionary<string, object> { { "userId", userId }, { "template", template } });
        }

        public Task<OperationResult<BiometricTemplate>> GetBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<BiometricTemplate>("biometrics", "get",
                new Dictionary<string, object> { { "userId", userId }, { "type", type }, { "index", index } });
        }

        public Task<OperationResult<IEnumerable<BiometricTemplate>>> GetAllBiometricsAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<IEnumerable<BiometricTemplate>>("biometrics", "getAll",
                new Dictionary<string, object> { { "userId", userId } });
        }

        public Task<OperationResult> DeleteBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("biometrics", "delete",
                new Dictionary<string, object> { { "userId", userId }, { "type", type }, { "index", index } });
        }

        public Task<OperationResult> DeleteAllBiometricsAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("biometrics", "deleteAll",
                new Dictionary<string, object> { { "userId", userId } });
        }

        #endregion

        #region IAccessControlDevice

        public Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<IEnumerable<Door>>("doors", "getAll", new Dictionary<string, object>());
        }

        public Task<OperationResult<Door>> GetDoorAsync(int doorId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<Door>("doors", "get",
                new Dictionary<string, object> { { "doorId", doorId } });
        }

        public Task<OperationResult> OpenDoorAsync(int doorId, int delaySeconds = 5, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("doors", "open",
                new Dictionary<string, object> { { "doorId", doorId }, { "delay", delaySeconds } });
        }

        public Task<OperationResult> LockDoorAsync(int doorId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("doors", "lock",
                new Dictionary<string, object> { { "doorId", doorId } });
        }

        public Task<OperationResult> UnlockDoorAsync(int doorId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("doors", "unlock",
                new Dictionary<string, object> { { "doorId", doorId } });
        }

        public Task<OperationResult> SetDoorConfigAsync(Door door, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("doors", "setConfig",
                new Dictionary<string, object> { { "door", door } });
        }

        public Task<OperationResult> SetAccessRuleAsync(AccessRule rule, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "setRule",
                new Dictionary<string, object> { { "rule", rule } });
        }

        public Task<OperationResult<AccessRule>> GetAccessRuleAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<AccessRule>("accessControl", "getRule",
                new Dictionary<string, object> { { "userId", userId } });
        }

        public Task<OperationResult> DeleteAccessRuleAsync(string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "deleteRule",
                new Dictionary<string, object> { { "userId", userId } });
        }

        public Task<OperationResult> DeleteAllAccessRulesAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "deleteAllRules", new Dictionary<string, object>());
        }

        public Task<OperationResult<IEnumerable<AccessTimeZone>>> GetTimeZonesAsync(CancellationToken ct = default)
        {
            return _invoker.InvokeAsync<IEnumerable<AccessTimeZone>>("accessControl", "getTimeZones",
                new Dictionary<string, object>());
        }

        public Task<OperationResult> SetTimeZoneAsync(AccessTimeZone timeZone, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "setTimeZone",
                new Dictionary<string, object> { { "timeZone", timeZone } });
        }

        public Task<OperationResult> DeleteTimeZoneAsync(int timeZoneId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "deleteTimeZone",
                new Dictionary<string, object> { { "timeZoneId", timeZoneId } });
        }

        public Task<OperationResult> EnableFirstCardUnlockAsync(int doorId, string userId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "enableFirstCardUnlock",
                new Dictionary<string, object> { { "doorId", doorId }, { "userId", userId } });
        }

        public Task<OperationResult> DisableFirstCardUnlockAsync(int doorId, CancellationToken ct = default)
        {
            return _invoker.InvokeAsync("accessControl", "disableFirstCardUnlock",
                new Dictionary<string, object> { { "doorId", doorId } });
        }

        #endregion

        #region IRealTimeDevice

        public Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default)
        {
            _isListening = true;
            return _invoker.InvokeAsync("events", "enable", new Dictionary<string, object>());
        }

        public Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default)
        {
            _isListening = false;
            return _invoker.InvokeAsync("events", "disable", new Dictionary<string, object>());
        }

        #endregion

        public Task<OperationResult<T>> InvokeAsync<T>(string section, string operation, params object[] parameters)
        {
            var dict = new Dictionary<string, object>();
            for (int i = 0; i < parameters.Length; i += 2)
            {
                if (i + 1 < parameters.Length)
                    dict[parameters[i].ToString()] = parameters[i + 1];
            }
            return _invoker.InvokeAsync<T>(section, operation, dict);
        }

        public Task<OperationResult> InvokeAsync(string section, string operation, params object[] parameters)
        {
            var dict = new Dictionary<string, object>();
            for (int i = 0; i < parameters.Length; i += 2)
            {
                if (i + 1 < parameters.Length)
                    dict[parameters[i].ToString()] = parameters[i + 1];
            }
            return _invoker.InvokeAsync(section, operation, dict);
        }

        #region Capability-Based Execution

        /// <summary>
        /// Checks if the device supports a specific capability.
        /// </summary>
        public bool HasCapability(string capabilityId)
        {
            return _capabilityCache.ContainsKey(capabilityId);
        }

        /// <summary>
        /// Gets a specific capability definition.
        /// </summary>
        public ICapability GetCapability(string capabilityId)
        {
            return _capabilityCache.TryGetValue(capabilityId, out var cap) ? cap : null;
        }

        /// <summary>
        /// Executes a capability-based operation with a typed result.
        /// </summary>
        public Task<OperationResult<T>> ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            // Map capability to legacy section for backward compatibility
            var section = MapCapabilityToSection(capabilityId);
            if (section == null)
            {
                return Task.FromResult(OperationResult<T>.Fail($"Capability not supported: {capabilityId}"));
            }

            var dict = parameters != null ? new Dictionary<string, object>(parameters) : new Dictionary<string, object>();
            return _invoker.InvokeAsync<T>(section, operation, dict);
        }

        /// <summary>
        /// Executes a capability-based operation without a return value.
        /// </summary>
        public Task<OperationResult> ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            var section = MapCapabilityToSection(capabilityId);
            if (section == null)
            {
                return Task.FromResult(OperationResult.Fail($"Capability not supported: {capabilityId}"));
            }

            var dict = parameters != null ? new Dictionary<string, object>(parameters) : new Dictionary<string, object>();
            return _invoker.InvokeAsync(section, operation, dict);
        }

        private string MapCapabilityToSection(string capabilityId)
        {
            // First check new capabilities config
            var capConfig = _config.GetCapability(capabilityId);
            if (capConfig != null)
            {
                // If it's from new config format, it already has operations directly
                return capabilityId; // Will be handled by SdkInvoker
            }

            // Map capability ID to legacy section name
            switch (capabilityId)
            {
                case "attendance.users": return "users";
                case "attendance.read": return "attendance";
                case "door.control": return "doors";
                case "access.rules": return "accessControl";
                case "biometric.enroll": return "biometrics";
                case "security.alarms": return "alarms";
                case "device.info":
                case "device.time":
                case "device.reboot": return "device";
                case "events.realtime": return "events";
                default: return null;
            }
        }

        #endregion

        #region IDeviceAdapter Explicit Implementation

        /// <summary>
        /// IDeviceAdapter.Status - returns Kernel DeviceStatus.
        /// </summary>
        KernelDeviceStatus IDeviceAdapter.Status => (KernelDeviceStatus)(int)_status;

        /// <summary>
        /// IDeviceAdapter.Capabilities - returns capability definitions.
        /// </summary>
        IEnumerable<ICapability> IDeviceAdapter.Capabilities => _capabilityCache.Values;

        /// <summary>
        /// Connects using a DeviceIdentity (connection-agnostic).
        /// </summary>
        async Task<KernelOperationResult> IDeviceAdapter.ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options, CancellationToken ct)
        {
            if (identity == null)
                return KernelOperationResult.Fail("Identity cannot be null");

            // Extract connection parameters based on connection type
            switch (identity.ConnectionType)
            {
                case ConnectionType.TcpIp:
                case ConnectionType.Com:
                    var result = await ConnectAsync(identity.IpAddress, identity.Port, options, ct);
                    return result.Success
                        ? KernelOperationResult.Ok()
                        : KernelOperationResult.Fail(result.ErrorMessage, result.ErrorCode);

                case ConnectionType.Serial:
                    // Serial connection - pass parameters through options
                    var serialOptions = options != null
                        ? new Dictionary<string, object>(options)
                        : new Dictionary<string, object>();
                    serialOptions["SerialPort"] = identity.SerialPort;
                    serialOptions["BaudRate"] = identity.BaudRate;
                    var serialResult = await _invoker.ConnectSerialAsync(identity.SerialPort, identity.BaudRate, serialOptions);
                    return serialResult.Success
                        ? KernelOperationResult.Ok()
                        : KernelOperationResult.Fail(serialResult.ErrorMessage, serialResult.ErrorCode);

                default:
                    return KernelOperationResult.Fail($"Connection type {identity.ConnectionType} is not supported by this adapter");
            }
        }

        /// <summary>
        /// IDeviceAdapter.ConnectAsync - TCP/IP overload returning Kernel result.
        /// </summary>
        async Task<KernelOperationResult> IDeviceAdapter.ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct)
        {
            var result = await ConnectAsync(ipAddress, port, options, ct);
            return result.Success
                ? KernelOperationResult.Ok()
                : KernelOperationResult.Fail(result.ErrorMessage, result.ErrorCode);
        }

        /// <summary>
        /// IDeviceAdapter.DisconnectAsync - returning Kernel result.
        /// </summary>
        async Task<KernelOperationResult> IDeviceAdapter.DisconnectAsync(CancellationToken ct)
        {
            var result = await DisconnectAsync(ct);
            return result.Success
                ? KernelOperationResult.Ok()
                : KernelOperationResult.Fail(result.ErrorMessage, result.ErrorCode);
        }

        /// <summary>
        /// IDeviceAdapter.GetDeviceInfoAsync - returns domain-agnostic DeviceInfo.
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<KernelDeviceInfo>> IDeviceAdapter.GetDeviceInfoAsync(CancellationToken ct)
        {
            var result = await GetDeviceInfoAsync(ct);
            if (!result.Success)
            {
                return HAL.Kernel.Results.OperationResult<KernelDeviceInfo>.Fail(result.ErrorMessage, result.ErrorCode);
            }

            // Map Core.DeviceInfo to Kernel.DeviceInfo (domain-agnostic)
            var kernelInfo = new KernelDeviceInfo
            {
                SerialNumber = result.Data.SerialNumber,
                Model = result.Data.Model,
                Manufacturer = result.Data.Manufacturer,
                FirmwareVersion = result.Data.FirmwareVersion,
                MacAddress = result.Data.MacAddress,
                DeviceTime = result.Data.DeviceTime,
                DeviceType = "AccessController", // Default for current adapters
            };

            // Move domain-specific values to Statistics
            kernelInfo.SetStatistic(DeviceStatistics.UserCount, result.Data.UserCount);
            kernelInfo.SetStatistic(DeviceStatistics.UserCapacity, result.Data.UserCapacity);
            kernelInfo.SetStatistic(DeviceStatistics.FingerprintCount, result.Data.FingerprintCount);
            kernelInfo.SetStatistic(DeviceStatistics.FingerprintCapacity, result.Data.FingerprintCapacity);
            kernelInfo.SetStatistic(DeviceStatistics.FaceCount, result.Data.FaceCount);
            kernelInfo.SetStatistic(DeviceStatistics.FaceCapacity, result.Data.FaceCapacity);
            kernelInfo.SetStatistic(DeviceStatistics.LogCount, result.Data.LogCount);
            kernelInfo.SetStatistic(DeviceStatistics.LogCapacity, result.Data.LogCapacity);
            kernelInfo.SetStatistic(DeviceStatistics.IpAddress, result.Data.IpAddress);

            // Add supported capabilities
            foreach (var cap in _capabilityCache.Keys)
            {
                kernelInfo.SupportedCapabilities.Add(cap);
            }

            return HAL.Kernel.Results.OperationResult<KernelDeviceInfo>.Ok(kernelInfo);
        }

        /// <summary>
        /// IDeviceAdapter.ExecuteAsync<T> - capability-based execution returning Kernel result.
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<T>> IDeviceAdapter.ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters, CancellationToken ct)
        {
            var result = await ExecuteAsync<T>(capabilityId, operation, parameters, ct);
            return result.Success
                ? HAL.Kernel.Results.OperationResult<T>.Ok(result.Data)
                : HAL.Kernel.Results.OperationResult<T>.Fail(result.ErrorMessage, result.ErrorCode);
        }

        /// <summary>
        /// IDeviceAdapter.ExecuteAsync - capability-based execution without return value.
        /// </summary>
        async Task<KernelOperationResult> IDeviceAdapter.ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters, CancellationToken ct)
        {
            var result = await ExecuteAsync(capabilityId, operation, parameters, ct);
            return result.Success
                ? KernelOperationResult.Ok()
                : KernelOperationResult.Fail(result.ErrorMessage, result.ErrorCode);
        }

        #endregion

        #region ILegacyAdapter Implementation

        /// <summary>
        /// Legacy section-based invocation with typed result.
        /// </summary>
        async Task<HAL.Kernel.Results.OperationResult<T>> ILegacyAdapter.InvokeAsync<T>(string section, string operation, IDictionary<string, object> parameters)
        {
            var dict = parameters != null ? new Dictionary<string, object>(parameters) : new Dictionary<string, object>();
            var result = await _invoker.InvokeAsync<T>(section, operation, dict);
            return result.Success
                ? HAL.Kernel.Results.OperationResult<T>.Ok(result.Data)
                : HAL.Kernel.Results.OperationResult<T>.Fail(result.ErrorMessage, result.ErrorCode);
        }

        /// <summary>
        /// Legacy section-based invocation without return value.
        /// </summary>
        async Task<KernelOperationResult> ILegacyAdapter.InvokeAsync(string section, string operation, IDictionary<string, object> parameters)
        {
            var dict = parameters != null ? new Dictionary<string, object>(parameters) : new Dictionary<string, object>();
            var result = await _invoker.InvokeAsync(section, operation, dict);
            return result.Success
                ? KernelOperationResult.Ok()
                : KernelOperationResult.Fail(result.ErrorMessage, result.ErrorCode);
        }

        #endregion

        internal void RaiseAttendanceEvent(AttendanceEvent evt)
        {
            evt.DeviceId = _deviceId;
            OnAttendance?.Invoke(this, evt);
        }

        internal void RaiseAccessEvent(AccessEvent evt)
        {
            evt.DeviceId = _deviceId;
            OnAccess?.Invoke(this, evt);
        }

        internal void RaiseAlarmEvent(AlarmEvent evt)
        {
            evt.DeviceId = _deviceId;
            OnAlarm?.Invoke(this, evt);
        }

        internal void RaiseDoorEvent(DoorEvent evt)
        {
            evt.DeviceId = _deviceId;
            OnDoor?.Invoke(this, evt);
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

        public void Dispose()
        {
            if (_disposed) return;

            _invoker?.Dispose();
            _disposed = true;
        }

        #region IDeviceAdapter Connection Validation

        Task<HAL.Kernel.Results.OperationResult<bool>> IDeviceAdapter.IsConnectionValidAsync(CancellationToken ct)
        {
            return Task.FromResult(HAL.Kernel.Results.OperationResult<bool>.Ok(_status == DeviceStatus.Connected));
        }

        Task<HAL.Kernel.Results.OperationResult> IDeviceAdapter.EnsureConnectedOrReconnectAsync(CancellationToken ct)
        {
            if (_status == DeviceStatus.Connected)
            {
                return Task.FromResult(HAL.Kernel.Results.OperationResult.Ok());
            }
            return Task.FromResult(HAL.Kernel.Results.OperationResult.Fail("Device is not connected. Please reconnect."));
        }

        #endregion
    }

    internal class DeviceCapabilitiesImpl : IDeviceCapabilities
    {
        private readonly SdkDefinition _config;

        public DeviceCapabilitiesImpl(SdkDefinition config)
        {
            _config = config;
            DetermineCapabilities();
        }

        public DeviceCapability Capabilities { get; private set; }
        public bool SupportsFingerprint => Capabilities.HasFlag(DeviceCapability.Fingerprint);
        public bool SupportsFace => Capabilities.HasFlag(DeviceCapability.Face);
        public bool SupportsCard => Capabilities.HasFlag(DeviceCapability.Card);
        public bool SupportsPassword => Capabilities.HasFlag(DeviceCapability.Password);
        public bool SupportsPalm => Capabilities.HasFlag(DeviceCapability.Palm);
        public bool SupportsAttendance => Capabilities.HasFlag(DeviceCapability.Attendance);
        public bool SupportsAccessControl => Capabilities.HasFlag(DeviceCapability.AccessControl);
        public bool SupportsDoorControl => Capabilities.HasFlag(DeviceCapability.DoorControl);
        public bool SupportsAlarm => Capabilities.HasFlag(DeviceCapability.Alarm);
        public bool SupportsRealTimeEvents => Capabilities.HasFlag(DeviceCapability.RealTimeEvents);
        public bool SupportsMultiDoor => Capabilities.HasFlag(DeviceCapability.MultiDoor);
        public bool SupportsVideo => false;

        public int MaxDoors => 4;
        public int MaxUsers => 10000;
        public int MaxFingerprints => 3000;
        public int MaxFaces => 500;
        public int MaxCards => 10000;

        private void DetermineCapabilities()
        {
            Capabilities = DeviceCapability.None;

            if (_config.Users != null)
                Capabilities |= DeviceCapability.Card;

            if (_config.Attendance != null)
                Capabilities |= DeviceCapability.Attendance;

            if (_config.AccessControl != null)
                Capabilities |= DeviceCapability.AccessControl;

            if (_config.Doors != null)
                Capabilities |= DeviceCapability.DoorControl;

            if (_config.Biometrics != null)
            {
                Capabilities |= DeviceCapability.Fingerprint;
                Capabilities |= DeviceCapability.Face;
            }

            if (_config.Events?.RealTime != null)
                Capabilities |= DeviceCapability.RealTimeEvents;

            if (_config.Alarms != null)
                Capabilities |= DeviceCapability.Alarm;
        }
    }
}
