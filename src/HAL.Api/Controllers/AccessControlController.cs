using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Core.Interfaces;
using HAL.Core.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Access control rule operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}/access")]
    public class AccessControlController : ApiController
    {
        private readonly IDeviceManager _deviceManager;

        public AccessControlController(IDeviceManager deviceManager)
        {
            _deviceManager = deviceManager;
        }

        /// <summary>
        /// Get access rule for a user
        /// </summary>
        [HttpGet]
        [Route("rules/{userId}")]
        public async Task<IHttpActionResult> GetRule(string deviceId, string userId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.GetAccessRuleAsync(userId);

            if (result.Success)
            {
                return Ok(ApiResponse<AccessRuleRequest>.Ok(MapToRequest(result.Data)));
            }

            return Ok(ApiResponse<AccessRuleRequest>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Set access rule for a user
        /// </summary>
        [HttpPost]
        [Route("rules")]
        public async Task<IHttpActionResult> SetRule(string deviceId, [FromBody] AccessRuleRequest request)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            if (request == null || string.IsNullOrEmpty(request.UserId))
            {
                return BadRequest("UserId is required");
            }

            var rule = MapFromRequest(request);
            var result = await device.SetAccessRuleAsync(rule);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Access rule set successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete access rule for a user
        /// </summary>
        [HttpDelete]
        [Route("rules/{userId}")]
        public async Task<IHttpActionResult> DeleteRule(string deviceId, string userId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DeleteAccessRuleAsync(userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Access rule deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete all access rules
        /// </summary>
        [HttpDelete]
        [Route("rules")]
        public async Task<IHttpActionResult> DeleteAllRules(string deviceId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DeleteAllAccessRulesAsync();

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("All access rules deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get all time zones
        /// </summary>
        [HttpGet]
        [Route("timezones")]
        public async Task<IHttpActionResult> GetTimeZones(string deviceId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.GetTimeZonesAsync();

            if (result.Success)
            {
                return Ok(ApiResponse<IEnumerable<AccessTimeZone>>.Ok(result.Data));
            }

            return Ok(ApiResponse<IEnumerable<AccessTimeZone>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Enable first card unlock
        /// </summary>
        [HttpPost]
        [Route("first-card/{doorId:int}")]
        public async Task<IHttpActionResult> EnableFirstCard(string deviceId, int doorId, [FromUri] string userId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("UserId is required");
            }

            var result = await device.EnableFirstCardUnlockAsync(doorId, userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("First card unlock enabled"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Disable first card unlock
        /// </summary>
        [HttpDelete]
        [Route("first-card/{doorId:int}")]
        public async Task<IHttpActionResult> DisableFirstCard(string deviceId, int doorId)
        {
            var device = _deviceManager.GetDevice<IAccessControlDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DisableFirstCardUnlockAsync(doorId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("First card unlock disabled"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        private AccessRuleRequest MapToRequest(AccessRule rule)
        {
            return new AccessRuleRequest
            {
                UserId = rule.UserId,
                DoorIds = rule.DoorIds,
                TimeZoneIds = rule.TimeZoneIds,
                StartDate = rule.StartDate,
                EndDate = rule.EndDate,
                Enabled = rule.Enabled
            };
        }

        private AccessRule MapFromRequest(AccessRuleRequest request)
        {
            return new AccessRule
            {
                UserId = request.UserId,
                DoorIds = request.DoorIds ?? new List<int>(),
                TimeZoneIds = request.TimeZoneIds ?? new List<int>(),
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Enabled = request.Enabled
            };
        }
    }
}
