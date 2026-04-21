using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;
using Newtonsoft.Json;

namespace HAL.Adapters.ZKTeco
{
    /// <summary>
    /// HTTP client for communicating with the ZKTeco Bridge (32-bit process).
    /// Used when the main process is 64-bit.
    /// </summary>
    public class ZKTecoBridgeClient : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _baseUrl;
        private Process _bridgeProcess;
        private bool _disposed;
        private string _lastErrorMessage;

        public ZKTecoBridgeClient(string baseUrl = "http://localhost:8082/")
        {
            _baseUrl = baseUrl.TrimEnd('/') + "/";
            // Some devices/operations can legitimately take > 60s (especially when the bridge reconnects).
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(300) };
        }
        
        /// <summary>
        /// Creates a cancellation token with the specified timeout.
        /// </summary>
        private CancellationToken CreateTimeoutToken(int timeoutSeconds = 300)
        {
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            return cts.Token;
        }

        /// <summary>
        /// Gets the last error message from bridge operations.
        /// </summary>
        public string LastErrorMessage => _lastErrorMessage;

        /// <summary>
        /// Gets the full path where the bridge executable is expected to be found.
        /// Tries the current directory first, then falls back to the bridge's build output.
        /// </summary>
        public static string GetBridgePath()
        {
            var currentDir = AppDomain.CurrentDomain.BaseDirectory;

            var bridgeInCurrentDir = System.IO.Path.Combine(currentDir, "HAL.ZKTecoBridge.exe");
            if (System.IO.File.Exists(bridgeInCurrentDir))
            {
                return bridgeInCurrentDir;
            }

            // Remonter jusqu'à la racine de la solution
            var solutionDir = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(currentDir, "..", "..", "..", ".."));

            var bridgeBuildPath = System.IO.Path.Combine(
                solutionDir,
                "HAL.ZKTecoBridge",
                "bin",
                "x86",
                "Debug",
                "net48",
                "HAL.ZKTecoBridge.exe");

            if (System.IO.File.Exists(bridgeBuildPath))
            {
                return bridgeBuildPath;
            }

            return bridgeBuildPath;
        }
        
        /// <summary>
        /// Gets the working directory for the bridge process.
        /// This should be the directory where the bridge was built to ensure correct DLL loading.
        /// </summary>
        public static string GetBridgeWorkingDirectory()
        {
            var bridgePath = GetBridgePath();
            return System.IO.Path.GetDirectoryName(bridgePath);
        }

        /// <summary>
        /// Ensures the bridge process is running with retry logic up to 10 seconds.
        /// </summary>
        public async Task<bool> EnsureBridgeRunningAsync()
        {
            _lastErrorMessage = null;

            // Check if bridge is already responding
            try
            {
                bool healthy;
                using (var response = await _httpClient.GetAsync(_baseUrl + "api/device/health"))
                    healthy = response.IsSuccessStatusCode;
                if (healthy)
                {
                    Debug.WriteLine("[ZKTecoBridge] Bridge is already running and responding.");
                    return true;
                }
            }
            catch { }

            // Start the bridge process
            try
            {
                var bridgePath = GetBridgePath();
                var workingDirectory = GetBridgeWorkingDirectory();

                Debug.WriteLine($"[ZKTecoBridge] Looking for bridge at: {bridgePath}");
                Debug.WriteLine($"[ZKTecoBridge] Working directory: {workingDirectory}");
                Debug.WriteLine($"[ZKTecoBridge] Bridge exists: {System.IO.File.Exists(bridgePath)}");

                if (!System.IO.File.Exists(bridgePath))
                {
                    _lastErrorMessage = $"ZKTeco Bridge executable not found at: {bridgePath}";
                    Debug.WriteLine($"[ZKTecoBridge] ERROR: {_lastErrorMessage}");
                    return false;
                }

                Debug.WriteLine($"[ZKTecoBridge] Starting bridge process...");

                var startInfo = new ProcessStartInfo
                {
                    FileName = bridgePath,
                    Arguments = _baseUrl,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = workingDirectory,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                _bridgeProcess = Process.Start(startInfo);
                
                if (_bridgeProcess == null)
                {
                    _lastErrorMessage = "Failed to start bridge process - Process.Start returned null.";
                    Debug.WriteLine($"[ZKTecoBridge] ERROR: {_lastErrorMessage}");
                    return false;
                }

                Debug.WriteLine($"[ZKTecoBridge] Process started with PID: {_bridgeProcess.Id}");
                
                // Retry health check for up to 10 seconds
                const int maxRetries = 20;
                const int delayMs = 500;
                
                for (int i = 0; i < maxRetries; i++)
                {
                    await Task.Delay(delayMs);

                    if (_bridgeProcess.HasExited)
                    {
                        var stdOut = _bridgeProcess.StandardOutput.ReadToEnd();
                        var stdErr = _bridgeProcess.StandardError.ReadToEnd();
                        _lastErrorMessage = $"Bridge process exited early. Output: {stdOut} Error: {stdErr}";
                        Debug.WriteLine($"[ZKTecoBridge] ERROR: {_lastErrorMessage}");
                        return false;
                    }

                    try
                    {
                        bool healthy;
                        using (var response = await _httpClient.GetAsync(_baseUrl + "api/device/health"))
                            healthy = response.IsSuccessStatusCode;
                        if (healthy)
                        {
                            Debug.WriteLine($"[ZKTecoBridge] Bridge is running and responding after {(i + 1) * delayMs}ms.");
                            return true;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (i == maxRetries - 1)
                        {
                            _lastErrorMessage = $"Bridge health check failed after {maxRetries * delayMs}ms: {ex.Message}";
                            Debug.WriteLine($"[ZKTecoBridge] ERROR: {_lastErrorMessage}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _lastErrorMessage = $"Failed to start bridge: {ex.Message}";
                Debug.WriteLine($"[ZKTecoBridge] ERROR: {_lastErrorMessage}");
                Debug.WriteLine($"[ZKTecoBridge] StackTrace: {ex.StackTrace}");
            }

            return false;
        }

        public async Task<OperationResult> ConnectAsync(string deviceId, string ipAddress, int port, Dictionary<string, object> options)
        {
            var request = new
            {
                DeviceId = deviceId,
                IpAddress = ipAddress,
                Port = port,
                Options = options
            };

            var response = await PostAsync("api/device/connect", request);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> DisconnectAsync(string deviceId)
        {
            var request = new { DeviceId = deviceId };
            var response = await PostAsync("api/device/disconnect", request);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(string deviceId, CancellationToken ct = default)
        {
            var response = await GetAsync($"api/device/{deviceId}/users", ct);
            var result = JsonConvert.DeserializeObject<BridgeDataResponse<List<BridgeUser>>>(response);
            
            if (result.Success && result.Data != null)
            {
                var users = result.Data.Select(u => new Person
                {
                    Id = u.Id,
                    Name = u.Name,
                    CardNumber = u.CardNumber,
                    Privilege = (UserPrivilege)u.Privilege,
                    Enabled = u.Enabled
                });
                return OperationResult<IEnumerable<Person>>.Ok(users);
            }
            
            return OperationResult<IEnumerable<Person>>.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> AddUserAsync(string deviceId, Person person)
        {
            var user = new
            {
                Id = person.Id,
                Name = person.Name,
                CardNumber = person.CardNumber,
                Privilege = (int)person.Privilege,
                Enabled = person.Enabled
            };

            var response = await PostAsync($"api/device/{deviceId}/users", user);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> UpdateUserAsync(string deviceId, Person person)
        {
            var user = new
            {
                Id = person.Id,
                Name = person.Name,
                CardNumber = person.CardNumber,
                Privilege = (int)person.Privilege,
                Enabled = person.Enabled
            };

            var response = await PutAsync($"api/device/{deviceId}/users/{person.Id}", user);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> DeleteUserAsync(string deviceId, string userId)
        {
            var response = await DeleteAsync($"api/device/{deviceId}/users/{userId}");
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult<IEnumerable<AttendanceLog>>> GetAttendanceAsync(string deviceId, DateTime? start = null, DateTime? end = null)
        {
            var url = $"api/device/{deviceId}/attendance";
            if (start.HasValue) url += $"?start={start.Value:O}";
            if (end.HasValue) url += (start.HasValue ? "&" : "?") + $"end={end.Value:O}";

            var response = await GetAsync(url);
            var result = JsonConvert.DeserializeObject<BridgeDataResponse<List<BridgeAttendance>>>(response);
            
            if (result.Success && result.Data != null)
            {
                var records = result.Data.Select(a => new AttendanceLog
                {
                    UserId = a.UserId,
                    Timestamp = a.Time,
                    State = (AttendanceState)a.Status,
                    VerifyMode = (VerifyMode)a.VerifyMode
                });
                return OperationResult<IEnumerable<AttendanceLog>>.Ok(records);
            }
            
            return OperationResult<IEnumerable<AttendanceLog>>.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> OpenDoorAsync(string deviceId, int doorId, int delaySeconds = 5, CancellationToken ct = default)
        {
            var response = await PostAsync($"api/device/{deviceId}/door/open?doorId={doorId}&delay={delaySeconds}", null, ct);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            return result.Success
                ? OperationResult.Ok()
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> LockDoorAsync(string deviceId, int doorId, CancellationToken ct = default)
        {
            var response = await PostAsync($"api/device/{deviceId}/door/lock?doorId={doorId}", null, ct);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            return result.Success
                ? OperationResult.Ok()
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> SyncTimeAsync(string deviceId)
        {
            var response = await PostAsync($"api/device/{deviceId}/sync-time", null);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);

            return result.Success
                ? OperationResult.Ok()
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> RebootAsync(string deviceId)
        {
            var response = await PostAsync($"api/device/{deviceId}/reboot", null);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);

            return result.Success
                ? OperationResult.Ok()
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(string deviceId)
        {
            var response = await GetAsync($"api/device/{deviceId}/info");
            var result = JsonConvert.DeserializeObject<BridgeDataResponse<BridgeDeviceInfo>>(response);
            
            if (result.Success && result.Data != null)
            {
                var info = new DeviceInfo
                {
                    SerialNumber = result.Data.SerialNumber,
                    Model = result.Data.Model,
                    FirmwareVersion = result.Data.FirmwareVersion,
                    DeviceTime = result.Data.DeviceTime,
                    UserCount = result.Data.UserCount,
                    LogCount = result.Data.LogCount
                };
                return OperationResult<DeviceInfo>.Ok(info);
            }
            
            return OperationResult<DeviceInfo>.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> StartRealTimeEventsAsync(string deviceId)
        {
            var response = await PostAsync($"api/device/{deviceId}/events/start", null);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult> StopRealTimeEventsAsync(string deviceId)
        {
            var response = await PostAsync($"api/device/{deviceId}/events/stop", null);
            var result = JsonConvert.DeserializeObject<BridgeResponse>(response);
            
            return result.Success 
                ? OperationResult.Ok() 
                : OperationResult.Fail(result.Message, result.ErrorCode);
        }

        public async Task<OperationResult<List<BridgeEvent>>> GetEventsAsync(string deviceId, DateTime? since = null)
        {
            try
            {
                var url = $"api/device/{deviceId}/events";
                if (since.HasValue)
                {
                    url += $"?since={Uri.EscapeDataString(since.Value.ToString("O"))}";
                }
                
                string json;
                using (var response = await _httpClient.GetAsync(_baseUrl + url))
                    json = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<BridgeDataResponse<List<BridgeEvent>>>(json);
                
                if (result.Success)
                    return OperationResult<List<BridgeEvent>>.Ok(result.Data);
                
                return OperationResult<List<BridgeEvent>>.Fail(result.Message);
            }
            catch (Exception ex)
            {
                return OperationResult<List<BridgeEvent>>.Fail($"Bridge error: {ex.Message}");
            }
        }

        /// <summary>
        /// Checks the health of a specific device connection in the bridge.
        /// Returns information about whether the device is registered and SDK connection is valid.
        /// </summary>
        public async Task<OperationResult<DeviceHealthInfo>> CheckDeviceHealthAsync(string deviceId)
        {
            try
            {
                string json;
                using (var response = await _httpClient.GetAsync(_baseUrl + $"api/device/{deviceId}/health"))
                    json = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<BridgeDataResponse<DeviceHealthInfo>>(json);
                
                if (result.Success)
                    return OperationResult<DeviceHealthInfo>.Ok(result.Data);
                
                return OperationResult<DeviceHealthInfo>.Fail(result.Message);
            }
            catch (Exception ex)
            {
                return OperationResult<DeviceHealthInfo>.Fail($"Bridge health check error: {ex.Message}");
            }
        }

        /// <summary>
        /// Checks if the bridge is alive and restarts it if necessary.
        /// This should be called before any bridge operation to ensure connectivity.
        /// </summary>
        /// <returns>True if bridge is running and responding, false otherwise.</returns>
        public async Task<OperationResult<bool>> EnsureBridgeAliveAsync()
        {
            try
            {
                // Quick health check
                bool isAlive;
                using (var response = await _httpClient.GetAsync(_baseUrl + "api/device/health"))
                    isAlive = response.IsSuccessStatusCode;
                if (isAlive)
                {
                    Debug.WriteLine("[ZKTecoBridge] Health check: Bridge is alive.");
                    return OperationResult<bool>.Ok(true);
                }
            }
            catch (HttpRequestException)
            {
                Debug.WriteLine("[ZKTecoBridge] Health check: Bridge not responding, will attempt restart.");
            }
            catch (TaskCanceledException)
            {
                Debug.WriteLine("[ZKTecoBridge] Health check: Timeout - bridge not responding.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ZKTecoBridge] Health check error: {ex.Message}");
            }

            // Bridge is not responding, try to restart it
            Debug.WriteLine("[ZKTecoBridge] Attempting to restart bridge...");
            var started = await EnsureBridgeRunningAsync();
            
            if (started)
            {
                Debug.WriteLine("[ZKTecoBridge] Bridge restarted successfully.");
                return OperationResult<bool>.Ok(true);
            }
            
            return OperationResult<bool>.Fail($"Bridge is not running and could not be started. Last error: {_lastErrorMessage}");
        }

        private async Task<string> GetAsync(string url, CancellationToken ct = default)
        {
            using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, CreateTimeoutToken()))
            using (var response = await _httpClient.GetAsync(_baseUrl + url, linkedCts.Token))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        private async Task<string> PostAsync(string url, object data, CancellationToken ct = default)
        {
            using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, CreateTimeoutToken()))
            {
                var json = data != null ? JsonConvert.SerializeObject(data) : "";
                using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
                using (var response = await _httpClient.PostAsync(_baseUrl + url, content, linkedCts.Token))
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsStringAsync();
                }
            }
        }

        private async Task<string> PutAsync(string url, object data, CancellationToken ct = default)
        {
            using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, CreateTimeoutToken()))
            {
                var json = JsonConvert.SerializeObject(data);
                using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
                using (var response = await _httpClient.PutAsync(_baseUrl + url, content, linkedCts.Token))
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsStringAsync();
                }
            }
        }

        private async Task<string> DeleteAsync(string url, CancellationToken ct = default)
        {
            using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, CreateTimeoutToken()))
            using (var response = await _httpClient.DeleteAsync(_baseUrl + url, linkedCts.Token))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _httpClient?.Dispose();
            
            try
            {
                if (_bridgeProcess != null && !_bridgeProcess.HasExited)
                {
                    _bridgeProcess.Kill();
                    _bridgeProcess.Dispose();
                }
            }
            catch { }
        }

        // DTOs
        private class BridgeResponse
        {
            public bool Success { get; set; }
            public string Message { get; set; }
            public string ErrorCode { get; set; }
        }

        private class BridgeDataResponse<T> : BridgeResponse
        {
            public T Data { get; set; }
        }

        private class BridgeUser
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string CardNumber { get; set; }
            public int Privilege { get; set; }
            public bool Enabled { get; set; }
        }

        private class BridgeAttendance
        {
            public string UserId { get; set; }
            public DateTime Time { get; set; }
            public int Status { get; set; }
            public int VerifyMode { get; set; }
        }

        private class BridgeDeviceInfo
        {
            public string SerialNumber { get; set; }
            public string Model { get; set; }
            public string FirmwareVersion { get; set; }
            public DateTime? DeviceTime { get; set; }
            public int UserCount { get; set; }
            public int LogCount { get; set; }
        }

        public class BridgeEvent
        {
            public string DeviceId { get; set; }
            public string EventType { get; set; }
            public DateTime Timestamp { get; set; }
            public object Data { get; set; }
        }

        /// <summary>
        /// Health information for a device connection in the bridge
        /// </summary>
        public class DeviceHealthInfo
        {
            public string DeviceId { get; set; }
            public bool RegisteredInBridge { get; set; }
            public bool SdkConnectionValid { get; set; }
            public string AdapterStatus { get; set; }
            public bool NeedsReconnect { get; set; }
        }
    }
}
