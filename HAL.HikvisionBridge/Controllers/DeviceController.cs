using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Adapters.Hikvision;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;
using Newtonsoft.Json;

namespace HAL.HikvisionBridge.Controllers
{
    [RoutePrefix("api/device")]
    public class DeviceController : ApiController
    {
        private static readonly Dictionary<string, object> _devices = new Dictionary<string, object>();
        private static readonly Dictionary<string, List<DeviceEvent>> _eventBuffers = new Dictionary<string, List<DeviceEvent>>();
        private static readonly object _eventLock = new object();
        
        // Store connection info for auto-reconnect
        private static readonly Dictionary<string, ConnectionInfo> _connectionInfo = new Dictionary<string, ConnectionInfo>();
        private static readonly object _connectionLock = new object();

        // SDK initialization state
        private static bool _sdkInitialized = false;
        private static readonly object _sdkLock = new object();

        private void Log(string message)
        {
            System.Diagnostics.Debug.WriteLine($"[HikvisionBridge] {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff} - {message}");
        }

        private bool EnsureSdkInitialized()
        {
            lock (_sdkLock)
            {
                if (_sdkInitialized)
                    return true;

                try
                {
                    Log("Initializing Hikvision SDK...");
                    bool initResult = HikvisionNative.NET_DVR_Init();
                    if (!initResult)
                    {
                        uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                        Log($"SDK Init failed with error code: {errorCode}");
                        return false;
                    }

                    // Set connection timeout
                    HikvisionNative.NET_DVR_SetConnectTime(3000, 3);
                    HikvisionNative.NET_DVR_SetReconnect(10000, true);

                    _sdkInitialized = true;
                    Log("Hikvision SDK initialized successfully");
                    return true;
                }
                catch (Exception ex)
                {
                    Log($"SDK Init exception: {ex.Message}");
                    return false;
                }
            }
        }

        [HttpGet]
        [Route("health")]
        public IHttpActionResult Health()
        {
            lock (_devices)
            {
                lock (_connectionLock)
                {
                    return Ok(new { 
                        status = "ok", 
                        architecture = IntPtr.Size == 4 ? "x86" : "x64",
                        timestamp = DateTime.UtcNow,
                        registeredDevices = _devices.Keys.ToList(),
                        connectionInfoCount = _connectionInfo.Count,
                        sdkInitialized = _sdkInitialized
                    });
                }
            }
        }

