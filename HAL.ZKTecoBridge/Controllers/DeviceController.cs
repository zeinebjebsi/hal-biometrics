using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Adapters.ZKTeco;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;
using Newtonsoft.Json;

namespace HAL.ZKTecoBridge.Controllers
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

        private void Log(string message)
        {
            System.Diagnostics.Debug.WriteLine($"[ZKTecoBridge] {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff} - {message}");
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
                        connectionInfoCount = _connectionInfo.Count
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
                ZKTecoPushAdapter adapter = null;
                lock (_devices)
                {
                    _devices.TryGetValue(deviceId, out var adapterObj);
                    adapter = adapterObj as ZKTecoPushAdapter;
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
                var validResult = await ((HAL.Contracts.IDeviceAdapter)adapter).IsConnectionValidAsync();
                bool isSdkValid = validResult.Success && validResult.Data;
                Log($"  SDK connection valid: {isSdkValid}");

                return Ok(new ApiResponse
                {
                    Success = true,
                    Data = new { 
                        deviceId,
                        registeredInBridge = true,
                        sdkConnectionValid = isSdkValid,
                        adapterStatus = adapter.Status.ToString(),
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

        [HttpPost]
        [Route("connect")]
        public async Task<IHttpActionResult> Connect([FromBody] ConnectRequest request)
        {
            Log($"Connect called - deviceId: {request.DeviceId}, IP: {request.IpAddress}:{request.Port}");
            
            try
            {
                var adapter = GetOrCreateAdapter(request.DeviceId);
                string commPassword = null;
                
                // Extract communication password from options if provided
                if (request.Options != null && request.Options.TryGetValue("commPassword", out var pwdObj))
                {
                    commPassword = pwdObj?.ToString();
                    Log($"  commPassword received: {commPassword}");
                }
                else
                {
                    var keys = request.Options?.Keys != null ? string.Join(", ", request.Options.Keys) : "null";
                    Log($"  No commPassword in options. Available keys: {keys}");
                }
                
                var result = await adapter.ConnectAsync(request.IpAddress, request.Port, commPassword);
                
                if (result.Success)
                {
                    // Store connection info for auto-reconnect
                    lock (_connectionLock)
                    {
                        _connectionInfo[request.DeviceId] = new ConnectionInfo
                        {
                            DeviceId = request.DeviceId,
                            IpAddress = request.IpAddress,
                            Port = request.Port,
                            CommPassword = commPassword,
                            ConnectedAt = DateTime.UtcNow
                        };
                    }
                    Log($"  Connection successful, connection info stored");
                }
                else
                {
                    Log($"  Connection failed: {result.ErrorMessage}");
                }

                return Ok(new ApiResponse
                {
                    Success = result.Success,
                    Message = result.ErrorMessage,
                    ErrorCode = result.ErrorCode
                });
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
                        var adapter = (ZKTecoPushAdapter)adapterObj;
                        adapter.DisconnectAsync().Wait();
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
                // Use GetAdapterWithReconnect which handles auto-reconnect
                var adapterResult = await GetAdapterWithReconnectAsync(deviceId);
                
                if (!adapterResult.Success || adapterResult.Adapter == null)
                {
                    Log($"  GetUsers failed: {adapterResult.Message}");
                    return Ok(ApiResponse.Error(adapterResult.Message ?? "Device not connected and reconnect failed"));
                }

                var adapter = adapterResult.Adapter;
                
                Log($"  Calling adapter.GetUsersAsync()...");
                var result = await adapter.GetUsersAsync();
                
                if (result.Success)
                {
                    Log($"  GetUsers success, returned {result.Data?.Count() ?? 0} users");
                    var users = result.Data.Select(u => new UserDto
                    {
                        Id = u.Id,
                        Name = u.Name,
                        CardNumber = u.CardNumber,
                        Privilege = (int)u.Privilege,
                        Enabled = u.Enabled
                    });
                    return Ok(ApiResponse.Ok(users));
                }
                
                Log($"  GetUsers failed: {result.ErrorMessage}");
                return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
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

                var person = new Person
                {
                    Id = user.Id,
                    Name = user.Name,
                    CardNumber = user.CardNumber,
                    Privilege = (UserPrivilege)user.Privilege,
                    Enabled = user.Enabled
                };

                var result = await adapter.AddUserAsync(person);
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

        [HttpPut]
        [Route("{deviceId}/users/{userId}")]
        public async Task<IHttpActionResult> UpdateUser(string deviceId, string userId, [FromBody] UserDto user)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                var person = new Person
                {
                    Id = userId,
                    Name = user.Name,
                    CardNumber = user.CardNumber,
                    Privilege = (UserPrivilege)user.Privilege,
                    Enabled = user.Enabled
                };

                var result = await adapter.UpdateUserAsync(person);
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

        [HttpDelete]
        [Route("{deviceId}/users/{userId}")]
        public async Task<IHttpActionResult> DeleteUser(string deviceId, string userId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                var result = await adapter.DeleteUserAsync(userId);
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

                var adapter = adapterResult.Adapter;
                var result = await adapter.GetLogsAsync(start, end);
                
                if (result.Success)
                {
                    var logs = result.Data.Select(a => new AttendanceDto
                    {
                        UserId = a.UserId,
                        Time = a.Timestamp,
                        Status = (int)a.State,
                        VerifyMode = (int)a.VerifyMode
                    });
                    return Ok(ApiResponse.Ok(logs));
                }
                return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
            }
            catch (Exception ex)
            {
                Log($"  GetAttendance exception: {ex.Message}");
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/door/open")]
        public async Task<IHttpActionResult> OpenDoor(string deviceId, [FromUri] int doorId = 1, [FromUri] int delay = 5)
        {
            Log($"OpenDoor called - deviceId: {deviceId}, doorId: {doorId}, delay: {delay}");
            try
            {
                var adapterResult = await GetAdapterWithReconnectAsync(deviceId);
                if (!adapterResult.Success || adapterResult.Adapter == null)
                    return Ok(ApiResponse.Error(adapterResult.Message ?? "Device not connected"));

                var result = await adapterResult.Adapter.OpenDoorAsync(doorId, delay);
                return Ok(new ApiResponse { Success = result.Success, Message = result.ErrorMessage, ErrorCode = result.ErrorCode });
            }
            catch (Exception ex)
            {
                Log($"OpenDoor exception: {ex.Message}");
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/door/lock")]
        public async Task<IHttpActionResult> LockDoor(string deviceId, [FromUri] int doorId = 1)
        {
            Log($"LockDoor called - deviceId: {deviceId}, doorId: {doorId}");
            try
            {
                var adapterResult = await GetAdapterWithReconnectAsync(deviceId);
                if (!adapterResult.Success || adapterResult.Adapter == null)
                    return Ok(ApiResponse.Error(adapterResult.Message ?? "Device not connected"));

                var result = await adapterResult.Adapter.LockDoorAsync(doorId);
                return Ok(new ApiResponse { Success = result.Success, Message = result.ErrorMessage, ErrorCode = result.ErrorCode });
            }
            catch (Exception ex)
            {
                Log($"LockDoor exception: {ex.Message}");
                return Ok(ApiResponse.Error(ex.Message));
            }
        }

        [HttpPost]
        [Route("{deviceId}/reboot")]
        public async Task<IHttpActionResult> Reboot(string deviceId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                var result = await adapter.RebootAsync();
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
        [Route("{deviceId}/sync-time")]
        public async Task<IHttpActionResult> SyncTime(string deviceId)
        {
            try
            {
                var adapter = GetAdapter(deviceId);
                if (adapter == null)
                    return Ok(ApiResponse.Error("Device not connected"));

                var result = await adapter.SyncTimeAsync();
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
        [Route("{deviceId}/info")]
        public async Task<IHttpActionResult> GetDeviceInfo(string deviceId)
        {
            try
            {
                var adapterResult = await GetAdapterWithReconnectAsync(deviceId);
                if (!adapterResult.Success || adapterResult.Adapter == null)
                    return Ok(ApiResponse.Error(adapterResult.Message ?? "Device not connected"));

                var adapter = adapterResult.Adapter;

                int userCount = 0;
                int logCount = 0;

                var usersResult = await adapter.GetUsersAsync();
                if (usersResult.Success && usersResult.Data != null)
                    userCount = usersResult.Data.Count();

                var logsResult = await adapter.GetLogsAsync(null, null);
                if (logsResult.Success && logsResult.Data != null)
                    logCount = logsResult.Data.Count();

                return Ok(ApiResponse.Ok(new DeviceInfoDto
                {
                    SerialNumber = deviceId,
                    Model = "ZKTeco Push SDK Device",
                    FirmwareVersion = "Unknown",
                    DeviceTime = DateTime.Now,
                    UserCount = userCount,
                    LogCount = logCount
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

        private ZKTecoPushAdapter GetOrCreateAdapter(string deviceId)
        {
            lock (_devices)
            {
                if (!_devices.TryGetValue(deviceId, out var adapterObj))
                {
                    var adapter = new ZKTecoPushAdapter();
                    
                    // Subscribe to events
                    adapter.OnAttendance += (sender, evt) => OnDeviceEvent(deviceId, "attendance", evt);
                    adapter.OnAccess += (sender, evt) => OnDeviceEvent(deviceId, "access", evt);
                    adapter.OnAlarm += (sender, evt) => OnDeviceEvent(deviceId, "alarm", evt);
                    adapter.OnDoor += (sender, evt) => OnDeviceEvent(deviceId, "door", evt);
                    
                    _devices[deviceId] = adapter;
                    
                    lock (_eventLock)
                    {
                        _eventBuffers[deviceId] = new List<DeviceEvent>();
                    }
                    
                    return adapter;
                }
                return (ZKTecoPushAdapter)adapterObj;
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

        private ZKTecoPushAdapter GetAdapter(string deviceId)
        {
            lock (_devices)
            {
                _devices.TryGetValue(deviceId, out var adapterObj);
                return (ZKTecoPushAdapter)adapterObj;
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
            ZKTecoPushAdapter adapter = null;
            lock (_devices)
            {
                _devices.TryGetValue(deviceId, out var adapterObj);
                adapter = adapterObj as ZKTecoPushAdapter;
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
                var connectResult = await adapter.ConnectAsync(connInfo.IpAddress, connInfo.Port, connInfo.CommPassword);
                
                if (!connectResult.Success)
                {
                    Log($"  Auto-reconnect failed: {connectResult.ErrorMessage}");
                    return new AdapterResult 
                    { 
                        Success = false, 
                        Message = $"Auto-reconnect failed: {connectResult.ErrorMessage}" 
                    };
                }

                Log($"  Auto-reconnect successful");
                return new AdapterResult { Success = true, Adapter = adapter, Reconnected = true };
            }

            // Case 2: Adapter exists - verify SDK connection is still valid
            Log($"  Checking SDK connection validity...");
            var validResult = await ((HAL.Contracts.IDeviceAdapter)adapter).IsConnectionValidAsync();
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
            var reconnectResult = await adapter.ConnectAsync(connInfo.IpAddress, connInfo.Port, connInfo.CommPassword);
            
            if (!reconnectResult.Success)
            {
                Log($"  Reconnect failed: {reconnectResult.ErrorMessage}");
                return new AdapterResult 
                { 
                    Success = false, 
                    Message = $"Reconnect failed: {reconnectResult.ErrorMessage}" 
                };
            }

            Log($"  Reconnect successful");
            return new AdapterResult { Success = true, Adapter = adapter, Reconnected = true };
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
        public string CommPassword { get; set; }
        public DateTime ConnectedAt { get; set; }
    }

    /// <summary>
    /// Result of GetAdapterWithReconnectAsync
    /// </summary>
    public class AdapterResult
    {
        public bool Success { get; set; }
        public ZKTecoPushAdapter Adapter { get; set; }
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
        public int UserCount { get; set; }
        public int LogCount { get; set; }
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
