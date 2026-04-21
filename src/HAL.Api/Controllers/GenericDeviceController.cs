using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Api.Models;
using HAL.Core.Interfaces;
using HAL.Contracts;
using HAL.Kernel.Capabilities;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Generic device operations using capability-based API (v2).
    /// Supports any IDeviceAdapter implementation (domain-agnostic).
    /// Uses IDeviceRegistry for pure capability-based device access.
    /// </summary>
    [Authorize]
    [RoutePrefix("api/v2/devices")]
    public class GenericDeviceController : ApiController
    {
        private readonly IDeviceRegistry _deviceRegistry;
        private static readonly TimeSpan TcpPrecheckTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(90);

        public GenericDeviceController(IDeviceRegistry deviceRegistry)
        {
            _deviceRegistry = deviceRegistry;
        }

        /// <summary>
        /// Sync device time (v2 capability-based path).
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/sync-time")]
        public async Task<IHttpActionResult> SyncTime(string deviceId)
        {
            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
            {
                return NotFound();
            }

            // Preferred path when adapter also exposes core IDevice operations.
            var coreDevice = adapter as IDevice;
            if (coreDevice != null)
            {
                var result = await coreDevice.SyncTimeAsync();
                if (result.Success)
                {
                    return Ok(ApiResponse.Ok("Time synchronized"));
                }
                return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
            }

            // Fallback to capability execution.
            var execResult = await adapter.ExecuteAsync("device.time", "sync");
            if (execResult.Success)
            {
                return Ok(ApiResponse.Ok("Time synchronized"));
            }

            return Ok(ApiResponse.Error(execResult.ErrorMessage, execResult.ErrorCode));
        }

        /// <summary>
        /// Reboot device (v2 capability-based path).
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/reboot")]
        public async Task<IHttpActionResult> Reboot(string deviceId)
        {
            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
            {
                return NotFound();
            }

            // Preferred path when adapter also exposes core IDevice operations.
            var coreDevice = adapter as IDevice;
            if (coreDevice != null)
            {
                var result = await coreDevice.RebootAsync();
                if (result.Success)
                {
                    return Ok(ApiResponse.Ok("Device rebooting"));
                }
                return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
            }

            // Fallback to capability execution with common operation names.
            var execResult = await adapter.ExecuteAsync("device.control", "reboot");
            if (!execResult.Success)
            {
                execResult = await adapter.ExecuteAsync("device.control", "restart");
            }

            if (execResult.Success)
            {
                return Ok(ApiResponse.Ok("Device rebooting"));
            }

            return Ok(ApiResponse.Error(execResult.ErrorMessage, execResult.ErrorCode));
        }

        /// <summary>
        /// Get capabilities of a connected device.
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/capabilities")]
        public IHttpActionResult GetCapabilities(string deviceId)
        {
            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
            {
                return NotFound();
            }

            var capabilities = adapter.Capabilities.Select(c => new CapabilityResponse
            {
                CapabilityId = c.CapabilityId,
                Category = c.Category,
                Description = c.Description,
                IsSupported = c.IsSupported,
                Operations = c.Operations?.ToList() ?? new List<string>()
            });

            return Ok(ApiResponse<IEnumerable<CapabilityResponse>>.Ok(capabilities));
        }

        /// <summary>
        /// Get all connected devices.
        /// </summary>
        [HttpGet]
        [Route("")]
        public IHttpActionResult GetAll()
        {
            var devices = _deviceRegistry.ConnectedDevices.Select(kvp => new
            {
                deviceId = kvp.Value.Identity?.DeviceId ?? kvp.Key,
                ipAddress = kvp.Value.Identity?.IpAddress,
                port = kvp.Value.Identity?.Port,
                vendorName = kvp.Value.VendorName,
                status = kvp.Value.Status.ToString(),
                capabilities = kvp.Value.Capabilities.Select(c => c.CapabilityId).ToList()
            }).ToList();

            return Ok(ApiResponse<object>.Ok(devices));
        }

        /// <summary>
        /// Check if device supports a specific capability.
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/capabilities/{capabilityId}")]
        public IHttpActionResult GetCapability(string deviceId, string capabilityId)
        {
            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
            {
                return NotFound();
            }

            var capability = adapter.GetCapability(capabilityId);
            if (capability == null)
            {
                return Ok(ApiResponse.Error($"Capability not supported: {capabilityId}"));
            }

            var response = new CapabilityResponse
            {
                CapabilityId = capability.CapabilityId,
                Category = capability.Category,
                Description = capability.Description,
                IsSupported = capability.IsSupported,
                Operations = capability.Operations?.ToList() ?? new List<string>()
            };

            return Ok(ApiResponse<CapabilityResponse>.Ok(response));
        }

        /// <summary>
        /// Execute a capability-based operation on a device.
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/execute")]
        public async Task<IHttpActionResult> Execute(string deviceId, [FromBody] ExecuteRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.Capability) || string.IsNullOrEmpty(request.Operation))
            {
                return BadRequest("Capability and Operation are required");
            }

            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
            {
                return NotFound();
            }

            if (!adapter.HasCapability(request.Capability))
            {
                return Ok(ApiResponse.Error($"Capability not supported: {request.Capability}"));
            }

            var result = await adapter.ExecuteAsync<object>(
                request.Capability,
                request.Operation,
                request.Parameters);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(result.Data));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get devices that support a specific capability.
        /// </summary>
        [HttpGet]
        [Route("by-capability/{capabilityId}")]
        public IHttpActionResult GetDevicesByCapability(string capabilityId)
        {
            var adapters = _deviceRegistry.GetDevicesByCapability(capabilityId);
            var devices = adapters.Select(adapter => new DeviceResponse
            {
                DeviceId = adapter.Identity?.DeviceId ?? adapter.VendorName,
                IpAddress = adapter.Identity?.IpAddress,
                Port = adapter.Identity?.Port ?? 0,
                VendorName = adapter.VendorName,
                Status = adapter.Status.ToString()
            }).ToList();

            return Ok(ApiResponse<IEnumerable<DeviceResponse>>.Ok(devices));
        }

        /// <summary>
        /// Get device information using capability-based API.
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/info")]
        public async Task<IHttpActionResult> GetDeviceInfo(string deviceId)
        {
            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
            {
                return NotFound();
            }

            var result = await adapter.GetDeviceInfoAsync();
            if (result.Success)
            {
                var info = result.Data;
                // Build enriched response including identity info
                var enriched = new
                {
                    serialNumber  = info?.SerialNumber,
                    model         = info?.Model,
                    manufacturer  = info?.Manufacturer,
                    firmwareVersion = info?.FirmwareVersion,
                    macAddress    = info?.MacAddress,
                    deviceType    = info?.DeviceType,
                    ipAddress     = adapter.Identity?.IpAddress ?? info?.GetProperty<string>("IpAddress"),
                    port          = adapter.Identity?.Port,
                    vendorName    = adapter.VendorName,
                    userCount     = info?.GetStatistic<int>("UserCount"),
                    userCapacity  = info?.GetStatistic<int>("UserCapacity"),
                    logCount      = info?.GetStatistic<int>("LogCount"),
                    logCapacity   = info?.GetStatistic<int>("LogCapacity"),
                    storageTotal  = info?.GetStatistic<long>("StorageTotal"),
                    storageUsed   = info?.GetStatistic<long>("StorageUsed"),
                    storageFree   = info?.GetStatistic<long>("StorageFree")
                };
                return Ok(ApiResponse<object>.Ok(enriched));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Connect to a device using connection-agnostic parameters.
        /// Supports TCP/IP, Serial, and URI-based connections.
        /// </summary>
        [HttpPost]
        [Route("connect")]
        public async Task<IHttpActionResult> Connect([FromBody] ConnectRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.VendorName))
            {
                return BadRequest("VendorName is required");
            }

            try
            {
                // TCP/IP connection
                if (!string.IsNullOrEmpty(request.IpAddress) && request.Port > 0)
                {
                    // Fast path: if the same device is already connected in registry, return immediately.
                    var expectedDeviceId = $"{request.VendorName}_{request.IpAddress}_{request.Port}";
                    var existing = _deviceRegistry.GetDevice(expectedDeviceId);
                    if (existing != null && string.Equals(existing.Status.ToString(), "Connected", StringComparison.OrdinalIgnoreCase))
                    {
                        return Ok(ApiResponse<object>.Ok(new
                        {
                            DeviceId = existing.Identity?.DeviceId ?? expectedDeviceId,
                            Connected = true,
                            ConnectionType = "TcpIp",
                            Capabilities = existing.Capabilities?.Select(c => c.CapabilityId).ToList() ?? new List<string>()
                        }, "Device already connected"));
                    }

                    // Fail fast: if TCP port is unreachable, don't wait minutes before returning.
                    // ZKTeco devices are exempt: the CZKEM SDK only allows one TCP connection at a
                    // time per device. A raw TCP pre-check steals that single connection slot, causing
                    // the actual SDK Connect_Net call to fail. Let the bridge/SDK handle reachability.
                    bool isZkTeco = request.VendorName != null &&
                                    request.VendorName.IndexOf("ZKTeco", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isZkTeco)
                    {
                        var reachable = await IsTcpReachableAsync(request.IpAddress, request.Port, TcpPrecheckTimeout);
                        if (!reachable)
                        {
                            return Ok(ApiResponse.Error(
                                $"Unable to reach device at {request.IpAddress}:{request.Port}. Verify IP/port/network and try again.",
                                "NETWORK_UNREACHABLE"));
                        }
                    }

                    HAL.Kernel.Results.OperationResult<IDeviceAdapter> result;
                    try
                    {
                        using (var cts = new CancellationTokenSource(ConnectTimeout))
                        {
                            result = await _deviceRegistry.ConnectAsync(
                                request.IpAddress,
                                request.Port,
                                request.VendorName,
                                request.Options,
                                cts.Token);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        return Ok(ApiResponse.Error(
                            $"Connection timed out after {ConnectTimeout.TotalSeconds:0}s for {request.IpAddress}:{request.Port}. " +
                            "Check device availability and communication password.",
                            "CONNECT_TIMEOUT"));
                    }

                    if (result.Success)
                    {
                        var adapter = result.Data;
                        return Ok(ApiResponse<object>.Ok(new
                        {
                            DeviceId = adapter?.Identity?.DeviceId ?? $"{request.VendorName}_{request.IpAddress}_{request.Port}",
                            Connected = true,
                            ConnectionType = "TcpIp",
                            Capabilities = adapter?.Capabilities?.Select(c => c.CapabilityId).ToList() ?? new List<string>()
                        }));
                    }

                    return Ok(NormalizeConnectFailure(result.ErrorMessage, result.ErrorCode, request.IpAddress, request.Port));
                }

                // Serial connection
                if (!string.IsNullOrEmpty(request.SerialPort))
                {
                    var result = await _deviceRegistry.ConnectSerialAsync(
                        request.SerialPort,
                        request.BaudRate,
                        request.VendorName,
                        request.Options);

                    if (result.Success)
                    {
                        var adapter = result.Data;
                        return Ok(ApiResponse<object>.Ok(new
                        {
                            DeviceId = adapter?.Identity?.DeviceId ?? $"{request.VendorName}_serial_{request.SerialPort}",
                            Connected = true,
                            ConnectionType = "Serial",
                            SerialPort = request.SerialPort,
                            BaudRate = request.BaudRate,
                            Capabilities = adapter?.Capabilities?.Select(c => c.CapabilityId).ToList() ?? new List<string>()
                        }));
                    }

                    return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
                }

                // URI-based connection (HTTP, RTSP, etc.)
                if (!string.IsNullOrEmpty(request.ConnectionUri))
                {
                    var result = await _deviceRegistry.ConnectUriAsync(
                        request.ConnectionUri,
                        request.VendorName,
                        request.Options);

                    if (result.Success)
                    {
                        var adapter = result.Data;
                        return Ok(ApiResponse<object>.Ok(new
                        {
                            DeviceId = adapter?.Identity?.DeviceId ?? $"{request.VendorName}_uri",
                            Connected = true,
                            ConnectionType = "Uri",
                            ConnectionUri = request.ConnectionUri,
                            Capabilities = adapter?.Capabilities?.Select(c => c.CapabilityId).ToList() ?? new List<string>()
                        }));
                    }

                    return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
                }

                return BadRequest("A connection method is required: IpAddress+Port (TCP/IP), SerialPort (Serial), or ConnectionUri (URI)");
            }
            catch (Exception ex)
            {
                var root = ex;
                while (root.InnerException != null) root = root.InnerException;
                return Ok(NormalizeConnectFailure(root.Message, "CONNECT_ERROR", request.IpAddress, request.Port));
            }
        }

        private static ApiResponse NormalizeConnectFailure(string errorMessage, string errorCode, string ipAddress, int port)
        {
            var msg = errorMessage ?? string.Empty;
            var lower = msg.ToLowerInvariant();
            var code = errorCode;

            if (string.IsNullOrWhiteSpace(code) &&
                (lower.Contains("annul") || lower.Contains("timeout") || lower.Contains("timed out")))
            {
                code = "CONNECT_TIMEOUT";
            }

            if (string.Equals(code, "CONNECT_TIMEOUT", StringComparison.OrdinalIgnoreCase))
            {
                return ApiResponse.Error(
                    $"Connection timed out after {ConnectTimeout.TotalSeconds:0}s for {ipAddress}:{port}. Check network/device/comm password.",
                    "CONNECT_TIMEOUT");
            }

            return ApiResponse.Error(errorMessage, errorCode);
        }

        private static async Task<bool> IsTcpReachableAsync(string ipAddress, int port, TimeSpan timeout)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var connectTask = client.ConnectAsync(ipAddress, port);
                    var completed = await Task.WhenAny(connectTask, Task.Delay(timeout));
                    return completed == connectTask && client.Connected;
                }
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Connection request model supporting multiple connection types.
    /// </summary>
    public class ConnectRequest
    {
        /// <summary>
        /// Vendor name for adapter selection.
        /// </summary>
        public string VendorName { get; set; }

        /// <summary>
        /// IP address for TCP/IP connections.
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// Port for TCP/IP connections.
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// Serial port name for serial connections (e.g., "COM3").
        /// </summary>
        public string SerialPort { get; set; }

        /// <summary>
        /// Baud rate for serial connections.
        /// </summary>
        public int BaudRate { get; set; } = 9600;

        /// <summary>
        /// Connection URI for HTTP/RTSP/other connections.
        /// </summary>
        public string ConnectionUri { get; set; }

        /// <summary>
        /// Additional connection options (password, timeout, etc.).
        /// </summary>
        public Dictionary<string, object> Options { get; set; }
    }
}
