using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using HAL.Core.Events;
using HAL.Core.Interfaces;
using HAL.Kernel;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Enums;
using HAL.Kernel.Models;
using HAL.Kernel.Results;
using HAL.Contracts;
using IAdapter = HAL.Runtime.Adapters.IAdapter;


namespace HAL.Adapters.Hikvision
{
    /// <summary>
    /// Web-based Hikvision adapter that communicates via HTTP/ISAPI
    /// Bypasses native SDK issues by using web APIs directly
    /// </summary>
    public class WebHikvisionAdapter : IDeviceAdapter, IAdapter
    {
        private DeviceIdentity _identity;
        private DeviceStatus _status = DeviceStatus.Disconnected;
        private HttpClient _httpClient;
        private string _username;
        private string _password;
        private readonly List<ICapability> _capabilities;
        private bool _isListening;

        public DeviceIdentity Identity => _identity;
        public string VendorName => "Hikvision";
        public HAL.Kernel.Enums.DeviceStatus Status => _status;
        public IntPtr Handle => IntPtr.Zero;
        public IEnumerable<ICapability> Capabilities => _capabilities;

        // IAdapter implementation
        HAL.Core.Enums.DeviceStatus IAdapter.Status => (HAL.Core.Enums.DeviceStatus)(int)_status;
        HAL.Configuration.Models.SdkDefinition IAdapter.Configuration => new HAL.Configuration.Models.SdkDefinition { Sdk = new HAL.Configuration.Models.SdkInfo { Name = VendorName } };

        // IRealTimeDevice implementation
        public bool IsListening => _isListening;
        public event EventHandler<AttendanceEvent> OnAttendance;
        public event EventHandler<AccessEvent> OnAccess;
        public event EventHandler<AlarmEvent> OnAlarm;
        public event EventHandler<DoorEvent> OnDoor;
        public event EventHandler<ConnectionEvent> OnConnection;

        public WebHikvisionAdapter()
        {
            // Create HttpClientHandler with SSL certificate validation disabled for self-signed certs
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                AllowAutoRedirect = true
            };
            
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            
            _capabilities = new List<ICapability>
            {
                new CapabilityDefinition
                {
                    CapabilityId = "device.info",
                    Category = "DeviceManagement",
                    Description = "Get device info (serial, model, firmware)",
                },
                new CapabilityDefinition
                {
                    CapabilityId = "device.time",
                    Category = "DeviceManagement",
                    Description = "Sync device time",
                },
                new CapabilityDefinition
                {
                    CapabilityId = "attendance.users",
                    Category = "Attendance",
                    Description = "Manage attendance users",
                }
            };
        }

