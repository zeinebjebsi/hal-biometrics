using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Type of scheduled job.
    /// </summary>
    public enum ScheduledJobType
    {
        CollectLogs,
        SyncUsers,
        SyncTime,
        HealthCheck,
        Backup,
        ClearLogs,
        Reboot,
        Custom
    }

    /// <summary>
    /// Job execution status.
    /// </summary>
    public enum JobExecutionStatus
    {
        Pending,
        Running,
        Completed,
        Failed,
        Cancelled,
        Skipped
    }

    /// <summary>
    /// Schedule definition.
    /// </summary>
    public class ScheduleDefinition
    {
        /// <summary>
        /// Cron expression for scheduling (e.g., "0 0 * * *" for daily at midnight).
        /// </summary>
        public string CronExpression { get; set; }

        /// <summary>
        /// Simple interval (alternative to cron).
        /// </summary>
        public TimeSpan? Interval { get; set; }

        /// <summary>
        /// Start time for the schedule.
        /// </summary>
        public DateTime? StartTime { get; set; }

        /// <summary>
        /// End time for the schedule.
        /// </summary>
        public DateTime? EndTime { get; set; }

        /// <summary>
        /// Days of week to run (if applicable).
        /// </summary>
        public List<DayOfWeek> DaysOfWeek { get; set; }

        /// <summary>
        /// Time zone for the schedule.
        /// </summary>
        public string TimeZone { get; set; } = "UTC";
    }

    /// <summary>
    /// Scheduled job definition.
    /// </summary>
    public class ScheduledJob
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; }
        public string Description { get; set; }
        public ScheduledJobType JobType { get; set; }
        public string CustomJobType { get; set; }
        public ScheduleDefinition Schedule { get; set; }
        public List<string> TargetDeviceIds { get; set; } = new List<string>();
        public bool AllDevices { get; set; } = false;
        public Dictionary<string, object> Parameters { get; set; } = new Dictionary<string, object>();
        public bool Enabled { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastRunAt { get; set; }
        public DateTime? NextRunAt { get; set; }
        public int MaxRetries { get; set; } = 3;
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(30);
    }

    /// <summary>
    /// Job execution record.
    /// </summary>
    public class JobExecution
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string JobId { get; set; }
        public string JobName { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public JobExecutionStatus Status { get; set; }
        public string ErrorMessage { get; set; }
        public int DevicesProcessed { get; set; }
        public int DevicesFailed { get; set; }
        public Dictionary<string, string> DeviceResults { get; set; } = new Dictionary<string, string>();
        public TimeSpan? Duration => CompletedAt.HasValue ? CompletedAt.Value - StartedAt : null;
    }

    /// <summary>
    /// Service for scheduling device operations.
    /// </summary>
    public interface ISchedulingService : IDisposable
    {
        /// <summary>
        /// Event raised when a job starts.
        /// </summary>
        event EventHandler<JobExecution> OnJobStarted;

        /// <summary>
        /// Event raised when a job completes.
        /// </summary>
        event EventHandler<JobExecution> OnJobCompleted;

        /// <summary>
        /// Event raised when a job fails.
        /// </summary>
        event EventHandler<JobExecution> OnJobFailed;

        /// <summary>
        /// Start the scheduling service.
        /// </summary>
        Task StartAsync(CancellationToken ct = default);

        /// <summary>
        /// Stop the scheduling service.
        /// </summary>
        Task StopAsync(CancellationToken ct = default);

        /// <summary>
        /// Create a scheduled job.
        /// </summary>
        Task<OperationResult<ScheduledJob>> CreateJobAsync(
            ScheduledJob job,
            CancellationToken ct = default);

        /// <summary>
        /// Get a job by ID.
        /// </summary>
        Task<OperationResult<ScheduledJob>> GetJobAsync(
            string jobId,
            CancellationToken ct = default);

        /// <summary>
        /// Get all scheduled jobs.
        /// </summary>
        Task<OperationResult<IEnumerable<ScheduledJob>>> GetJobsAsync(
            CancellationToken ct = default);

        /// <summary>
        /// Update a job.
        /// </summary>
        Task<OperationResult> UpdateJobAsync(
            ScheduledJob job,
            CancellationToken ct = default);

        /// <summary>
        /// Delete a job.
        /// </summary>
        Task<OperationResult> DeleteJobAsync(
            string jobId,
            CancellationToken ct = default);

        /// <summary>
        /// Enable/disable a job.
        /// </summary>
        Task<OperationResult> SetJobEnabledAsync(
            string jobId,
            bool enabled,
            CancellationToken ct = default);

        /// <summary>
        /// Run a job immediately (outside of schedule).
        /// </summary>
        Task<OperationResult<JobExecution>> RunJobNowAsync(
            string jobId,
            CancellationToken ct = default);

        /// <summary>
        /// Get job execution history.
        /// </summary>
        Task<OperationResult<IEnumerable<JobExecution>>> GetExecutionHistoryAsync(
            string jobId = null,
            DateTime? from = null,
            DateTime? to = null,
            int limit = 100,
            CancellationToken ct = default);

        /// <summary>
        /// Get current running jobs.
        /// </summary>
        Task<OperationResult<IEnumerable<JobExecution>>> GetRunningJobsAsync(
            CancellationToken ct = default);

        /// <summary>
        /// Cancel a running job.
        /// </summary>
        Task<OperationResult> CancelJobAsync(
            string executionId,
            CancellationToken ct = default);

        /// <summary>
        /// Register a custom job handler.
        /// </summary>
        void RegisterJobHandler(
            string customJobType,
            Func<ScheduledJob, IEnumerable<string>, CancellationToken, Task<OperationResult>> handler);

        /// <summary>
        /// Get next scheduled run times.
        /// </summary>
        Task<OperationResult<IEnumerable<(ScheduledJob Job, DateTime NextRun)>>> GetUpcomingJobsAsync(
            int count = 10,
            CancellationToken ct = default);
    }
}
