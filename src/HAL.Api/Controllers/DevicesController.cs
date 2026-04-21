using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Contracts;
using HAL.Core.Interfaces;
using HAL.Runtime.Services;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Device management operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices")]
    public class DevicesController : ApiController
    {
        private readonly IDeviceManager _deviceManager;
        private readonly IDeviceRegistry _deviceRegistry;
        private readonly DevicePersistenceService _persistence;
        private readonly IAuditLogger _auditLogger;
        private static readonly TimeSpan TcpPrecheckTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(90);

        public DevicesController(IDeviceManager deviceManager, IDeviceRegistry deviceRegistry, DevicePersistenceService persistence, IAuditLogger auditLogger)
        {
            _deviceManager = deviceManager;
            _deviceRegistry = deviceRegistry;
            _persistence = persistence;
            _auditLogger = auditLogger;
        }

        /// <summary>
        /// Get all connected devices — merges IDeviceManager (legacy) and IDeviceRegistry (capability-based)
        /// so that both ZKTeco and Hikvision devices appear in the same list.
        /// </summary>
        [HttpGet]
        [Route("")]
        public IHttpActionResult GetAll()
        {
            // Start with legacy IDeviceManager devices (ZKTeco, etc.)
            var devices = new Dictionary<string, DeviceResponse>();
            foreach (var kvp in _deviceManager.ConnectedDevices)
                devices[kvp.Key] = MapToResponse(kvp.Value);

            // Merge IDeviceRegistry devices (Hikvision and others registered as IDeviceAdapter)
            foreach (var kvp in _deviceRegistry.ConnectedDevices)
            {
                if (!devices.ContainsKey(kvp.Key))
                {
                    var adapter = kvp.Value;
                    var identity = adapter.Identity;
                    devices[kvp.Key] = new DeviceResponse
                    {
                        DeviceId = identity?.DeviceId ?? kvp.Key,
                        IpAddress = identity?.IpAddress,
                        Port = identity?.Port ?? 0,
                        VendorName = adapter.VendorName,
                        Status = adapter.Status.ToString()
                    };
                }
            }

            return Ok(ApiResponse<IEnumerable<DeviceResponse>>.Ok(devices.Values));
        }

        /// <summary>
        /// Get a specific device by ID
        /// </summary>
        [HttpGet]
        [Route("{deviceId}")]
        public async Task<IHttpActionResult> Get(string deviceId)
        {
            var device = _deviceManager.GetDevice(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var response = MapToResponse(device);

            // Get device info
            var infoResult = await device.GetInfoAsync();
            if (infoResult.Success)
            {
                response.Info = new DeviceInfoResponse
                {
                    SerialNumber = infoResult.Data.SerialNumber,
                    Model = infoResult.Data.Model,
                    Manufacturer = infoResult.Data.Manufacturer,
                    FirmwareVersion = infoResult.Data.FirmwareVersion,
                    MacAddress = infoResult.Data.MacAddress,
                    UserCapacity = infoResult.Data.UserCapacity,
                    UserCount = infoResult.Data.UserCount,
                    LogCapacity = infoResult.Data.LogCapacity,
                    LogCount = infoResult.Data.LogCount
                };
            }

            return Ok(ApiResponse<DeviceResponse>.Ok(response));
        }

        /// <summary>
        /// Connect to a device
        /// </summary>
        [HttpPost]
        [Route("connect")]
        public async Task<IHttpActionResult> Connect([FromBody] ConnectRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.IpAddress) || string.IsNullOrEmpty(request.VendorName))
            {
                return BadRequest("IpAddress and VendorName are required");
            }

            try
            {
                // Fast path: avoid reconnect timeout when device is already connected.
                var expectedDeviceId = $"{request.VendorName}_{request.IpAddress}_{request.Port}";
                var existing = _deviceManager.GetDevice(expectedDeviceId);
                if (existing != null && existing.Status == HAL.Core.Enums.DeviceStatus.Connected)
                {
                    _persistence.Save(new PersistedDevice
                    {
                        IpAddress = request.IpAddress,
                        Port = request.Port,
                        VendorName = request.VendorName,
                        Options = request.Options
                    });

                    await _auditLogger.LogAsync(new AuditEntry
                    {
                        Timestamp = DateTime.UtcNow,
                        DeviceId = existing.DeviceId,
                        OperationType = AuditOperationType.Connect,
                        Description = $"Device {existing.DeviceId} connected successfully",
                        Success = true
                    });

                    return Ok(ApiResponse<DeviceResponse>.Ok(
                        MapToResponse(existing),
                        "Device already connected"));
                }

                // For ZKTeco: use a fast TCP probe ONLY to detect unreachable hosts early.
                // The probe is attempted with a very short timeout; if it fails the device is
                // down and we return immediately instead of waiting 90 s for the SDK to time out.
                // If the probe succeeds we close the socket right away and let the CZKEM SDK
                // do the real connection (the closed probe does not interfere with the SDK).
                bool isZkTeco = request.VendorName != null &&
                                request.VendorName.IndexOf("ZKTeco", StringComparison.OrdinalIgnoreCase) >= 0;
                var precheckTimeout = isZkTeco ? TimeSpan.FromSeconds(3) : TcpPrecheckTimeout;
                var reachable = await IsTcpReachableAsync(request.IpAddress, request.Port, precheckTimeout);
                if (!reachable)
                {
                    return Ok(ApiResponse.Error(
                        $"Unable to reach device at {request.IpAddress}:{request.Port}. " +
                        (isZkTeco
                            ? "Verify the device is powered on, connected to the network, and port 4370 is not blocked by a firewall."
                            : "Verify IP/port/network and try again."),
                        "NETWORK_UNREACHABLE"));
                }

                var connectTask = _deviceManager.ConnectAsync(
                    request.IpAddress,
                    request.Port,
                    request.VendorName,
                    request.Options);
                var timeoutTask = Task.Delay(ConnectTimeout);
                var completed = await Task.WhenAny(connectTask, timeoutTask);
                if (completed != connectTask)
                {
                    return Ok(ApiResponse.Error(
                        $"Connection timed out after {ConnectTimeout.TotalSeconds:0}s for {request.IpAddress}:{request.Port}. Check network/device/comm password.",
                        "CONNECT_TIMEOUT"));
                }

                var result = await connectTask;

                if (result.Success)
                {
                    // Debug logging
                    System.Diagnostics.Debug.WriteLine($"Connect successful, device: {result.Data?.GetType()?.Name ?? "null"}, device ID: {result.Data?.DeviceId ?? "null"}");

                    // Persist so the device reconnects automatically on next startup
                    _persistence.Save(new PersistedDevice
                    {
                        IpAddress = request.IpAddress,
                        Port = request.Port,
                        VendorName = request.VendorName,
                        Options = request.Options
                    });

                    var response = MapToResponse(result.Data);
                    await _auditLogger.LogAsync(new AuditEntry
                    {
                        Timestamp = DateTime.UtcNow,
                        DeviceId = response.DeviceId,
                        OperationType = AuditOperationType.Connect,
                        Description = $"Device {response.DeviceId} connected successfully",
                        Success = true
                    });
                    return Ok(ApiResponse<DeviceResponse>.Ok(response, "Device connected successfully"));
                }

                // Debug logging
                System.Diagnostics.Debug.WriteLine($"Connect failed, error: {result.ErrorMessage ?? "null"}, code: {result.ErrorCode ?? "null"}");
                
                return Ok(ApiResponse.Error(result.ErrorMessage ?? "Unknown error", result.ErrorCode));
            }
            catch (System.Exception ex)
            {
                // Unwrap the inner exception to get the real error
                var root = ex;
                while (root.InnerException != null) root = root.InnerException;
                
                System.Diagnostics.Debug.WriteLine($"Connect exception: {root.GetType().Name}: {root.Message}");
                return Ok(ApiResponse.Error($"{root.GetType().Name}: {root.Message}", "CONNECT_ERROR"));
            }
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

        /// <summary>
        /// Disconnect from a device
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/disconnect")]
        public async Task<IHttpActionResult> Disconnect(string deviceId)
        {
            // Remove from persistence so it won't auto-reconnect on restart
            var device = _deviceManager.GetDevice(deviceId);
            if (device != null)
                _persistence.Remove(device.IpAddress, device.Port);

            var result = await _deviceManager.DisconnectAsync(deviceId);

            if (result.Success)
            {
                await _auditLogger.LogAsync(new AuditEntry
                {
                    Timestamp = DateTime.UtcNow,
                    DeviceId = deviceId,
                    OperationType = AuditOperationType.Disconnect,
                    Description = $"Device {deviceId} disconnected",
                    Success = true
                });
                return Ok(ApiResponse.Ok("Device disconnected successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Disconnect all devices
        /// </summary>
        [HttpPost]
        [Route("disconnect-all")]
        public async Task<IHttpActionResult> DisconnectAll()
        {
            var result = await _deviceManager.DisconnectAllAsync();

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("All devices disconnected"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Sync device time with server
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/sync-time")]
        public async Task<IHttpActionResult> SyncTime(string deviceId)
        {
            var device = _deviceManager.GetDevice(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.SyncTimeAsync();

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Time synchronized"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Reboot device
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/reboot")]
        public async Task<IHttpActionResult> Reboot(string deviceId)
        {
            var device = _deviceManager.GetDevice(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.RebootAsync();

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Device rebooting"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get supported vendors
        /// </summary>
        [HttpGet]
        [Route("vendors")]
        public IHttpActionResult GetVendors()
        {
            var vendors = _deviceManager.GetSupportedVendors();
            return Ok(ApiResponse<IEnumerable<string>>.Ok(vendors));
        }

        private DeviceResponse MapToResponse(IDevice device)
        {
            return new DeviceResponse
            {
                DeviceId = device.DeviceId,
                IpAddress = device.IpAddress,
                Port = device.Port,
                VendorName = device.VendorName,
                Status = device.Status.ToString()
            };
        }
    }
}
