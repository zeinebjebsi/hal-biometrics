using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Door interlock and mantrap management
    /// </summary>
    [Authorize]
    [RoutePrefix("api/interlocks")]
    public class InterlockController : ApiController
    {
        private readonly IInterlockService _interlockService;

        public InterlockController(IInterlockService interlockService)
        {
            _interlockService = interlockService;
        }

        #region Interlock Groups

        /// <summary>
        /// Get all interlock groups for a device
        /// </summary>
        [HttpGet]
        [Route("groups/{deviceId}")]
        public async Task<IHttpActionResult> GetGroups(string deviceId)
        {
            var result = await _interlockService.GetGroupsAsync(deviceId);

            if (result.Success)
            {
                var responses = result.Data.Select(MapGroupToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<InterlockGroupResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<InterlockGroupResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get a specific interlock group
        /// </summary>
        [HttpGet]
        [Route("groups/{deviceId}/{groupId}")]
        public async Task<IHttpActionResult> GetGroup(string deviceId, int groupId)
        {
            var result = await _interlockService.GetGroupAsync(deviceId, groupId);

            if (result.Success)
            {
                return Ok(ApiResponse<InterlockGroupResponse>.Ok(MapGroupToResponse(result.Data)));
            }

            return Ok(ApiResponse<InterlockGroupResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Configure an interlock group
        /// </summary>
        [HttpPost]
        [Route("groups/{deviceId}")]
        public async Task<IHttpActionResult> ConfigureGroup(string deviceId, [FromBody] InterlockGroupRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.Name))
            {
                return BadRequest("Group name is required");
            }

            InterlockType type;
            if (!Enum.TryParse(request.Type, true, out type))
            {
                type = InterlockType.Standard;
            }

            var group = new InterlockGroup
            {
                GroupId = request.GroupId,
                Name = request.Name,
                Type = type,
                DoorIds = request.DoorIds ?? new List<int>(),
                Enabled = request.Enabled,
                Timeout = request.TimeoutSeconds.HasValue
                    ? TimeSpan.FromSeconds(request.TimeoutSeconds.Value)
                    : (TimeSpan?)null,
                AllowOverride = request.AllowOverride
            };

            var result = await _interlockService.ConfigureGroupAsync(deviceId, group);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Interlock group configured"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete an interlock group
        /// </summary>
        [HttpDelete]
        [Route("groups/{deviceId}/{groupId}")]
        public async Task<IHttpActionResult> DeleteGroup(string deviceId, int groupId)
        {
            var result = await _interlockService.DeleteGroupAsync(deviceId, groupId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Interlock group deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Enable/disable an interlock group
        /// </summary>
        [HttpPost]
        [Route("groups/{deviceId}/{groupId}/enabled/{enabled}")]
        public async Task<IHttpActionResult> SetGroupEnabled(string deviceId, int groupId, bool enabled)
        {
            var result = await _interlockService.SetGroupEnabledAsync(deviceId, groupId, enabled);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Interlock group {(enabled ? "enabled" : "disabled")}"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion

        #region Mantrap Operations

        /// <summary>
        /// Configure a mantrap
        /// </summary>
        [HttpPost]
        [Route("mantraps/{deviceId}")]
        public async Task<IHttpActionResult> ConfigureMantrap(string deviceId, [FromBody] MantrapConfigRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.Name))
            {
                return BadRequest("Mantrap name is required");
            }

            var config = new MantrapConfig
            {
                MantrapId = request.MantrapId,
                Name = request.Name,
                EntryDoorId = request.EntryDoorId,
                ExitDoorId = request.ExitDoorId,
                MaxOccupancyTime = TimeSpan.FromMinutes(request.MaxOccupancyTimeMinutes),
                MaxOccupancy = request.MaxOccupancy,
                EmergencyOverrideEnabled = request.EmergencyOverrideEnabled
            };

            var result = await _interlockService.ConfigureMantrapAsync(deviceId, config);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Mantrap configured"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get mantrap configuration
        /// </summary>
        [HttpGet]
        [Route("mantraps/{deviceId}/{mantrapId}/config")]
        public async Task<IHttpActionResult> GetMantrapConfig(string deviceId, int mantrapId)
        {
            var result = await _interlockService.GetMantrapConfigAsync(deviceId, mantrapId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    result.Data.MantrapId,
                    result.Data.Name,
                    result.Data.EntryDoorId,
                    result.Data.ExitDoorId,
                    MaxOccupancyTimeMinutes = result.Data.MaxOccupancyTime.TotalMinutes,
                    result.Data.MaxOccupancy,
                    result.Data.EmergencyOverrideEnabled
                }));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get mantrap state
        /// </summary>
        [HttpGet]
        [Route("mantraps/{deviceId}/{mantrapId}/state")]
        public async Task<IHttpActionResult> GetMantrapState(string deviceId, int mantrapId)
        {
            var result = await _interlockService.GetMantrapStateAsync(deviceId, mantrapId);

            if (result.Success)
            {
                var response = new MantrapStateResponse
                {
                    MantrapId = result.Data.MantrapId,
                    EntryDoorOpen = result.Data.EntryDoorOpen,
                    ExitDoorOpen = result.Data.ExitDoorOpen,
                    Occupied = result.Data.Occupied,
                    CurrentOccupancy = result.Data.CurrentOccupancy,
                    OccupiedSince = result.Data.OccupiedSince,
                    CurrentUserId = result.Data.CurrentUserId,
                    InEmergencyMode = result.Data.InEmergencyMode
                };
                return Ok(ApiResponse<MantrapStateResponse>.Ok(response));
            }

            return Ok(ApiResponse<MantrapStateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Request entry to mantrap
        /// </summary>
        [HttpPost]
        [Route("mantraps/{deviceId}/{mantrapId}/entry")]
        public async Task<IHttpActionResult> RequestEntry(string deviceId, int mantrapId, [FromUri] string userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("UserId is required");
            }

            var result = await _interlockService.RequestMantrapEntryAsync(deviceId, mantrapId, userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Entry granted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Request exit from mantrap
        /// </summary>
        [HttpPost]
        [Route("mantraps/{deviceId}/{mantrapId}/exit")]
        public async Task<IHttpActionResult> RequestExit(string deviceId, int mantrapId, [FromUri] string userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("UserId is required");
            }

            var result = await _interlockService.RequestMantrapExitAsync(deviceId, mantrapId, userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Exit granted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Reset mantrap to default state
        /// </summary>
        [HttpPost]
        [Route("mantraps/{deviceId}/{mantrapId}/reset")]
        public async Task<IHttpActionResult> ResetMantrap(string deviceId, int mantrapId)
        {
            var result = await _interlockService.ResetMantrapAsync(deviceId, mantrapId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Mantrap reset"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Activate emergency mode (unlock all doors)
        /// </summary>
        [HttpPost]
        [Route("mantraps/{deviceId}/{mantrapId}/emergency/activate")]
        public async Task<IHttpActionResult> ActivateEmergency(string deviceId, int mantrapId)
        {
            var result = await _interlockService.ActivateEmergencyModeAsync(deviceId, mantrapId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Emergency mode activated"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Deactivate emergency mode
        /// </summary>
        [HttpPost]
        [Route("mantraps/{deviceId}/{mantrapId}/emergency/deactivate")]
        public async Task<IHttpActionResult> DeactivateEmergency(string deviceId, int mantrapId)
        {
            var result = await _interlockService.DeactivateEmergencyModeAsync(deviceId, mantrapId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Emergency mode deactivated"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion

        #region Validation

        /// <summary>
        /// Check if a door can be opened
        /// </summary>
        [HttpGet]
        [Route("can-open/{deviceId}/{doorId}")]
        public async Task<IHttpActionResult> CanOpenDoor(string deviceId, int doorId)
        {
            var result = await _interlockService.CanOpenDoorAsync(deviceId, doorId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { CanOpen = result.Data }));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get interlock events history
        /// </summary>
        [HttpGet]
        [Route("events/{deviceId}")]
        public async Task<IHttpActionResult> GetEvents(
            string deviceId,
            [FromUri] DateTime? from = null,
            [FromUri] DateTime? to = null,
            [FromUri] int? groupId = null)
        {
            var result = await _interlockService.GetEventsAsync(deviceId, from, to, groupId);

            if (result.Success)
            {
                return Ok(ApiResponse<IEnumerable<InterlockEvent>>.Ok(result.Data));
            }

            return Ok(ApiResponse<IEnumerable<InterlockEvent>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion

        private InterlockGroupResponse MapGroupToResponse(InterlockGroup group)
        {
            return new InterlockGroupResponse
            {
                GroupId = group.GroupId,
                Name = group.Name,
                Type = group.Type.ToString(),
                DoorIds = group.DoorIds,
                Enabled = group.Enabled
            };
        }
    }
}
