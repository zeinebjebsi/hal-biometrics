using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Firmware management operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/firmware")]
    public class FirmwareController : ApiController
    {
        private readonly IFirmwareService _firmwareService;

        public FirmwareController(IFirmwareService firmwareService)
        {
            _firmwareService = firmwareService;
        }

        /// <summary>
        /// Get current firmware info for a device
        /// </summary>
        [HttpGet]
        [Route("{deviceId}")]
        public async Task<IHttpActionResult> GetFirmwareInfo(string deviceId)
        {
            var result = await _firmwareService.GetCurrentFirmwareAsync(deviceId);

            if (result.Success)
            {
                var response = new FirmwareInfoResponse
                {
                    CurrentVersion = result.Data.Version,
                    LastUpdated = result.Data.BuildDate,
                    Model = result.Data.ModelName
                };
                return Ok(ApiResponse<FirmwareInfoResponse>.Ok(response));
            }

            return Ok(ApiResponse<FirmwareInfoResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Check for firmware updates
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/check-update")]
        public async Task<IHttpActionResult> CheckForUpdate(string deviceId)
        {
            var currentResult = await _firmwareService.GetCurrentFirmwareAsync(deviceId);
            var availableResult = await _firmwareService.CheckForUpdateAsync(deviceId);

            if (availableResult.Success)
            {
                var hasUpdate = availableResult.Data != null &&
                               currentResult.Success &&
                               availableResult.Data.Version != currentResult.Data?.Version;

                return Ok(ApiResponse<object>.Ok(new
                {
                    UpdateAvailable = hasUpdate,
                    CurrentVersion = currentResult.Data?.Version,
                    AvailableVersion = availableResult.Data?.Version,
                    ReleaseNotes = availableResult.Data?.ReleaseNotes,
                    IsCritical = availableResult.Data?.IsCritical ?? false
                }));
            }

            return Ok(ApiResponse<object>.Error(availableResult.ErrorMessage, availableResult.ErrorCode));
        }

        /// <summary>
        /// Upgrade firmware on a device
        /// </summary>
        [HttpPost]
        [Route("upgrade")]
        public async Task<IHttpActionResult> Upgrade([FromBody] FirmwareUpgradeRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.DeviceId))
            {
                return BadRequest("DeviceId is required");
            }

            if (string.IsNullOrEmpty(request.FirmwareFilePath))
            {
                return BadRequest("FirmwareFilePath is required");
            }

            var options = new FirmwareUpdateOptions
            {
                BackupBeforeUpdate = request.CreateBackupFirst
            };

            var result = await _firmwareService.UpdateFromFileAsync(
                request.DeviceId,
                request.FirmwareFilePath,
                options);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Firmware upgrade completed"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get firmware upgrade status
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/status")]
        public async Task<IHttpActionResult> GetUpgradeStatus(string deviceId)
        {
            var result = await _firmwareService.GetUpdateStatusAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    Status = result.Data.Status.ToString(),
                    Progress = result.Data.PercentComplete,
                    CurrentStep = result.Data.CurrentStep,
                    ErrorMessage = result.Data.ErrorMessage,
                    EstimatedTimeRemainingSeconds = result.Data.EstimatedTimeRemaining?.TotalSeconds
                }));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Cancel firmware upgrade
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/cancel")]
        public async Task<IHttpActionResult> CancelUpgrade(string deviceId)
        {
            var result = await _firmwareService.CancelUpdateAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Firmware upgrade cancelled"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Rollback firmware to previous version
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/rollback")]
        public async Task<IHttpActionResult> Rollback(string deviceId)
        {
            var result = await _firmwareService.RollbackAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Firmware rolled back to previous version"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get firmware history
        /// </summary>
        [HttpGet]
        [Route("{deviceId}/history")]
        public async Task<IHttpActionResult> GetHistory(string deviceId)
        {
            var result = await _firmwareService.GetFirmwareHistoryAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<IEnumerable<FirmwareInfo>>.Ok(result.Data));
            }

            return Ok(ApiResponse<IEnumerable<FirmwareInfo>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Validate a firmware file
        /// </summary>
        [HttpPost]
        [Route("validate")]
        public async Task<IHttpActionResult> ValidateFirmware([FromUri] string firmwarePath)
        {
            if (string.IsNullOrEmpty(firmwarePath))
            {
                return BadRequest("firmwarePath is required");
            }

            var result = await _firmwareService.ValidateFirmwareAsync(firmwarePath);

            if (result.Success)
            {
                return Ok(ApiResponse<FirmwareInfo>.Ok(result.Data, "Firmware file is valid"));
            }

            return Ok(ApiResponse<FirmwareInfo>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Batch upgrade firmware on multiple devices
        /// </summary>
        [HttpPost]
        [Route("batch-upgrade")]
        public async Task<IHttpActionResult> BatchUpgrade(
            [FromBody] List<string> deviceIds,
            [FromUri] string firmwarePath,
            [FromUri] bool backupFirst = true,
            [FromUri] int maxParallel = 3)
        {
            if (deviceIds == null || deviceIds.Count == 0)
            {
                return BadRequest("DeviceIds are required");
            }

            if (string.IsNullOrEmpty(firmwarePath))
            {
                return BadRequest("firmwarePath is required");
            }

            var options = new FirmwareUpdateOptions
            {
                BackupBeforeUpdate = backupFirst
            };

            var result = await _firmwareService.BatchUpdateAsync(deviceIds, firmwarePath, options, maxParallel);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(result.Data, "Batch firmware upgrade initiated"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }
    }
}
