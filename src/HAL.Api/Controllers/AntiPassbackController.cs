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
    /// Anti-passback zone management
    /// </summary>
    [Authorize]
    [RoutePrefix("api/antipassback")]
    public class AntiPassbackController : ApiController
    {
        private readonly IAntiPassbackService _antiPassbackService;

        public AntiPassbackController(IAntiPassbackService antiPassbackService)
        {
            _antiPassbackService = antiPassbackService;
        }

        /// <summary>
        /// Get all anti-passback zones for a device
        /// </summary>
        [HttpGet]
        [Route("zones/{deviceId}")]
        public async Task<IHttpActionResult> GetZones(string deviceId)
        {
            var result = await _antiPassbackService.GetZonesAsync(deviceId);

            if (result.Success)
            {
                var responses = result.Data.Select(MapZoneToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<AntiPassbackZoneResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<AntiPassbackZoneResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get a specific zone
        /// </summary>
        [HttpGet]
        [Route("zones/{deviceId}/{zoneId}")]
        public async Task<IHttpActionResult> GetZone(string deviceId, int zoneId)
        {
            var result = await _antiPassbackService.GetZoneAsync(deviceId, zoneId);

            if (result.Success)
            {
                return Ok(ApiResponse<AntiPassbackZoneResponse>.Ok(MapZoneToResponse(result.Data)));
            }

            return Ok(ApiResponse<AntiPassbackZoneResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Configure an anti-passback zone
        /// </summary>
        [HttpPost]
        [Route("zones/{deviceId}")]
        public async Task<IHttpActionResult> ConfigureZone(string deviceId, [FromBody] AntiPassbackZoneRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.Name))
            {
                return BadRequest("Zone name is required");
            }

            AntiPassbackMode mode;
            if (!Enum.TryParse(request.Mode, true, out mode))
            {
                mode = AntiPassbackMode.Soft;
            }

            var zone = new AntiPassbackZone
            {
                ZoneId = request.ZoneId,
                Name = request.Name,
                Mode = mode,
                ResetTimeout = request.ResetTimeoutMinutes.HasValue
                    ? TimeSpan.FromMinutes(request.ResetTimeoutMinutes.Value)
                    : (TimeSpan?)null,
                EntryDoors = request.EntryDoors ?? new List<int>(),
                ExitDoors = request.ExitDoors ?? new List<int>(),
                RequireEntryBeforeExit = request.RequireEntryBeforeExit,
                AllowMultipleEntries = request.AllowMultipleEntries
            };

            var result = await _antiPassbackService.ConfigureZoneAsync(deviceId, zone);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Zone configured"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete a zone
        /// </summary>
        [HttpDelete]
        [Route("zones/{deviceId}/{zoneId}")]
        public async Task<IHttpActionResult> DeleteZone(string deviceId, int zoneId)
        {
            var result = await _antiPassbackService.DeleteZoneAsync(deviceId, zoneId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Zone deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get user passback state
        /// </summary>
        [HttpGet]
        [Route("users/{userId}/state")]
        public async Task<IHttpActionResult> GetUserState(string userId)
        {
            var result = await _antiPassbackService.GetUserStateAsync(userId);

            if (result.Success)
            {
                var response = new UserPassbackStateResponse
                {
                    UserId = result.Data.UserId,
                    CurrentZoneId = result.Data.CurrentZoneId,
                    LastEntryTime = result.Data.LastEntryTime,
                    LastExitTime = result.Data.LastExitTime,
                    IsInside = result.Data.IsInside
                };
                return Ok(ApiResponse<UserPassbackStateResponse>.Ok(response));
            }

            return Ok(ApiResponse<UserPassbackStateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Reset user passback state
        /// </summary>
        [HttpPost]
        [Route("users/{userId}/reset")]
        public async Task<IHttpActionResult> ResetUserState(string userId)
        {
            var result = await _antiPassbackService.ResetUserStateAsync(userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("User passback state reset"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Reset all users in a zone
        /// </summary>
        [HttpPost]
        [Route("zones/{zoneId}/reset")]
        public async Task<IHttpActionResult> ResetZone(int zoneId)
        {
            var result = await _antiPassbackService.ResetZoneAsync(zoneId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Zone passback states reset"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get violations history
        /// </summary>
        [HttpGet]
        [Route("violations")]
        public async Task<IHttpActionResult> GetViolations(
            [FromUri] DateTime? from = null,
            [FromUri] DateTime? to = null,
            [FromUri] string userId = null,
            [FromUri] int? zoneId = null)
        {
            var result = await _antiPassbackService.GetViolationsAsync(from, to, userId, zoneId);

            if (result.Success)
            {
                var responses = result.Data.Select(v => new AntiPassbackViolationResponse
                {
                    Id = v.Id,
                    Timestamp = v.Timestamp,
                    UserId = v.UserId,
                    ZoneId = v.ZoneId,
                    ZoneName = v.ZoneName,
                    DoorId = v.DoorId,
                    ViolationType = v.ViolationType,
                    AccessGranted = v.AccessGranted
                }).ToList();
                return Ok(ApiResponse<IEnumerable<AntiPassbackViolationResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<AntiPassbackViolationResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Validate access for a user
        /// </summary>
        [HttpGet]
        [Route("validate")]
        public async Task<IHttpActionResult> ValidateAccess(
            [FromUri] string userId,
            [FromUri] int doorId,
            [FromUri] bool isEntry = true)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("UserId is required");
            }

            var result = await _antiPassbackService.ValidateAccessAsync(userId, doorId, isEntry);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { Allowed = result.Data }));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Enable/disable anti-passback for a device
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/enabled/{enabled}")]
        public async Task<IHttpActionResult> SetEnabled(string deviceId, bool enabled)
        {
            var result = await _antiPassbackService.SetEnabledAsync(deviceId, enabled);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Anti-passback {(enabled ? "enabled" : "disabled")}"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        private AntiPassbackZoneResponse MapZoneToResponse(AntiPassbackZone zone)
        {
            return new AntiPassbackZoneResponse
            {
                ZoneId = zone.ZoneId,
                Name = zone.Name,
                Mode = zone.Mode.ToString(),
                ResetTimeoutMinutes = zone.ResetTimeout.HasValue ? (int?)zone.ResetTimeout.Value.TotalMinutes : null,
                EntryDoors = zone.EntryDoors,
                ExitDoors = zone.ExitDoors
            };
        }
    }
}
