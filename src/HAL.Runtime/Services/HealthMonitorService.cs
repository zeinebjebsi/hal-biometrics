using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Enums;
using HAL.Core.Results;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for monitoring device health and connectivity.
    /// </summary>
    public class HealthMonitorService : IHealthMonitor
    {
        private readonly ConnectionManager _connectionManager;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<string, DeviceHealth> _healthStates;
        private readonly CancellationTokenSource _cts;

        private TimeSpan _checkInterval = TimeSpan.FromMinutes(1);
        private int _degradedThreshold = 2;
        private int _unhealthyThreshold = 5;
        private TimeSpan _offlineThreshold = TimeSpan.FromMinutes(10);
        private Task _monitorTask;
        private bool _disposed;

        public event EventHandler<DeviceHealthChangedEventArgs> OnHealthChanged;

        public HealthMonitorService(ConnectionManager connectionManager, ILogger<HealthMonitorService> logger = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _logger = logger;
            _healthStates = new ConcurrentDictionary<string, DeviceHealth>();
            _cts = new CancellationTokenSource();
        }

        public async Task StartAsync(CancellationToken ct = default)
        {
            if (_monitorTask != null)
                return;

            _logger?.LogInformation("Starting health monitor with {Interval}s interval", _checkInterval.TotalSeconds);

            _monitorTask = MonitorLoopAsync(_cts.Token);
            await Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken ct = default)
        {
            _cts.Cancel();

            if (_monitorTask != null)
            {
                try
                {
                    await _monitorTask;
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
            }

            _logger?.LogInformation("Health monitor stopped");
        }

        public async Task<OperationResult<DeviceHealth>> CheckHealthAsync(string deviceId, CancellationToken ct = default)
        {
            try
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                if (adapter == null)
                {
                    return OperationResult<DeviceHealth>.Fail($"Device not found: {deviceId}");
                }

                var health = GetOrCreateHealth(deviceId);
                var previousStatus = health.Status;
                var stopwatch = Stopwatch.StartNew();

                try
                {
                    // Try to get device info as a health check
                    var infoResult = await adapter.GetDeviceInfoAsync(ct);
                    stopwatch.Stop();

                    if (infoResult.Success)
                    {
                        health.ResponseTime = stopwatch.Elapsed;
                        health.LastSuccessfulOperation = DateTime.UtcNow;
                        health.ConsecutiveFailures = 0;
                        health.LastError = null;
                        health.Status = adapter.Status == DeviceStatus.Connected
                            ? DeviceHealthStatus.Healthy
                            : DeviceHealthStatus.Degraded;
                    }
                    else
                    {
                        health.ConsecutiveFailures++;
                        health.LastError = infoResult.ErrorMessage;
                        UpdateHealthStatus(health);
                    }
                }
                catch (Exception ex)
                {
                    stopwatch.Stop();
                    health.ConsecutiveFailures++;
                    health.LastError = ex.Message;
                    UpdateHealthStatus(health);
                }

                health.LastChecked = DateTime.UtcNow;

                if (health.Status != previousStatus)
                {
                    RaiseHealthChanged(deviceId, previousStatus, health.Status, health);
                }

                return OperationResult<DeviceHealth>.Ok(health);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error checking health for device {DeviceId}", deviceId);
                return OperationResult<DeviceHealth>.Fail(ex);
            }
        }

        public DeviceHealth GetHealth(string deviceId)
        {
            return _healthStates.TryGetValue(deviceId, out var health) ? health : null;
        }

        public IReadOnlyDictionary<string, DeviceHealth> GetAllHealth()
        {
            return new Dictionary<string, DeviceHealth>(_healthStates);
        }

        public async Task<OperationResult<TimeSpan>> PingAsync(string deviceId, CancellationToken ct = default)
        {
            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
            {
                return OperationResult<TimeSpan>.Fail($"Device not found: {deviceId}");
            }

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var result = await adapter.GetDeviceInfoAsync(ct);
                stopwatch.Stop();

                if (result.Success)
                {
                    return OperationResult<TimeSpan>.Ok(stopwatch.Elapsed);
                }

                return OperationResult<TimeSpan>.Fail(result.ErrorMessage);
            }
            catch (Exception ex)
            {
                return OperationResult<TimeSpan>.Fail(ex);
            }
        }

        public void SetCheckInterval(TimeSpan interval)
        {
            _checkInterval = interval;
            _logger?.LogInformation("Health check interval set to {Interval}s", interval.TotalSeconds);
        }

        public void ConfigureThresholds(int degradedAfterFailures, int unhealthyAfterFailures, TimeSpan offlineAfter)
        {
            _degradedThreshold = degradedAfterFailures;
            _unhealthyThreshold = unhealthyAfterFailures;
            _offlineThreshold = offlineAfter;

            _logger?.LogInformation(
                "Health thresholds configured: Degraded after {Degraded} failures, Unhealthy after {Unhealthy} failures, Offline after {Offline}s",
                degradedAfterFailures, unhealthyAfterFailures, offlineAfter.TotalSeconds);
        }

        private async Task MonitorLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_checkInterval, ct);

                    foreach (var deviceId in _connectionManager.GetConnectedDeviceIds())
                    {
                        if (ct.IsCancellationRequested)
                            break;

                        await CheckHealthAsync(deviceId, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error in health monitor loop");
                }
            }
        }

        private DeviceHealth GetOrCreateHealth(string deviceId)
        {
            return _healthStates.GetOrAdd(deviceId, id => new DeviceHealth
            {
                DeviceId = id,
                Status = DeviceHealthStatus.Unknown,
                LastChecked = DateTime.UtcNow
            });
        }

        private void UpdateHealthStatus(DeviceHealth health)
        {
            if (health.LastSuccessfulOperation.HasValue &&
                DateTime.UtcNow - health.LastSuccessfulOperation.Value > _offlineThreshold)
            {
                health.Status = DeviceHealthStatus.Offline;
            }
            else if (health.ConsecutiveFailures >= _unhealthyThreshold)
            {
                health.Status = DeviceHealthStatus.Unhealthy;
            }
            else if (health.ConsecutiveFailures >= _degradedThreshold)
            {
                health.Status = DeviceHealthStatus.Degraded;
            }
        }

        private void RaiseHealthChanged(string deviceId, DeviceHealthStatus previous, DeviceHealthStatus current, DeviceHealth health)
        {
            _logger?.LogWarning("Device {DeviceId} health changed from {Previous} to {Current}",
                deviceId, previous, current);

            OnHealthChanged?.Invoke(this, new DeviceHealthChangedEventArgs(deviceId, previous, current, health));
        }

        public void Dispose()
        {
            if (_disposed) return;

            _cts.Cancel();
            _cts.Dispose();
            _healthStates.Clear();
            _disposed = true;
        }
    }
}
