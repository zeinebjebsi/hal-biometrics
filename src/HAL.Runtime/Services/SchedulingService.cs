using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Interfaces;
using HAL.Core.Results;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for scheduling device operations.
    /// </summary>
    public class SchedulingService : ISchedulingService
    {
        private readonly ConcurrentDictionary<string, ScheduledJob> _jobs;
        private readonly ConcurrentDictionary<string, JobExecution> _runningJobs;
        private readonly ConcurrentBag<JobExecution> _executionHistory;
        private readonly ConcurrentDictionary<string, Func<ScheduledJob, IEnumerable<string>, CancellationToken, Task<OperationResult>>> _handlers;
        private readonly ConnectionManager _connectionManager;
        private readonly ILogger _logger;
        private readonly CancellationTokenSource _cts;
        private Task _schedulerTask;
        private bool _disposed;

        public event EventHandler<JobExecution> OnJobStarted;
        public event EventHandler<JobExecution> OnJobCompleted;
        public event EventHandler<JobExecution> OnJobFailed;

        public SchedulingService(ConnectionManager connectionManager, ILogger<SchedulingService> logger = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _logger = logger;
            _jobs = new ConcurrentDictionary<string, ScheduledJob>();
            _runningJobs = new ConcurrentDictionary<string, JobExecution>();
            _executionHistory = new ConcurrentBag<JobExecution>();
            _handlers = new ConcurrentDictionary<string, Func<ScheduledJob, IEnumerable<string>, CancellationToken, Task<OperationResult>>>();
            _cts = new CancellationTokenSource();

            RegisterDefaultHandlers();
        }

        public async Task StartAsync(CancellationToken ct = default)
        {
            if (_schedulerTask != null)
                return;

            _logger?.LogInformation("Starting scheduling service");
            _schedulerTask = SchedulerLoopAsync(_cts.Token);
            await Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken ct = default)
        {
            _cts.Cancel();

            if (_schedulerTask != null)
            {
                try
                {
                    await _schedulerTask;
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
            }

            _logger?.LogInformation("Scheduling service stopped");
        }

        public Task<OperationResult<ScheduledJob>> CreateJobAsync(
            ScheduledJob job,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(job.Id))
            {
                job.Id = Guid.NewGuid().ToString();
            }

            job.CreatedAt = DateTime.UtcNow;
            job.NextRunAt = CalculateNextRun(job);

            _jobs[job.Id] = job;

            _logger?.LogInformation("Created scheduled job {JobId}: {Name}", job.Id, job.Name);

            return Task.FromResult(OperationResult<ScheduledJob>.Ok(job));
        }

        public Task<OperationResult<ScheduledJob>> GetJobAsync(
            string jobId,
            CancellationToken ct = default)
        {
            if (_jobs.TryGetValue(jobId, out var job))
            {
                return Task.FromResult(OperationResult<ScheduledJob>.Ok(job));
            }

            return Task.FromResult(OperationResult<ScheduledJob>.Fail($"Job not found: {jobId}"));
        }

        public Task<OperationResult<IEnumerable<ScheduledJob>>> GetJobsAsync(
            CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<IEnumerable<ScheduledJob>>.Ok(_jobs.Values.ToList()));
        }

        public Task<OperationResult> UpdateJobAsync(
            ScheduledJob job,
            CancellationToken ct = default)
        {
            if (!_jobs.ContainsKey(job.Id))
            {
                return Task.FromResult(OperationResult.Fail($"Job not found: {job.Id}"));
            }

            job.NextRunAt = CalculateNextRun(job);
            _jobs[job.Id] = job;

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> DeleteJobAsync(
            string jobId,
            CancellationToken ct = default)
        {
            if (_jobs.TryRemove(jobId, out _))
            {
                _logger?.LogInformation("Deleted scheduled job {JobId}", jobId);
                return Task.FromResult(OperationResult.Ok());
            }

            return Task.FromResult(OperationResult.Fail($"Job not found: {jobId}"));
        }

        public Task<OperationResult> SetJobEnabledAsync(
            string jobId,
            bool enabled,
            CancellationToken ct = default)
        {
            if (_jobs.TryGetValue(jobId, out var job))
            {
                job.Enabled = enabled;
                if (enabled)
                {
                    job.NextRunAt = CalculateNextRun(job);
                }
                return Task.FromResult(OperationResult.Ok());
            }

            return Task.FromResult(OperationResult.Fail($"Job not found: {jobId}"));
        }

        public async Task<OperationResult<JobExecution>> RunJobNowAsync(
            string jobId,
            CancellationToken ct = default)
        {
            if (!_jobs.TryGetValue(jobId, out var job))
            {
                return OperationResult<JobExecution>.Fail($"Job not found: {jobId}");
            }

            var execution = await ExecuteJobAsync(job, ct);
            return OperationResult<JobExecution>.Ok(execution);
        }

        public Task<OperationResult<IEnumerable<JobExecution>>> GetExecutionHistoryAsync(
            string jobId = null,
            DateTime? from = null,
            DateTime? to = null,
            int limit = 100,
            CancellationToken ct = default)
        {
            var results = _executionHistory.AsEnumerable();

            if (!string.IsNullOrEmpty(jobId))
                results = results.Where(e => e.JobId == jobId);

            if (from.HasValue)
                results = results.Where(e => e.StartedAt >= from.Value);

            if (to.HasValue)
                results = results.Where(e => e.StartedAt <= to.Value);

            results = results.OrderByDescending(e => e.StartedAt).Take(limit);

            return Task.FromResult(OperationResult<IEnumerable<JobExecution>>.Ok(results.ToList()));
        }

        public Task<OperationResult<IEnumerable<JobExecution>>> GetRunningJobsAsync(
            CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<IEnumerable<JobExecution>>.Ok(_runningJobs.Values.ToList()));
        }

        public Task<OperationResult> CancelJobAsync(
            string executionId,
            CancellationToken ct = default)
        {
            // In a real implementation, we would track cancellation tokens per execution
            if (_runningJobs.TryRemove(executionId, out var execution))
            {
                execution.Status = JobExecutionStatus.Cancelled;
                execution.CompletedAt = DateTime.UtcNow;
                _executionHistory.Add(execution);
                return Task.FromResult(OperationResult.Ok());
            }

            return Task.FromResult(OperationResult.Fail($"Execution not found: {executionId}"));
        }

        public void RegisterJobHandler(
            string customJobType,
            Func<ScheduledJob, IEnumerable<string>, CancellationToken, Task<OperationResult>> handler)
        {
            _handlers[customJobType] = handler;
            _logger?.LogInformation("Registered handler for job type: {JobType}", customJobType);
        }

        public Task<OperationResult<IEnumerable<(ScheduledJob Job, DateTime NextRun)>>> GetUpcomingJobsAsync(
            int count = 10,
            CancellationToken ct = default)
        {
            var upcomingJobs = _jobs.Values
                .Where(j => j.Enabled && j.NextRunAt.HasValue)
                .OrderBy(j => j.NextRunAt)
                .Take(count)
                .Select(j => (j, j.NextRunAt.Value))
                .ToList();

            return Task.FromResult(OperationResult<IEnumerable<(ScheduledJob, DateTime)>>.Ok(upcomingJobs));
        }

        private async Task SchedulerLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), ct);

                    var now = DateTime.UtcNow;
                    var dueJobs = _jobs.Values
                        .Where(j => j.Enabled && j.NextRunAt.HasValue && j.NextRunAt.Value <= now)
                        .ToList();

                    foreach (var job in dueJobs)
                    {
                        if (ct.IsCancellationRequested)
                            break;

                        _ = ExecuteJobAsync(job, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error in scheduler loop");
                }
            }
        }

        private async Task<JobExecution> ExecuteJobAsync(ScheduledJob job, CancellationToken ct)
        {
            var execution = new JobExecution
            {
                JobId = job.Id,
                JobName = job.Name,
                StartedAt = DateTime.UtcNow,
                Status = JobExecutionStatus.Running
            };

            _runningJobs[execution.Id] = execution;
            OnJobStarted?.Invoke(this, execution);

            _logger?.LogInformation("Starting job {JobId}: {Name}", job.Id, job.Name);

            var stopwatch = Stopwatch.StartNew();

            try
            {
                using var timeoutCts = new CancellationTokenSource(job.Timeout);
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

                var deviceIds = job.AllDevices
                    ? _connectionManager.GetConnectedDeviceIds()
                    : job.TargetDeviceIds;

                OperationResult result;

                if (job.JobType == ScheduledJobType.Custom && !string.IsNullOrEmpty(job.CustomJobType))
                {
                    if (_handlers.TryGetValue(job.CustomJobType, out var handler))
                    {
                        result = await handler(job, deviceIds, linkedCts.Token);
                    }
                    else
                    {
                        result = OperationResult.Fail($"No handler registered for job type: {job.CustomJobType}");
                    }
                }
                else
                {
                    result = await ExecuteBuiltInJobAsync(job, deviceIds, linkedCts.Token);
                }

                stopwatch.Stop();

                execution.Status = result.Success ? JobExecutionStatus.Completed : JobExecutionStatus.Failed;
                execution.ErrorMessage = result.ErrorMessage;
                execution.DevicesProcessed = deviceIds.Count();

                if (result.Success)
                {
                    OnJobCompleted?.Invoke(this, execution);
                }
                else
                {
                    OnJobFailed?.Invoke(this, execution);
                }
            }
            catch (OperationCanceledException)
            {
                execution.Status = JobExecutionStatus.Cancelled;
                execution.ErrorMessage = "Job cancelled";
            }
            catch (Exception ex)
            {
                execution.Status = JobExecutionStatus.Failed;
                execution.ErrorMessage = ex.Message;
                OnJobFailed?.Invoke(this, execution);
                _logger?.LogError(ex, "Job {JobId} failed", job.Id);
            }
            finally
            {
                stopwatch.Stop();
                execution.CompletedAt = DateTime.UtcNow;
                _runningJobs.TryRemove(execution.Id, out _);
                _executionHistory.Add(execution);

                // Update job for next run
                job.LastRunAt = execution.StartedAt;
                job.NextRunAt = CalculateNextRun(job);
            }

            return execution;
        }

        private async Task<OperationResult> ExecuteBuiltInJobAsync(
            ScheduledJob job,
            IEnumerable<string> deviceIds,
            CancellationToken ct)
        {
            switch (job.JobType)
            {
                case ScheduledJobType.CollectLogs:
                    foreach (var deviceId in deviceIds)
                    {
                        ct.ThrowIfCancellationRequested();
                        var adapter = _connectionManager.GetDevice(deviceId);
                        if (adapter is ITimeAttendanceDevice taDevice)
                        {
                            await taDevice.GetLogsAsync(ct: ct);
                        }
                    }
                    return OperationResult.Ok();

                case ScheduledJobType.SyncTime:
                    foreach (var deviceId in deviceIds)
                    {
                        ct.ThrowIfCancellationRequested();
                        var adapter = _connectionManager.GetDevice(deviceId);
                        if (adapter is IDevice syncDevice)
                        {
                            await syncDevice.SyncTimeAsync(ct);
                        }
                    }
                    return OperationResult.Ok();

                case ScheduledJobType.HealthCheck:
                    // Health checks are handled by HealthMonitorService
                    return OperationResult.Ok();

                case ScheduledJobType.Reboot:
                    foreach (var deviceId in deviceIds)
                    {
                        ct.ThrowIfCancellationRequested();
                        var adapter = _connectionManager.GetDevice(deviceId);
                        if (adapter is IDevice rebootDevice)
                        {
                            await rebootDevice.RebootAsync(ct);
                        }
                    }
                    return OperationResult.Ok();

                case ScheduledJobType.ClearLogs:
                    foreach (var deviceId in deviceIds)
                    {
                        ct.ThrowIfCancellationRequested();
                        var adapter = _connectionManager.GetDevice(deviceId);
                        if (adapter is ITimeAttendanceDevice taDevice)
                        {
                            await taDevice.ClearLogsAsync(ct);
                        }
                    }
                    return OperationResult.Ok();

                default:
                    return OperationResult.Fail($"Unknown job type: {job.JobType}");
            }
        }

        private DateTime? CalculateNextRun(ScheduledJob job)
        {
            if (!job.Enabled)
                return null;

            var now = DateTime.UtcNow;

            // Simple interval-based scheduling
            if (job.Schedule?.Interval.HasValue == true)
            {
                var baseTime = job.LastRunAt ?? job.Schedule.StartTime ?? now;
                var nextRun = baseTime + job.Schedule.Interval.Value;

                while (nextRun <= now)
                {
                    nextRun += job.Schedule.Interval.Value;
                }

                return nextRun;
            }

            // Cron expression would require a cron parser library
            // For simplicity, default to 1 hour interval
            return now.AddHours(1);
        }

        private void RegisterDefaultHandlers()
        {
            // Register handlers for built-in job types
            _handlers["sync_users"] = async (job, deviceIds, ct) =>
            {
                // Custom sync users implementation
                return OperationResult.Ok();
            };
        }

        public void Dispose()
        {
            if (_disposed) return;

            _cts.Cancel();
            _cts.Dispose();
            _jobs.Clear();
            _disposed = true;
        }
    }
}
