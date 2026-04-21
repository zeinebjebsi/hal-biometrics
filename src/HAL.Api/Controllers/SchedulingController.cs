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
    /// Job scheduling operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/schedules")]
    public class SchedulingController : ApiController
    {
        private readonly ISchedulingService _schedulingService;

        public SchedulingController(ISchedulingService schedulingService)
        {
            _schedulingService = schedulingService;
        }

        /// <summary>
        /// Get all scheduled jobs
        /// </summary>
        [HttpGet]
        [Route("")]
        public async Task<IHttpActionResult> GetAll()
        {
            var result = await _schedulingService.GetJobsAsync();

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<ScheduleResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<ScheduleResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get a specific job
        /// </summary>
        [HttpGet]
        [Route("{jobId}")]
        public async Task<IHttpActionResult> Get(string jobId)
        {
            var result = await _schedulingService.GetJobAsync(jobId);

            if (result.Success)
            {
                return Ok(ApiResponse<ScheduleResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<ScheduleResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Create a new scheduled job
        /// </summary>
        [HttpPost]
        [Route("")]
        public async Task<IHttpActionResult> Create([FromBody] ScheduleRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.Name) || string.IsNullOrEmpty(request.Action))
            {
                return BadRequest("Name and Action are required");
            }

            ScheduledJobType jobType;
            if (!Enum.TryParse(request.Action, true, out jobType))
            {
                jobType = ScheduledJobType.Custom;
            }

            var job = new ScheduledJob
            {
                Name = request.Name,
                Description = request.Name,
                JobType = jobType,
                CustomJobType = jobType == ScheduledJobType.Custom ? request.Action : null,
                Schedule = new ScheduleDefinition
                {
                    CronExpression = request.CronExpression
                },
                TargetDeviceIds = request.DeviceId != null ? new List<string> { request.DeviceId } : new List<string>(),
                Enabled = request.Enabled,
                Parameters = request.Parameters ?? new Dictionary<string, object>()
            };

            var result = await _schedulingService.CreateJobAsync(job);

            if (result.Success)
            {
                return Ok(ApiResponse<ScheduleResponse>.Ok(MapToResponse(result.Data), "Job created"));
            }

            return Ok(ApiResponse<ScheduleResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Update a job
        /// </summary>
        [HttpPut]
        [Route("{jobId}")]
        public async Task<IHttpActionResult> Update(string jobId, [FromBody] ScheduleRequest request)
        {
            if (request == null)
            {
                return BadRequest("Request body is required");
            }

            ScheduledJobType jobType;
            if (!Enum.TryParse(request.Action, true, out jobType))
            {
                jobType = ScheduledJobType.Custom;
            }

            var job = new ScheduledJob
            {
                Id = jobId,
                Name = request.Name,
                JobType = jobType,
                CustomJobType = jobType == ScheduledJobType.Custom ? request.Action : null,
                Schedule = new ScheduleDefinition
                {
                    CronExpression = request.CronExpression
                },
                TargetDeviceIds = request.DeviceId != null ? new List<string> { request.DeviceId } : new List<string>(),
                Enabled = request.Enabled,
                Parameters = request.Parameters ?? new Dictionary<string, object>()
            };

            var result = await _schedulingService.UpdateJobAsync(job);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Job updated"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete a job
        /// </summary>
        [HttpDelete]
        [Route("{jobId}")]
        public async Task<IHttpActionResult> Delete(string jobId)
        {
            var result = await _schedulingService.DeleteJobAsync(jobId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Job deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Enable/disable a job
        /// </summary>
        [HttpPost]
        [Route("{jobId}/enabled/{enabled}")]
        public async Task<IHttpActionResult> SetEnabled(string jobId, bool enabled)
        {
            var result = await _schedulingService.SetJobEnabledAsync(jobId, enabled);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok($"Job {(enabled ? "enabled" : "disabled")}"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Run a job immediately
        /// </summary>
        [HttpPost]
        [Route("{jobId}/run")]
        public async Task<IHttpActionResult> RunNow(string jobId)
        {
            var result = await _schedulingService.RunJobNowAsync(jobId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    ExecutionId = result.Data.Id,
                    Status = result.Data.Status.ToString(),
                    StartedAt = result.Data.StartedAt
                }, "Job executed"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get job execution history
        /// </summary>
        [HttpGet]
        [Route("history")]
        public async Task<IHttpActionResult> GetHistory(
            [FromUri] string jobId = null,
            [FromUri] DateTime? from = null,
            [FromUri] DateTime? to = null,
            [FromUri] int limit = 100)
        {
            var result = await _schedulingService.GetExecutionHistoryAsync(jobId, from, to, limit);

            if (result.Success)
            {
                return Ok(ApiResponse<IEnumerable<JobExecution>>.Ok(result.Data));
            }

            return Ok(ApiResponse<IEnumerable<JobExecution>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get currently running jobs
        /// </summary>
        [HttpGet]
        [Route("running")]
        public async Task<IHttpActionResult> GetRunning()
        {
            var result = await _schedulingService.GetRunningJobsAsync();

            if (result.Success)
            {
                return Ok(ApiResponse<IEnumerable<JobExecution>>.Ok(result.Data));
            }

            return Ok(ApiResponse<IEnumerable<JobExecution>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Cancel a running job
        /// </summary>
        [HttpPost]
        [Route("cancel/{executionId}")]
        public async Task<IHttpActionResult> Cancel(string executionId)
        {
            var result = await _schedulingService.CancelJobAsync(executionId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Job cancelled"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get upcoming scheduled jobs
        /// </summary>
        [HttpGet]
        [Route("upcoming")]
        public async Task<IHttpActionResult> GetUpcoming([FromUri] int count = 10)
        {
            var result = await _schedulingService.GetUpcomingJobsAsync(count);

            if (result.Success)
            {
                var response = result.Data.Select(j => new
                {
                    JobId = j.Job.Id,
                    JobName = j.Job.Name,
                    NextRun = j.NextRun
                });
                return Ok(ApiResponse<object>.Ok(response));
            }

            return Ok(ApiResponse<object>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Start the scheduling service
        /// </summary>
        [HttpPost]
        [Route("start")]
        public async Task<IHttpActionResult> Start()
        {
            await _schedulingService.StartAsync();
            return Ok(ApiResponse.Ok("Scheduling service started"));
        }

        /// <summary>
        /// Stop the scheduling service
        /// </summary>
        [HttpPost]
        [Route("stop")]
        public async Task<IHttpActionResult> Stop()
        {
            await _schedulingService.StopAsync();
            return Ok(ApiResponse.Ok("Scheduling service stopped"));
        }

        private ScheduleResponse MapToResponse(ScheduledJob job)
        {
            return new ScheduleResponse
            {
                ScheduleId = job.Id,
                Name = job.Name,
                DeviceId = job.TargetDeviceIds?.FirstOrDefault(),
                Action = job.JobType == ScheduledJobType.Custom ? job.CustomJobType : job.JobType.ToString(),
                CronExpression = job.Schedule?.CronExpression,
                Enabled = job.Enabled,
                NextRun = job.NextRunAt,
                LastRun = job.LastRunAt
            };
        }
    }
}
