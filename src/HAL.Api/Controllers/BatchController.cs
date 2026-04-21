using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Core.Results;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Batch operations across multiple devices
    /// </summary>
    [Authorize]
    [RoutePrefix("api/batch")]
    public class BatchController : ApiController
    {
        private readonly IBatchOperationService _batchService;

        public BatchController(IBatchOperationService batchService)
        {
            _batchService = batchService;
        }

        /// <summary>
        /// Sync time on multiple devices
        /// </summary>
        [HttpPost]
        [Route("sync-time")]
        public async Task<IHttpActionResult> SyncTime([FromBody] List<string> deviceIds)
        {
            if (deviceIds == null || !deviceIds.Any())
            {
                return BadRequest("DeviceIds are required");
            }

            var options = new BatchOptions { MaxParallelism = 5 };
            var result = await _batchService.SyncTimeAsync(deviceIds, null, options);

            if (result.Success)
            {
                return Ok(ApiResponse<BatchResultResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<BatchResultResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Reboot multiple devices
        /// </summary>
        [HttpPost]
        [Route("reboot")]
        public async Task<IHttpActionResult> Reboot([FromBody] List<string> deviceIds)
        {
            if (deviceIds == null || !deviceIds.Any())
            {
                return BadRequest("DeviceIds are required");
            }

            var options = new BatchOptions { MaxParallelism = 5 };
            var result = await _batchService.RebootDevicesAsync(deviceIds, options);

            if (result.Success)
            {
                return Ok(ApiResponse<BatchResultResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<BatchResultResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Clear logs on multiple devices
        /// </summary>
        [HttpPost]
        [Route("clear-logs")]
        public async Task<IHttpActionResult> ClearLogs([FromBody] List<string> deviceIds)
        {
            if (deviceIds == null || !deviceIds.Any())
            {
                return BadRequest("DeviceIds are required");
            }

            var options = new BatchOptions { MaxParallelism = 5 };
            var result = await _batchService.ClearLogsAsync(deviceIds, options);

            if (result.Success)
            {
                return Ok(ApiResponse<BatchResultResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<BatchResultResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Collect logs from multiple devices
        /// </summary>
        [HttpPost]
        [Route("collect-logs")]
        public async Task<IHttpActionResult> CollectLogs(
            [FromBody] List<string> deviceIds,
            [FromUri] DateTime? from = null,
            [FromUri] DateTime? to = null)
        {
            if (deviceIds == null || !deviceIds.Any())
            {
                return BadRequest("DeviceIds are required");
            }

            var options = new BatchOptions { MaxParallelism = 5 };
            var result = await _batchService.CollectLogsAsync(deviceIds, from, to, options);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    TotalLogs = result.Data.Count(),
                    Logs = result.Data
                }));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete a user from multiple devices
        /// </summary>
        [HttpPost]
        [Route("delete-user")]
        public async Task<IHttpActionResult> DeleteUser([FromUri] string userId, [FromBody] List<string> deviceIds)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("UserId is required");
            }

            if (deviceIds == null || !deviceIds.Any())
            {
                return BadRequest("DeviceIds are required");
            }

            var options = new BatchOptions { MaxParallelism = 5 };
            var result = await _batchService.DeleteUserAsync(userId, deviceIds, options);

            if (result.Success)
            {
                return Ok(ApiResponse<BatchResultResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<BatchResultResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        private BatchResultResponse MapToResponse(BatchOperationResult batchResult)
        {
            return new BatchResultResponse
            {
                OperationId = Guid.NewGuid().ToString(),
                TotalDevices = batchResult.SucceededCount + batchResult.FailedCount,
                SuccessCount = batchResult.SucceededCount,
                FailureCount = batchResult.FailedCount,
                Results = batchResult.DeviceResults.Select(r => new BatchDeviceResult
                {
                    DeviceId = r.DeviceId,
                    Success = r.Success,
                    ErrorMessage = r.ErrorMessage
                }).ToList()
            };
        }
    }
}
