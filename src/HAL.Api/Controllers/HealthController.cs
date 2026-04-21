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
    /// Device health monitoring operations
    /// </summary>
    [RoutePrefix("api/health")]
    public class HealthController : ApiController
    {
        private readonly IHealthMonitor _healthMonitor;

        public HealthController(IHealthMonitor healthMonitor)
        {
            _healthMonitor = healthMonitor;
        }

        /// <summary>
        /// Get health status of all devices
        /// </summary>
        [HttpGet]
        [Route("")]
        public IHttpActionResult GetAll()
        {
            var allHealth = _healthMonitor.GetAllHealth();
            var responses = allHealth.Select(kvp => MapToResponse(kvp.Value)).ToList();
            return Ok(ApiResponse<IEnumerable<DeviceHealthResponse>>.Ok(responses));
        }

        /// <summary>
        /// Get health status of a specific device
        /// </summary>
        [HttpGet]
        [Route("{deviceId}")]
        public IHttpActionResult Get(string deviceId)
        {
            var health = _healthMonitor.GetHealth(deviceId);
            if (health == null)
            {
                return NotFound();
            }

            return Ok(ApiResponse<DeviceHealthResponse>.Ok(MapToResponse(health)));
        }

        /// <summary>
        /// Check health of a specific device (performs active check)
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/check")]
        public async Task<IHttpActionResult> CheckHealth(string deviceId)
        {
            var result = await _healthMonitor.CheckHealthAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<DeviceHealthResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<DeviceHealthResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Ping a device to check connectivity
        /// </summary>
        [HttpPost]
        [Route("{deviceId}/ping")]
        public async Task<IHttpActionResult> Ping(string deviceId)
        {
            var result = await _healthMonitor.PingAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new { ResponseTimeMs = result.Data.TotalMilliseconds }));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Start health monitoring
        /// </summary>
        [HttpPost]
        [Route("start")]
        public async Task<IHttpActionResult> Start()
        {
            await _healthMonitor.StartAsync();
            return Ok(ApiResponse.Ok("Health monitoring started"));
        }

        /// <summary>
        /// Stop health monitoring
        /// </summary>
        [HttpPost]
        [Route("stop")]
        public async Task<IHttpActionResult> Stop()
        {
            await _healthMonitor.StopAsync();
            return Ok(ApiResponse.Ok("Health monitoring stopped"));
        }

        /// <summary>
        /// Set health check interval
        /// </summary>
        [HttpPost]
        [Route("interval/{seconds}")]
        public IHttpActionResult SetInterval(int seconds)
        {
            if (seconds < 1)
            {
                return BadRequest("Interval must be at least 1 second");
            }

            _healthMonitor.SetCheckInterval(TimeSpan.FromSeconds(seconds));
            return Ok(ApiResponse.Ok($"Health check interval set to {seconds} seconds"));
        }

        /// <summary>
        /// Configure health thresholds
        /// </summary>
        [HttpPost]
        [Route("thresholds")]
        public IHttpActionResult ConfigureThresholds([FromBody] HealthThresholdsRequest request)
        {
            if (request == null)
            {
                return BadRequest("Request body is required");
            }

            _healthMonitor.ConfigureThresholds(
                request.DegradedAfterFailures,
                request.UnhealthyAfterFailures,
                TimeSpan.FromMinutes(request.OfflineAfterMinutes));

            return Ok(ApiResponse.Ok("Health thresholds configured"));
        }

        private DeviceHealthResponse MapToResponse(DeviceHealth health)
        {
            return new DeviceHealthResponse
            {
                DeviceId = health.DeviceId,
                Status = health.Status.ToString(),
                LastChecked = health.LastChecked,
                LastSuccessfulOperation = health.LastSuccessfulOperation,
                ResponseTimeMs = health.ResponseTime?.TotalMilliseconds,
                ConsecutiveFailures = health.ConsecutiveFailures,
                LastError = health.LastError,
                Metrics = health.Metrics
            };
        }
    }
}