        [HttpGet]
        [Route("{deviceId}/health")]
        public async Task<IHttpActionResult> DeviceHealth(string deviceId)
        {
            Log($"DeviceHealth called for deviceId: {deviceId}");
            
            try
            {
                // Check if we have connection info stored
                ConnectionInfo connInfo = null;
                lock (_connectionLock)
                {
                    _connectionInfo.TryGetValue(deviceId, out connInfo);
                }
                Log($"  Connection info stored: {connInfo != null}");
                if (connInfo != null)
                {
                    Log($"  Connection info - IP: {connInfo.IpAddress}, Port: {connInfo.Port}");
                }

                // Check if adapter exists in registry
                HikvisionPushAdapter adapter = null;
                lock (_devices)
                {
                    _devices.TryGetValue(deviceId, out var adapterObj);
                    adapter = adapterObj as HikvisionPushAdapter;
                }
                Log($"  Adapter found in registry: {adapter != null}");

                if (adapter == null)
                {
                    return Ok(new ApiResponse
                    {
                        Success = false,
                        Message = "Device not registered in bridge",
                        Data = new { 
                            deviceId,
                            registeredInBridge = false,
                            hasConnectionInfo = connInfo != null
                        }
                    });
                }

                // Check if SDK connection is valid
                var validResult = await IsConnectionValidAsync(adapter);
                bool isSdkValid = validResult.Success && validResult.Data;
                Log($"  SDK connection valid: {isSdkValid}");

                return Ok(new ApiResponse
                {
                    Success = true,
                    Data = new { 
                        deviceId,
                        registeredInBridge = true,
                        sdkConnectionValid = isSdkValid,
                        adapterStatus = "Connected",
                        needsReconnect = !isSdkValid
                    }
                });
            }
            catch (Exception ex)
            {
                Log($"  DeviceHealth exception: {ex.Message}");
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        private async Task<OperationResult<bool>> IsConnectionValidAsync(HikvisionPushAdapter adapter)
        {
            try
            {
                // Try to get device info to verify connection
                var infoResult = await adapter.GetDeviceInfoAsync();
                return OperationResult<bool>.Ok(infoResult.Success);
            }
            catch
            {
                return OperationResult<bool>.Ok(false);
            }
        }

        [HttpPost]
        [Route("connect")]
        public async Task<IHttpActionResult> Connect([FromBody] ConnectRequest request)
        {
            Log($"Connect called - deviceId: {request.DeviceId}, IP: {request.IpAddress}:{request.Port}");
            
            try
            {
                // Ensure SDK is initialized
                if (!EnsureSdkInitialized())
                {
                    return Ok(ApiResponse.Error("Failed to initialize Hikvision SDK"));
                }

                var adapter = GetOrCreateAdapter(request.DeviceId);
                string username = "admin";
                string password = "";
                
                // Extract credentials from options if provided
                if (request.Options != null)
                {
                    if (request.Options.TryGetValue("username", out var userObj))
                        username = userObj?.ToString() ?? "admin";
                    if (request.Options.TryGetValue("password", out var pwdObj))
                        password = pwdObj?.ToString() ?? "";
                }
                
                // Use HikvisionNative to connect
                var deviceInfo = new HikvisionNative.NET_DVR_DEVICEINFO_V30();
                int userId = HikvisionNative.NET_DVR_Login_V30(
                    request.IpAddress,
                    (ushort)request.Port,
                    username,
                    password,
                    ref deviceInfo);

                if (userId < 0)
                {
                    uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                    string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                    Log($"  Connection failed: {errorMsg}");
                    return Ok(ApiResponse.Error($"Connection failed: {errorMsg}"));
                }

                // Store the user handle for this device
                adapter.SetUserHandle(userId);
                Log($"  Connection successful, userId: {userId}");

                // Store connection info for auto-reconnect
                lock (_connectionLock)
                {
                    _connectionInfo[request.DeviceId] = new ConnectionInfo
                    {
                        DeviceId = request.DeviceId,
                        IpAddress = request.IpAddress,
                        Port = request.Port,
                        Username = username,
                        Password = password,
                        ConnectedAt = DateTime.UtcNow
                    };
                }
                Log($"  Connection successful, connection info stored");

                return Ok(ApiResponse.Ok("Connected"));
            }
            catch (Exception ex)
            {
                Log($"  Connect exception: {ex.Message}");
                var detailedError = $"Exception in Connect: {ex.GetType().Name}: {ex.Message}. StackTrace: {ex.StackTrace}";
                if (ex.InnerException != null)
                {
                    detailedError += $" InnerException: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}";
                }
                return Ok(ApiResponse.Error(detailedError));
            }
        }

        [HttpPost]
        [Route("disconnect")]
        public IHttpActionResult Disconnect([FromBody] DeviceRequest request)
        {
            try
            {
                lock (_devices)
                {
                    if (_devices.TryGetValue(request.DeviceId, out var adapterObj))
                    {
                        var adapter = (HikvisionPushAdapter)adapterObj;
                        int userId = adapter.GetUserHandle();
                        if (userId >= 0)
                        {
                            HikvisionNative.NET_DVR_Logout(userId);
                        }
                        _devices.Remove(request.DeviceId);
                    }
                }
                return Ok(ApiResponse.Ok("Disconnected"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpGet]
        [Route("{deviceId}/users")]
        public async Task<IHttpActionResult> GetUsers(string deviceId)
        {
            Log($"GetUsers called - deviceId: {deviceId}");
            
            try
            {
                var adapterResult = await GetAdapterWithReconnectAsync(deviceId);
                
                if (!adapterResult.Success || adapterResult.Adapter == null)
                {
                    Log($"  GetUsers failed: {adapterResult.Message}");
                    return Ok(ApiResponse.Error(adapterResult.Message ?? "Device not connected and reconnect failed"));
                }

                // Hikvision user management is typically done via ISAPI or SDK commands
                // Return empty list for now as this requires more specific implementation
                return Ok(ApiResponse.Ok(new List<UserDto>()));
            }
            catch (Exception ex)
            {
                Log($"  GetUsers exception: {ex.Message}");
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/users")]
        public async Task<IHttpActionResult> AddUser(string deviceId, [FromBody] UserDto user)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                // Use the SDK to set card info
                int userId = adapter.GetUserHandle();
                if (userId < 0)
                    return Ok(ApiResponse.Error("Device not connected (invalid handle)"));

                bool result = HikvisionNative.NET_DVR_SetCard(userId, int.Parse(user.Id ?? "0"), user.CardNumber ?? "");
                if (!result)
                {
                    uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                    string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                    return Ok(ApiResponse.Error($"Failed to add user: {errorMsg}"));
                }

                return Ok(ApiResponse.Ok("User added"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPut]
        [Route("{deviceId}/users/{userId}")]
        public async Task<IHttpActionResult> UpdateUser(string deviceId, string userId, [FromBody] UserDto user)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                // Similar to AddUser - update card info
                return Ok(ApiResponse.Error("UpdateUser not fully implemented for Hikvision"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpDelete]
        [Route("{deviceId}/users/{userId}")]
        public async Task<IHttpActionResult> DeleteUser(string deviceId, string userId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                return Ok(ApiResponse.Error("DeleteUser not fully implemented for Hikvision"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpGet]
        [Route("{deviceId}/attendance")]
        public async Task<IHttpActionResult> GetAttendance(string deviceId, [FromUri] DateTime? start = null, [FromUri] DateTime? end = null)
        {
            Log($"GetAttendance called - deviceId: {deviceId}");
            
            try
            {
                var adapterResult = await GetAdapterWithReconnectAsync(deviceId);
                
                if (!adapterResult.Success || adapterResult.Adapter == null)
                {
                    Log($"  GetAttendance failed: {adapterResult.Message}");
                    return Ok(ApiResponse.Error(adapterResult.Message ?? "Device not connected and reconnect failed"));
                }

                // Hikvision attendance logs require specific ISAPI or SDK calls
                // Return empty list for now
                return Ok(ApiResponse.Ok(new List<AttendanceDto>()));
            }
            catch (Exception ex)
            {
                Log($"  GetAttendance exception: {ex.Message}");
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/sync-time")]
        public async Task<IHttpActionResult> SyncTime(string deviceId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                int userId = adapter.GetUserHandle();
                if (userId < 0)
                    return Ok(ApiResponse.Error("Device not connected (invalid handle)"));

                string error;
                bool result = HikvisionNative.TrySetTime(userId, DateTime.Now, out error);
                if (!result)
                {
                    return Ok(ApiResponse.Error($"Time sync failed: {error}"));
                }

                return Ok(ApiResponse.Ok("Time synchronized"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpGet]
        [Route("{deviceId}/info")]
        public IHttpActionResult GetDeviceInfo(string deviceId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                int userId = adapter.GetUserHandle();
                if (userId < 0)
                    return Ok(ApiResponse.Error("Device not connected (invalid handle)"));

                HikvisionNative.NET_DVR_DEVICECFG cfg;
                string error;
                bool result = HikvisionNative.TryGetDeviceCfg(userId, out cfg, out error);
                if (!result)
                {
                    return Ok(ApiResponse.Error($"Failed to get device info: {error}"));
                }

                return Ok(ApiResponse.Ok(new DeviceInfoDto
                {
                    SerialNumber = deviceId,
                    Model = cfg.sDVRName ?? "Hikvision Device",
                    FirmwareVersion = "Unknown",
                    DeviceTime = DateTime.Now
                }));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/events/start")]
        public async Task<IHttpActionResult> StartRealTimeEvents(string deviceId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                var result = await adapter.StartRealTimeEventsAsync();
                return Ok(new ApiResponse
                {
                    Success = result.Success,
                    Message = result.ErrorMessage,
                    ErrorCode = result.ErrorCode
                });
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/events/stop")]
        public async Task<IHttpActionResult> StopRealTimeEvents(string deviceId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                var result = await adapter.StopRealTimeEventsAsync();
                return Ok(new ApiResponse
                {
                    Success = result.Success,
                    Message = result.ErrorMessage,
                    ErrorCode = result.ErrorCode
                });
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpGet]
        [Route("{deviceId}/events")]
        public IHttpActionResult GetEvents(string deviceId, DateTime? since = null)
        {
            try
            {
                lock (_eventLock)
                {
                    if (!_eventBuffers.TryGetValue(deviceId, out var events))
                    {
                        return Ok(ApiResponse.Ok(new List<DeviceEvent>()));
                    }

                    var cutoff = since ?? DateTime.UtcNow.AddMinutes(-5);
                    var recentEvents = events.Where(e => e.Timestamp > cutoff).ToList();
                    
                    // Clean up old events
                    events.RemoveAll(e => e.Timestamp < DateTime.UtcNow.AddHours(-1));
                    
                    return Ok(ApiResponse.Ok(recentEvents));
                }
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        private HikvisionPushAdapter GetOrCreateAdapter(string deviceId)
        {
            lock (_devices)
            {
                if (!_devices.TryGetValue(deviceId, out var adapterObj))
                {
                    var adapter = new HikvisionPushAdapter();
                    
                    // Subscribe to events
                    adapter.AccessControlEvent += (sender, evt) => OnDeviceEvent(deviceId, "access_control", evt);
                    adapter.AlarmEvent += (sender, evt) => OnDeviceEvent(deviceId, "alarm", evt);
                    adapter.ExceptionEvent += (sender, evt) => OnDeviceEvent(deviceId, "exception", evt);
                    
                    _devices[deviceId] = adapter;
                    
                    lock (_eventLock)
                    {
                        _eventBuffers[deviceId] = new List<DeviceEvent>();
                    }
                    
                    return adapter;
                }
                return (HikvisionPushAdapter)adapterObj;
            }
        }

        private void OnDeviceEvent(string deviceId, string eventType, object eventData)
        {
            lock (_eventLock)
            {
                if (!_eventBuffers.TryGetValue(deviceId, out var buffer))
                {
                    buffer = new List<DeviceEvent>();
                    _eventBuffers[deviceId] = buffer;
                }

                buffer.Add(new DeviceEvent
                {
                    DeviceId = deviceId,
                    EventType = eventType,
                    Timestamp = DateTime.UtcNow,
                    Data = eventData
                });

                // Keep only last 1000 events
                if (buffer.Count > 1000)
                {
                    buffer.RemoveAt(0);
                }
            }
        }

        private HikvisionPushAdapter GetAdapter(string deviceId)
        {
            lock (_devices)
            {
                _devices.TryGetValue(deviceId, out var adapterObj);
                return (HikvisionPushAdapter)adapterObj;
            }
        }

        /// <summary>
        /// Gets adapter with auto-reconnect logic.
        /// This method checks if the SDK connection is valid and reconnects if needed.
        /// </summary>
        private async Task<AdapterResult> GetAdapterWithReconnectAsync(string deviceId)
        {
            Log($"GetAdapterWithReconnect - deviceId: {deviceId}");

            // Step 1: Check if adapter exists in registry
            HikvisionPushAdapter adapter = null;
            lock (_devices)
            {
                _devices.TryGetValue(deviceId, out var adapterObj);
                adapter = adapterObj as HikvisionPushAdapter;
            }
            Log($"  Adapter found in registry: {adapter != null}");

            // Step 2: Check if we have connection info stored
            ConnectionInfo connInfo = null;
            lock (_connectionLock)
            {
                _connectionInfo.TryGetValue(deviceId, out connInfo);
            }
            Log($"  Connection info stored: {connInfo != null}");

            // Case 1: Adapter doesn't exist but we have connection info - need full reconnect
            if (adapter == null)
            {
                Log($"  Adapter not found in registry");
                
                if (connInfo == null)
                {
                    Log($"  No connection info available - cannot reconnect");
                    return new AdapterResult 
                    { 
                        Success = false, 
                        Message = "Device not connected and no connection info available for reconnect" 
                    };
                }

                Log($"  Auto-reconnect triggered - creating new adapter");
                Log($"  Reconnect info - IP: {connInfo.IpAddress}, Port: {connInfo.Port}");
                
                adapter = GetOrCreateAdapter(deviceId);
                var deviceInfo = new HikvisionNative.NET_DVR_DEVICEINFO_V30();
                int userId = HikvisionNative.NET_DVR_Login_V30(
                    connInfo.IpAddress,
                    (ushort)connInfo.Port,
                    connInfo.Username ?? "admin",
                    connInfo.Password ?? "",
                    ref deviceInfo);
                
                if (userId < 0)
                {
                    uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                    string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                    Log($"  Auto-reconnect failed: {errorMsg}");
                    return new AdapterResult 
                    { 
                        Success = false, 
                        Message = $"Auto-reconnect failed: {errorMsg}" 
                    };
                }

                adapter.SetUserHandle(userId);
                Log($"  Auto-reconnect successful");
                return new AdapterResult { Success = true, Adapter = adapter, Reconnected = true };
            }

            // Case 2: Adapter exists - verify SDK connection is still valid
            Log($"  Checking SDK connection validity...");
            var validResult = await IsConnectionValidAsync(adapter);
            bool isSdkValid = validResult.Success && validResult.Data;
            Log($"  SDK connection valid: {isSdkValid}");

            if (isSdkValid)
            {
                Log($"  Using existing connection");
                return new AdapterResult { Success = true, Adapter = adapter, Reconnected = false };
            }

            // SDK connection is stale - need to reconnect
            Log($"  SDK connection is stale - auto-reconnect triggered");
            
            if (connInfo == null)
            {
                Log($"  No connection info available for reconnect");
                return new AdapterResult 
                { 
                    Success = false, 
                    Message = "SDK connection stale and no connection info available for reconnect" 
                };
            }

            Log($"  Reconnecting - IP: {connInfo.IpAddress}, Port: {connInfo.Port}");
            var deviceInfo2 = new HikvisionNative.NET_DVR_DEVICEINFO_V30();
            int newUserId = HikvisionNative.NET_DVR_Login_V30(
                connInfo.IpAddress,
                (ushort)connInfo.Port,
                connInfo.Username ?? "admin",
                connInfo.Password ?? "",
                ref deviceInfo2);
            
            if (newUserId < 0)
            {
                uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                Log($"  Reconnect failed: {errorMsg}");
                return new AdapterResult 
                { 
                    Success = false, 
                    Message = $"Reconnect failed: {errorMsg}" 
                };
            }

            adapter.SetUserHandle(newUserId);
            Log($"  Reconnect successful");
            return new AdapterResult { Success = true, Adapter = adapter, Reconnected = true };
        }
    }

    /// <summary>
    /// Extension methods for HikvisionPushAdapter to handle user handles
    /// </summary>
    public static class HikvisionPushAdapterExtensions
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<HikvisionPushAdapter, int> _userHandles 
            = new System.Collections.Concurrent.ConcurrentDictionary<HikvisionPushAdapter, int>();

        public static void SetUserHandle(this HikvisionPushAdapter adapter, int userId)
        {
            _userHandles[adapter] = userId;
        }

        public static int GetUserHandle(this HikvisionPushAdapter adapter)
        {
            return _userHandles.TryGetValue(adapter, out var userId) ? userId : -1;
        }
    }

    /// <summary>
    /// Stores connection info for auto-reconnect capability
    /// </summary>
    public class ConnectionInfo
    {
        public string DeviceId { get; set; }
        public string IpAddress { get; set; }
        public int Port { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public DateTime ConnectedAt { get; set; }
    }

    /// <summary>
    /// Result of GetAdapterWithReconnectAsync
    /// </summary>
    public class AdapterResult
    {
        public bool Success { get; set; }
        public HikvisionPushAdapter Adapter { get; set; }
        public string Message { get; set; }
        public bool Reconnected { get; set; }
    }

    public class ConnectRequest
    {
        public string DeviceId { get; set; }
        public string IpAddress { get; set; }
        public int Port { get; set; }
        public Dictionary<string, object> Options { get; set; }
    }

    public class DeviceRequest
    {
        public string DeviceId { get; set; }
    }

    public class UserDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string CardNumber { get; set; }
        public int Privilege { get; set; }
        public bool Enabled { get; set; } = true;
    }

    public class AttendanceDto
    {
        public string UserId { get; set; }
        public DateTime Time { get; set; }
        public int Status { get; set; }
        public int VerifyMode { get; set; }
    }

    public class DeviceInfoDto
    {
        public string SerialNumber { get; set; }
        public string Model { get; set; }
        public string FirmwareVersion { get; set; }
        public DateTime? DeviceTime { get; set; }
    }

    public class ApiResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string ErrorCode { get; set; }
        public object Data { get; set; }

        public static ApiResponse Ok(string message = null) => 
            new ApiResponse { Success = true, Message = message };
        
        public static ApiResponse Error(string message, string code = null) => 
            new ApiResponse { Success = false, Message = message, ErrorCode = code };
        
        public static ApiResponse Ok(object data) => 
            new ApiResponse { Success = true, Data = data };
    }

    public class DeviceEvent
    {
        public string DeviceId { get; set; }
        public string EventType { get; set; }
        public DateTime Timestamp { get; set; }
        public object Data { get; set; }
    }
}
