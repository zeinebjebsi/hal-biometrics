using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Health status of a device.
    /// </summary>
    public enum DeviceHealthStatus
    {
        Unknown,
        Healthy,
        Degraded,
        Unhealthy,
        Offline
    }

    /// <summary>
    /// Represents the health state of a device.
    /// </summary>
    public class DeviceHealth
    {
        public string DeviceId { get; set; }
        public DeviceHealthStatus Status { get; set; }
        public DateTime LastChecked { get; set; }
        public DateTime? LastSuccessfulOperation { get; set; }
        public TimeSpan? ResponseTime { get; set; }
        public int ConsecutiveFailures { get; set; }
        public string LastError { get; set; }
        public Dictionary<string, object> Metrics { get; set; } = new Dictionary<string, object>();
    }

    /// <summary>
    /// Service for monitoring device health and connectivity.
    /// </summary>
    public interface IHealthMonitor : IDisposable
    {
        /// <summary>
        /// Event raised when device health status changes.
        /// </summary>
        event EventHandler<DeviceHealthChangedEventArgs> OnHealthChanged;

        /// <summary>
        /// Start monitoring all connected devices.
        /// </summary>
        Task StartAsync(CancellationToken ct = default);

        /// <summary>
        /// Stop monitoring.
        /// </summary>
        Task StopAsync(CancellationToken ct = default);

        /// <summary>
        /// Check health of a specific device.
        /// </summary>
        Task<OperationResult<DeviceHealth>> CheckHealthAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Get current health status of a device.
        /// </summary>
        DeviceHealth GetHealth(string deviceId);

        /// <summary>
        /// Get health status of all monitored devices.
        /// </summary>
        IReadOnlyDictionary<string, DeviceHealth> GetAllHealth();

        /// <summary>
        /// Ping a device to check connectivity.
        /// </summary>
        Task<OperationResult<TimeSpan>> PingAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Set the health check interval.
        /// </summary>
        void SetCheckInterval(TimeSpan interval);

        /// <summary>
        /// Configure thresholds for health status transitions.
        /// </summary>
        void ConfigureThresholds(int degradedAfterFailures, int unhealthyAfterFailures, TimeSpan offlineAfter);
    }

    /// <summary>
    /// Event args for health status changes.
    /// </summary>
    public class DeviceHealthChangedEventArgs : EventArgs
    {
        public string DeviceId { get; }
        public DeviceHealthStatus PreviousStatus { get; }
        public DeviceHealthStatus CurrentStatus { get; }
        public DeviceHealth Health { get; }

        public DeviceHealthChangedEventArgs(string deviceId, DeviceHealthStatus previousStatus,
            DeviceHealthStatus currentStatus, DeviceHealth health)
        {
            DeviceId = deviceId;
            PreviousStatus = previousStatus;
            CurrentStatus = currentStatus;
            Health = health;
        }
    }
}