        public async Task<OperationResult> ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options = null, CancellationToken ct = default)
        {
            if (identity == null) throw new ArgumentNullException(nameof(identity));

            try
            {
                string ipAddress = identity.IpAddress;
                int port = identity.Port;
                
                _username = GetOpt(options, "username", "admin");
                _password = GetOpt(options, "password", "");

                // Determine protocol based on port
                string protocol = port == 443 ? "https" : "http";
                string baseUrl = $"{protocol}://{ipAddress}:{port}";
                
                // Force TLS 1.2 for compatibility with older devices
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                ServicePointManager.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => true;
                
                // Recreate HttpClient with credentials for Digest authentication
                var handler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                    AllowAutoRedirect = true,
                    Credentials = new NetworkCredential(_username, _password),
                    PreAuthenticate = false, // Don't pre-authenticate, let the 401 challenge trigger auth
                    UseDefaultCredentials = false
                };
                
                _httpClient = new HttpClient(handler)
                {
                    Timeout = TimeSpan.FromSeconds(15)
                };

                // Test connection by attempting to get device info
                var testUrl = $"{baseUrl}/ISAPI/System/deviceInfo";
                
                try
                {
                    // Set a timeout for the request
                    var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
                    
                    var response = await _httpClient.GetAsync(testUrl, linkedCts.Token);
                    
                    if (response.IsSuccessStatusCode)
                    {
                        _identity = identity;
                        _status = DeviceStatus.Connected;
                        return OperationResult.Ok();
                    }
                    else
                    {
                        var content = await response.Content.ReadAsStringAsync();
                        return OperationResult.Fail($"HTTP {response.StatusCode}: {content}");
                    }
                }
                catch (HttpRequestException httpEx)
                {
                    // If HTTPS fails on port 443, try HTTP on port 80 as fallback
                    if (port == 443)
                    {
                        try
                        {
                            baseUrl = $"http://{ipAddress}:80";
                            testUrl = $"{baseUrl}/ISAPI/System/deviceInfo";
                            var fallbackResponse = await _httpClient.GetAsync(testUrl, ct);
                            
                            if (fallbackResponse.IsSuccessStatusCode)
                            {
                                _identity = identity;
                                _status = DeviceStatus.Connected;
                                return OperationResult.Ok();
                            }
                        }
                        catch (Exception fallbackEx)
                        {
                            return OperationResult.Fail($"Connection failed on both HTTPS (443) and HTTP (80). HTTPS error: {httpEx.Message}. HTTP error: {fallbackEx.Message}");
                        }
                    }
                    throw;
                }
                catch (TaskCanceledException)
                {
                    return OperationResult.Fail($"Connection timeout after 10 seconds. Device {ipAddress}:{port} is not responding.");
                }
            }
            catch (Exception ex)
            {
                _status = DeviceStatus.Disconnected;
                // Build detailed error message
                var sb = new StringBuilder();
                sb.Append($"Connection error: {ex.GetType().Name}: {ex.Message}");
                
                if (ex.InnerException != null)
                {
                    sb.Append($" | Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                }
                
                System.Diagnostics.Debug.WriteLine($"[WebHikvisionAdapter] {sb}");
                return OperationResult.Fail(sb.ToString());
            }
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, CancellationToken ct = default)
        {
            var identity = DeviceIdentity.CreateTcp(VendorName, ipAddress, port);
            return ConnectAsync(identity, null, ct);
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct = default)
        {
            var identity = DeviceIdentity.CreateTcp(VendorName, ipAddress, port);
            return ConnectAsync(identity, options, ct);
        }

        public Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                _status = DeviceStatus.Disconnected;
                _httpClient?.Dispose();
                _httpClient = new HttpClient();
                return OperationResult.Ok();
            }, ct);
        }

        public Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default)
        {
            if (_status != DeviceStatus.Connected)
                return Task.FromResult(OperationResult<DeviceInfo>.Fail("Device not connected"));

            return Task.Run(async () =>
            {
                try
                {
                    string baseUrl = $"http://{_identity.IpAddress}:{_identity.Port}";
                    var response = await _httpClient.GetAsync($"{baseUrl}/ISAPI/System/deviceInfo");

                    var info = new DeviceInfo
                    {
                        Manufacturer = "Hikvision",
                        Model = "Hikvision Device",
                        Properties = new Dictionary<string, object>
                        {
                            ["IpAddress"] = _identity.IpAddress,
                            ["Port"] = _identity.Port,
                            ["VendorName"] = VendorName
                        }
                    };

                    if (response.IsSuccessStatusCode)
                    {
                        var xml = await response.Content.ReadAsStringAsync();

                        // Parse XML fields with regex (no XmlDocument dependency needed)
                        info.SerialNumber    = GetXmlValue(xml, "serialNumber");
                        info.Model          = GetXmlValue(xml, "model") ?? GetXmlValue(xml, "deviceName") ?? "Hikvision Device";
                        info.FirmwareVersion = GetXmlValue(xml, "firmwareVersion") ?? GetXmlValue(xml, "softwareVersion");
                        info.MacAddress     = GetXmlValue(xml, "macAddress");
                        info.DeviceType     = GetXmlValue(xml, "deviceType");
                    }

                    return OperationResult<DeviceInfo>.Ok(info);
                }
                catch (Exception ex)
                {
                    // Return partial info even on error
                    var fallback = new DeviceInfo
                    {
                        Manufacturer = "Hikvision",
                        Properties = new Dictionary<string, object>
                        {
                            ["IpAddress"] = _identity.IpAddress,
                            ["Port"] = _identity.Port,
                            ["VendorName"] = VendorName,
                            ["Error"] = ex.Message
                        }
                    };
                    return OperationResult<DeviceInfo>.Ok(fallback);
                }
            }, ct);
        }

        /// <summary>Extracts the text content of a simple XML element by tag name.</summary>
        private static string GetXmlValue(string xml, string tag)
        {
            var match = Regex.Match(xml, $@"<{tag}[^>]*>(.*?)</{tag}>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }

        public bool HasCapability(string capabilityId) =>
            _capabilities.Any(c => string.Equals(c.CapabilityId, capabilityId, StringComparison.OrdinalIgnoreCase));

        public ICapability GetCapability(string capabilityId) =>
            _capabilities.FirstOrDefault(c => string.Equals(c.CapabilityId, capabilityId, StringComparison.OrdinalIgnoreCase));

        public Task<OperationResult<T>> ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            // device.info/get
            if (typeof(T) == typeof(DeviceInfo) &&
                string.Equals(capabilityId, "device.info", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(operation, "get", StringComparison.OrdinalIgnoreCase))
            {
                return GetDeviceInfoAsync(ct).ContinueWith(t =>
                {
                    var res = t.Result;
                    if (!res.Success) return OperationResult<T>.Fail(res.ErrorMessage);
                    return OperationResult<T>.Ok((T)(object)res.Data);
                }, ct);
            }

            // device.time/sync or get
            if (string.Equals(capabilityId, "device.time", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(operation, "sync", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(operation, "get", StringComparison.OrdinalIgnoreCase)))
            {
                // Return empty success - actual implementation would call the device
                return Task.FromResult(OperationResult<T>.Ok(default));
            }

            // attendance.users operations - not supported by web adapter
            if (string.Equals(capabilityId, "attendance.users", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(OperationResult<T>.Fail($"attendance.users operations are not supported by WebHikvisionAdapter. Use native HikvisionAdapter for card/user management."));
            }

            return Task.FromResult(OperationResult<T>.Fail($"ExecuteAsync<T> not supported for capability='{capabilityId}', operation='{operation}'"));
        }

        public Task<OperationResult> ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            if (_status != DeviceStatus.Connected)
                return Task.FromResult(OperationResult.Fail("Device not connected"));

            // Handle specific operations
            if (EqualsCapOp(capabilityId, "device.time", operation, "sync"))
            {
                return SyncDeviceTime(ct);
            }

            return Task.FromResult(OperationResult.Fail($"Capability '{capabilityId}' / operation '{operation}' not implemented for WebHikvisionAdapter."));
        }

        private bool EqualsCapOp(string capId, string expectedCap, string op, string expectedOp) =>
            string.Equals(capId, expectedCap, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(op, expectedOp, StringComparison.OrdinalIgnoreCase);

        private Task<OperationResult> SyncDeviceTime(CancellationToken ct)
        {
            return Task.Run(async () =>
            {
                try
                {
                    string baseUrl = $"http://{_identity.IpAddress}:{_identity.Port}";
                    var currentTime = DateTime.Now;
                    
                    // Sample ISAPI time sync request (structure may vary by device model)
                    var timeXml = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
                    <TimeSpanList version=""1.0"" xmlns=""http://www.hikvision.com/ver20/XMLSchema"">
                        <TimeSpan>
                            <enable>false</enable>
                            <timeType>ntp</timeType>
                            <syncEnable>true</syncEnable>
                            <syncPeriod>1</syncPeriod>
                            <timeValue>{currentTime:yyyy-MM-ddTHH:mm:ss}</timeValue>
                        </TimeSpan>
                    </TimeSpanList>";

                    var content = new StringContent(timeXml, Encoding.UTF8, "application/xml");
                    var response = await _httpClient.PutAsync($"{baseUrl}/ISAPI/System/time", content);

                    if (response.IsSuccessStatusCode)
                    {
                        return OperationResult.Ok();
                    }
                    else
                    {
                        return OperationResult.Fail($"Time sync failed: {response.StatusCode}");
                    }
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail($"Time sync error: {ex.Message}");
                }
            }, ct);
        }

        #region IRealTimeDevice Implementation

        public Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default)
        {
            // Web-based adapter does not support real-time push events
            // Use polling mode or native SDK adapter (HikvisionPushAdapter) for real-time events
            _isListening = false;
            return Task.FromResult(OperationResult.Fail("Real-time events not supported by WebHikvisionAdapter. Use polling mode or HikvisionPushAdapter for devices with Push SDK support."));
        }

        public Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default)
        {
            _isListening = false;
            return Task.FromResult(OperationResult.Ok());
        }

        #endregion

        public void Dispose()
        {
            _httpClient?.Dispose();
        }

        private static T GetOpt<T>(IDictionary<string, object> options, string key, T defaultValue)
        {
            if (options != null && options.TryGetValue(key, out var value))
            {
                if (value is T typedValue)
                    return typedValue;
                
                try
                {
                    return (T)Convert.ChangeType(value, typeof(T));
                }
                catch
                {
                    return defaultValue;
                }
            }
            return defaultValue;
        }

        // IAdapter interface implementations
        async Task<HAL.Core.Results.OperationResult> IAdapter.ConnectAsync(string ipAddress, int port, CancellationToken ct)
        {
            var identity = DeviceIdentity.CreateTcp(VendorName, ipAddress, port);
            var result = await ((IDeviceAdapter)this).ConnectAsync(identity, null, ct);
            return result.Success 
                ? HAL.Core.Results.OperationResult.Ok() 
                : HAL.Core.Results.OperationResult.Fail(result.ErrorMessage);
        }

        async Task<HAL.Core.Results.OperationResult> IAdapter.ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct)
        {
            var identity = DeviceIdentity.CreateTcp(VendorName, ipAddress, port);
            var result = await ((IDeviceAdapter)this).ConnectAsync(identity, options, ct);
            return result.Success 
                ? HAL.Core.Results.OperationResult.Ok() 
                : HAL.Core.Results.OperationResult.Fail(result.ErrorMessage);
        }

        async Task<HAL.Core.Results.OperationResult> IAdapter.DisconnectAsync(CancellationToken ct)
        {
            var result = await ((IDeviceAdapter)this).DisconnectAsync(ct);
            return result.Success 
                ? HAL.Core.Results.OperationResult.Ok() 
                : HAL.Core.Results.OperationResult.Fail(result.ErrorMessage);
        }

        async Task<HAL.Core.Results.OperationResult<HAL.Core.Models.DeviceInfo>> IAdapter.GetDeviceInfoAsync(CancellationToken ct)
        {
            var result = await ((IDeviceAdapter)this).GetDeviceInfoAsync(ct);
            if (!result.Success)
            {
                return HAL.Core.Results.OperationResult<HAL.Core.Models.DeviceInfo>.Fail(result.ErrorMessage);
            }
            
            // Convert Kernel DeviceInfo to Core DeviceInfo
            var coreDeviceInfo = new HAL.Core.Models.DeviceInfo
            {
                SerialNumber = result.Data.SerialNumber,
                Model = result.Data.Model,
                Manufacturer = result.Data.Manufacturer,
                FirmwareVersion = result.Data.FirmwareVersion,
                MacAddress = result.Data.MacAddress,
                IpAddress = _identity?.IpAddress,
                VendorName = VendorName
            };
            
            return HAL.Core.Results.OperationResult<HAL.Core.Models.DeviceInfo>.Ok(coreDeviceInfo);
        }

        async Task<HAL.Core.Results.OperationResult<T>> IAdapter.InvokeAsync<T>(string section, string operation, params object[] parameters)
        {
            // Not implemented for web-based adapter
            return HAL.Core.Results.OperationResult<T>.Fail($"InvokeAsync<{typeof(T).Name}> not supported for web-based Hikvision adapter");
        }

        async Task<HAL.Core.Results.OperationResult> IAdapter.InvokeAsync(string section, string operation, params object[] parameters)
        {
            // Not implemented for web-based adapter
            return HAL.Core.Results.OperationResult.Fail($"InvokeAsync not supported for web-based Hikvision adapter");
        }

        #region IEnrollmentDevice Implementation

        public Task<HAL.Core.Results.OperationResult<string>> ReadCardAsync(CancellationToken ct = default)
        {
            return Task.FromResult(HAL.Core.Results.OperationResult<string>.Fail("ReadCardAsync not implemented for web-based adapter"));
        }

        public Task<HAL.Core.Results.OperationResult<byte[]>> ScanFingerprintAsync(int fingerIndex, int qualityThreshold, CancellationToken ct = default)
        {
            return Task.FromResult(HAL.Core.Results.OperationResult<byte[]>.Fail("ScanFingerprintAsync not implemented for web-based adapter"));
        }

        public Task<HAL.Core.Results.OperationResult<byte[]>> ScanFaceAsync(CancellationToken ct = default)
        {
            return Task.FromResult(HAL.Core.Results.OperationResult<byte[]>.Fail("ScanFaceAsync not implemented for web-based adapter"));
        }

        #endregion

        #region IDeviceAdapter Connection Validation

        public Task<OperationResult<bool>> IsConnectionValidAsync(CancellationToken ct = default)
        {
            // Web adapter is stateless - check if we have credentials
            return Task.FromResult(OperationResult<bool>.Ok(_status == DeviceStatus.Connected && _httpClient != null));
        }

        public Task<OperationResult> EnsureConnectedOrReconnectAsync(CancellationToken ct = default)
        {
            // Web adapter is stateless - just check status
            if (_status == DeviceStatus.Connected)
            {
                return Task.FromResult(OperationResult.Ok());
            }
            return Task.FromResult(OperationResult.Fail("Device is not connected. Please reconnect."));
        }

        #endregion
    }
}