using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Device backup and restore operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/backup")]
    public class BackupController : ApiController
    {
        private readonly IBackupService _backupService;
        private readonly IAuditLogger _auditLogger;

        public BackupController(IBackupService backupService, IAuditLogger auditLogger)
        {
            _backupService = backupService;
            _auditLogger = auditLogger;
        }

        /// <summary>
        /// Create a backup of device data
        /// </summary>
        [HttpPost]
        [Route("create")]
        public async Task<IHttpActionResult> CreateBackup([FromBody] BackupRequest request, CancellationToken ct)
        {
            if (request == null || string.IsNullOrEmpty(request.DeviceId))
            {
                return BadRequest("DeviceId is required");
            }

            var dataTypes = BackupType.None;
            if (request.IncludeUsers) dataTypes |= BackupType.Users | BackupType.Biometrics;
            if (request.IncludeLogs) dataTypes |= BackupType.AttendanceLogs;
            if (request.IncludeSettings) dataTypes |= BackupType.DeviceSettings | BackupType.DoorConfiguration;

            if (dataTypes == BackupType.None) dataTypes = BackupType.All;

            var result = await _backupService.CreateBackupAsync(request.DeviceId, dataTypes, ct: ct);

            if (result.Success)
            {
                await _auditLogger.LogAsync(new AuditEntry
                {
                    Timestamp = DateTime.UtcNow,
                    DeviceId = request.DeviceId,
                    OperationType = AuditOperationType.BackupCreated,
                    Description = $"Backup created for {request.DeviceId}",
                    Success = true
                });
                var response = MapToResponse(result.Data);
                return Ok(ApiResponse<BackupResponse>.Ok(response, "Backup created successfully"));
            }

            return Ok(ApiResponse<BackupResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Restore device from backup
        /// </summary>
        [HttpPost]
        [Route("restore")]
        public async Task<IHttpActionResult> Restore([FromBody] RestoreRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.DeviceId) || string.IsNullOrEmpty(request.BackupId))
            {
                return BadRequest("DeviceId and BackupId are required");
            }

            var dataTypes = BackupType.None;
            if (request.RestoreUsers) dataTypes |= BackupType.Users | BackupType.Biometrics;
            if (request.RestoreLogs) dataTypes |= BackupType.AttendanceLogs;
            if (request.RestoreSettings) dataTypes |= BackupType.DeviceSettings | BackupType.DoorConfiguration;

            if (dataTypes == BackupType.None) dataTypes = BackupType.All;

            var options = new RestoreOptions
            {
                DataToRestore = dataTypes
            };

            var result = await _backupService.RestoreBackupAsync(request.DeviceId, request.BackupId, options);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    result.Data.Success,
                    result.Data.RestoredCounts,
                    result.Data.SkippedCounts,
                    result.Data.Warnings,
                    DurationMs = result.Data.Duration.TotalMilliseconds
                }, "Backup restored successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// List all backups for a device
        /// </summary>
        [HttpGet]
        [Route("device/{deviceId}")]
        public async Task<IHttpActionResult> ListBackups(string deviceId)
        {
            var result = await _backupService.ListBackupsAsync(deviceId);

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<BackupResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<BackupResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// List all backups
        /// </summary>
        [HttpGet]
        [Route("")]
        public async Task<IHttpActionResult> ListAllBackups()
        {
            var result = await _backupService.ListBackupsAsync();

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<BackupResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<BackupResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get backup details
        /// </summary>
        [HttpGet]
        [Route("{backupId}")]
        public async Task<IHttpActionResult> GetBackup(string backupId)
        {
            var result = await _backupService.GetBackupInfoAsync(backupId);

            if (result.Success)
            {
                return Ok(ApiResponse<BackupResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<BackupResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete a backup
        /// </summary>
        [HttpDelete]
        [Route("{backupId}")]
        public async Task<IHttpActionResult> DeleteBackup(string backupId)
        {
            var result = await _backupService.DeleteBackupAsync(backupId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Backup deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Download backup file as JSON
        /// </summary>
        [HttpGet]
        [Route("download/{backupId}", Order = -1)]
        public async Task<IHttpActionResult> DownloadBackup(string backupId)
        {
            var result = await _backupService.ExportBackupAsync(backupId);

            if (!result.Success || result.Data == null)
            {
                return NotFound();
            }

            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StreamContent(result.Data);
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
            {
                FileName = $"backup_{backupId}.json"
            };
            return ResponseMessage(response);
        }

        /// <summary>
        /// Verify backup integrity
        /// </summary>
        [HttpPost]
        [Route("{backupId}/verify")]
        public async Task<IHttpActionResult> VerifyBackup(string backupId)
        {
            var result = await _backupService.VerifyBackupAsync(backupId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { IsValid = result.Data }));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Clone data from one device to another
        /// </summary>
        [HttpPost]
        [Route("clone")]
        public async Task<IHttpActionResult> CloneDevice([FromUri] string sourceDeviceId, [FromUri] string targetDeviceId)
        {
            if (string.IsNullOrEmpty(sourceDeviceId) || string.IsNullOrEmpty(targetDeviceId))
            {
                return BadRequest("sourceDeviceId and targetDeviceId are required");
            }

            var result = await _backupService.CloneDeviceAsync(sourceDeviceId, targetDeviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    result.Data.Success,
                    result.Data.RestoredCounts,
                    result.Data.Warnings
                }, "Device cloned successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Configure backup retention
        /// </summary>
        [HttpPost]
        [Route("retention")]
        public IHttpActionResult ConfigureRetention([FromUri] int maxBackupsPerDevice = 5, [FromUri] int maxAgeDays = 30)
        {
            _backupService.ConfigureRetention(maxBackupsPerDevice, TimeSpan.FromDays(maxAgeDays));
            return Ok(ApiResponse.Ok($"Retention configured: max {maxBackupsPerDevice} backups, max {maxAgeDays} days"));
        }

        private BackupResponse MapToResponse(BackupInfo info)
        {
            var counts = info.ItemCounts ?? new System.Collections.Generic.Dictionary<string, int>();
            counts.TryGetValue("Users", out var users);
            counts.TryGetValue("AttendanceLogs", out var logs);
            counts.TryGetValue("Doors", out var doors);

            return new BackupResponse
            {
                BackupId = info.Id,
                DeviceId = info.DeviceId,
                CreatedAt = info.CreatedAt,
                SizeBytes = info.SizeBytes,
                FilePath = info.FilePath,
                UserCount = users,
                LogCount = logs,
                DoorCount = doors
            };
        }
    }
}
