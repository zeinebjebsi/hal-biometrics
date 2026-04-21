using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Contracts;
using HAL.Core.Interfaces;
using HAL.Core.Models;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Capabilities.Domains;
using HAL.Core.Enums;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Door control operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}/doors")]
    public class DoorsController : ApiController
    {
        private readonly IDeviceManager _deviceManager;
        private readonly IDeviceRegistry _deviceRegistry;

        public DoorsController(IDeviceManager deviceManager, IDeviceRegistry deviceRegistry)
        {
            _deviceManager = deviceManager;
            _deviceRegistry = deviceRegistry;
        }

        /// <summary>
        /// Get all doors from a device
        /// </summary>
        [HttpGet]
        [Route("")]
        public async Task<IHttpActionResult> GetAll(string deviceId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                var adapter = _deviceRegistry.GetDevice(deviceId);
                if (adapter == null)
                    return NotFound();

                // Fallback for capability-based adapters: expose a default main door.
                var fallbackDoors = new List<Door> { new Door { Id = 1, Name = "Main Door", State = DoorState.Closed } };
                return Ok(ApiResponse<IEnumerable<DoorResponse>>.Ok(fallbackDoors.Select(MapToResponse).ToList()));
            }

            var result = await device.GetDoorsAsync();

            if (result.Success)
            {
                var doors = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<DoorResponse>>.Ok(doors));
            }

            return Ok(ApiResponse<IEnumerable<DoorResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get a specific door
        /// </summary>
        [HttpGet]
        [Route("{doorId:int}")]
        public async Task<IHttpActionResult> Get(string deviceId, int doorId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.GetDoorAsync(doorId);

            if (result.Success)
            {
                return Ok(ApiResponse<DoorResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<DoorResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Open a door
        /// </summary>
        /// <param name="deviceId">Device ID</param>
        /// <param name="doorId">Door ID</param>
        /// <param name="delaySeconds">Seconds to keep door open (default: 5)</param>
        [HttpPost]
        [Route("{doorId:int}/open")]
        public async Task<IHttpActionResult> Open(string deviceId, int doorId, [FromUri] int delaySeconds = 5)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return await ExecuteDoorViaRegistry(deviceId, "open", doorId, delaySeconds);
            }

            var result = await device.OpenDoorAsync(doorId, delaySeconds);
            if (!result.Success && IsBadImageFormat(result.ErrorMessage))
            {
                return await ExecuteDoorViaRegistry(deviceId, "open", doorId, delaySeconds);
            }

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Door {doorId} opened for {delaySeconds} seconds"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Lock a door
        /// </summary>
        [HttpPost]
        [Route("{doorId:int}/lock")]
        public async Task<IHttpActionResult> Lock(string deviceId, int doorId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return await ExecuteDoorViaRegistry(deviceId, "lock", doorId, null);
            }

            var result = await device.LockDoorAsync(doorId);
            if (!result.Success && IsBadImageFormat(result.ErrorMessage))
            {
                return await ExecuteDoorViaRegistry(deviceId, "lock", doorId, null);
            }

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Door {doorId} locked"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Unlock a door (keep open)
        /// </summary>
        [HttpPost]
        [Route("{doorId:int}/unlock")]
        public async Task<IHttpActionResult> Unlock(string deviceId, int doorId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return await ExecuteDoorViaRegistry(deviceId, "unlock", doorId, null);
            }

            var result = await device.UnlockDoorAsync(doorId);
            if (!result.Success && IsBadImageFormat(result.ErrorMessage))
            {
                return await ExecuteDoorViaRegistry(deviceId, "unlock", doorId, null);
            }

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Door {doorId} unlocked"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Open all doors
        /// </summary>
        [HttpPost]
        [Route("open-all")]
        public async Task<IHttpActionResult> OpenAll(string deviceId, [FromUri] int delaySeconds = 5)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                // Fallback: for registry-based adapters with single relay door.
                return await ExecuteDoorViaRegistry(deviceId, "open", 1, delaySeconds);
            }

            var doorsResult = await device.GetDoorsAsync();
            if (!doorsResult.Success)
            {
                return Ok(ApiResponse.Error(doorsResult.ErrorMessage));
            }

            var errors = new List<string>();
            foreach (var door in doorsResult.Data)
            {
                var result = await device.OpenDoorAsync(door.Id, delaySeconds);
                if (!result.Success)
                {
                    errors.Add($"Door {door.Id}: {result.ErrorMessage}");
                }
            }

            if (errors.Count > 0)
            {
                return Ok(ApiResponse.Error(string.Join("; ", errors)));
            }

            return Ok(ApiResponse.Ok("All doors opened"));
        }

        /// <summary>
        /// Lock all doors
        /// </summary>
        [HttpPost]
        [Route("lock-all")]
        public async Task<IHttpActionResult> LockAll(string deviceId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return await ExecuteDoorViaRegistry(deviceId, "lock", 1, null);
            }

            var doorsResult = await device.GetDoorsAsync();
            if (!doorsResult.Success)
            {
                return Ok(ApiResponse.Error(doorsResult.ErrorMessage));
            }

            var errors = new List<string>();
            foreach (var door in doorsResult.Data)
            {
                var result = await device.LockDoorAsync(door.Id);
                if (!result.Success)
                {
                    errors.Add($"Door {door.Id}: {result.ErrorMessage}");
                }
            }

            if (errors.Count > 0)
            {
                return Ok(ApiResponse.Error(string.Join("; ", errors)));
            }

            return Ok(ApiResponse.Ok("All doors locked"));
        }

        private DoorResponse MapToResponse(Door door)
        {
            return new DoorResponse
            {
                Id = door.Id,
                Name = door.Name,
                State = door.State.ToString()
            };
        }

        private static bool IsBadImageFormat(string message)
        {
            var msg = (message ?? string.Empty).ToLowerInvariant();
            // Only match the exact Windows BadImageFormat error code or class name.
            // Do NOT match "format incorrect" — the ZKTeco SDK uses that phrase for
            // invalid command responses, which is unrelated to DLL architecture.
            return msg.Contains("0x8007000b") || msg.Contains("badimageformat");
        }

        private async Task<IHttpActionResult> ExecuteDoorViaRegistry(string deviceId, string operation, int doorId, int? delaySeconds)
        {
            var adapter = _deviceRegistry.GetDevice(deviceId);
            if (adapter == null)
                return NotFound();

            var parameters = new Dictionary<string, object>
            {
                ["doorId"] = doorId
            };
            if (delaySeconds.HasValue)
            {
                parameters["delay"] = delaySeconds.Value;
            }

            var result = await adapter.ExecuteAsync(
                AccessControlCapabilities.DoorControl,
                operation,
                parameters);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Door {doorId} {operation}ed"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }
    }
}
