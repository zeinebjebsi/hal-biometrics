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
    /// Audit logging operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/audit")]
    public class AuditController : ApiController
    {
        private readonly IAuditLogger _auditLogger;

        public AuditController(IAuditLogger auditLogger)
        {
            _auditLogger = auditLogger;
        }

        /// <summary>
        /// Query audit logs
        /// </summary>
        [HttpPost]
        [Route("query")]
        public async Task<IHttpActionResult> Query([FromBody] AuditQueryRequest request)
        {
            var query = new AuditQuery
            {
                From = request?.From,
                To = request?.To,
                UserId = request?.UserId,
                DeviceId = request?.DeviceId,
                Take = request?.Limit ?? 1000
            };

            var result = await _auditLogger.QueryAsync(query);

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<AuditEntryResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<AuditEntryResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get audit logs for a specific device
        /// </summary>
        [HttpGet]
        [Route("device/{deviceId}")]
        public async Task<IHttpActionResult> GetByDevice(string deviceId, [FromUri] DateTime? from = null, [FromUri] DateTime? to = null)
        {
            var result = await _auditLogger.GetByDeviceAsync(deviceId, from, to);

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<AuditEntryResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<AuditEntryResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get audit logs for a specific user
        /// </summary>
        [HttpGet]
        [Route("user/{userId}")]
        public async Task<IHttpActionResult> GetByUser(string userId, [FromUri] DateTime? from = null, [FromUri] DateTime? to = null)
        {
            var query = new AuditQuery
            {
                UserId = userId,
                From = from,
                To = to
            };

            var result = await _auditLogger.QueryAsync(query);

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<AuditEntryResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<AuditEntryResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Export audit logs to file
        /// </summary>
        [HttpPost]
        [Route("export")]
        public async Task<IHttpActionResult> Export([FromBody] AuditQueryRequest request, [FromUri] string format = "json")
        {
            var query = new AuditQuery
            {
                From = request?.From,
                To = request?.To,
                UserId = request?.UserId,
                DeviceId = request?.DeviceId,
                Take = request?.Limit ?? 1000
            };

            var result = await _auditLogger.ExportAsync(query, format);

            if (result.Success)
            {
                return Ok(ApiResponse<string>.Ok(result.Data, "Audit logs exported"));
            }

            return Ok(ApiResponse<string>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get audit entry count
        /// </summary>
        [HttpPost]
        [Route("count")]
        public async Task<IHttpActionResult> Count([FromBody] AuditQueryRequest request)
        {
            var query = new AuditQuery
            {
                From = request?.From,
                To = request?.To,
                UserId = request?.UserId,
                DeviceId = request?.DeviceId
            };

            var result = await _auditLogger.CountAsync(query);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { Count = result.Data }));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Purge old audit entries
        /// </summary>
        [HttpDelete]
        [Route("purge")]
        public async Task<IHttpActionResult> Purge([FromUri] DateTime? olderThan = null)
        {
            // Default: purge everything older than today (keep today's logs)
            var cutoff = olderThan ?? DateTime.UtcNow.AddDays(1);
            var result = await _auditLogger.PurgeAsync(cutoff);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { DeletedCount = result.Data }, $"Purged {result.Data} entries"));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        private AuditEntryResponse MapToResponse(AuditEntry entry)
        {
            return new AuditEntryResponse
            {
                Id = entry.Id,
                Timestamp = entry.Timestamp,
                UserId = entry.UserId,
                DeviceId = entry.DeviceId,
                Action = !string.IsNullOrEmpty(entry.CustomOperationType)
                    ? entry.CustomOperationType
                    : entry.OperationType.ToString(),
                Details = entry.Description,
                Success = entry.Success,
                ErrorMessage = entry.ErrorMessage
            };
        }
    }
}
