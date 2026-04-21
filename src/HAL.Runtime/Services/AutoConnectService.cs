using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Interfaces;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// On startup: reconnects all persisted devices.
    /// Then runs a keep-alive loop that reconnects dropped devices every 60s.
    /// </summary>
    public class AutoConnectService : IDisposable
    {
        private readonly DevicePersistenceService _persistence;
        private readonly IDeviceManager _deviceManager;
        private CancellationTokenSource _cts;
        private Task _keepAliveTask;
        private const int KeepAliveIntervalSeconds = 60;

        public AutoConnectService(DevicePersistenceService persistence, IDeviceManager deviceManager)
        {
            _persistence = persistence;
            _deviceManager = deviceManager;
        }

        /// <summary>
        /// Loads persisted devices and connects them, then starts the keep-alive loop.
        /// </summary>
        public async Task StartAsync()
        {
            _cts = new CancellationTokenSource();

            var devices = _persistence.LoadAll();
            if (devices.Count > 0)
            {
                Log($"Auto-connecting {devices.Count} persisted device(s)...");
                foreach (var d in devices)
                {
                    await TryConnectAsync(d, _cts.Token);
                }
            }

            _keepAliveTask = Task.Run(() => KeepAliveLoopAsync(_cts.Token));
        }

        private async Task KeepAliveLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(KeepAliveIntervalSeconds), ct);

                    var persisted = _persistence.LoadAll();
                    foreach (var d in persisted)
                    {
                        var deviceId = $"{d.VendorName}_{d.IpAddress}_{d.Port}";
                        var existing = _deviceManager.GetDevice(deviceId);

                        if (existing == null)
                        {
                            Log($"Keep-alive: {deviceId} not connected — reconnecting...");
                            await TryConnectAsync(d, ct);
                            continue;
                        }

                        // Device exists but may be stale (SDK reports connected while TCP is dead).
                        var healResult = await _deviceManager.GetDeviceWithReconnectAsync<IDevice>(deviceId);
                        if (!healResult.Success)
                        {
                            Log($"Keep-alive: {deviceId} stale/unhealthy — reconnecting ({healResult.ErrorMessage})");
                            await TryConnectAsync(d, ct);
                        }
                    }
                }
                catch (TaskCanceledException) { break; }
                catch (Exception ex)
                {
                    Log($"Keep-alive loop error: {ex.Message}");
                }
            }
        }

        private async Task TryConnectAsync(PersistedDevice d, CancellationToken ct)
        {
            try
            {
                // Disconnect matching existing connections first to avoid duplicate/stale instances.
                var targetId = $"{d.VendorName}_{d.IpAddress}_{d.Port}";
                var connectedIds = _deviceManager.ConnectedDevices.Keys
                    .Where(id => id.Equals(targetId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                foreach (var id in connectedIds)
                {
                    await _deviceManager.DisconnectAsync(id, ct);
                }

                Log($"Connecting {d.VendorName} @ {d.IpAddress}:{d.Port}...");
                var result = await _deviceManager.ConnectAsync(
                    d.IpAddress, d.Port, d.VendorName, d.Options, ct);

                if (result.Success)
                    Log($"Connected {d.VendorName} @ {d.IpAddress}:{d.Port}");
                else
                    Log($"Failed to connect {d.IpAddress}:{d.Port} — {result.ErrorMessage}");
            }
            catch (Exception ex)
            {
                Log($"Exception connecting {d.IpAddress}:{d.Port} — {ex.Message}");
            }
        }

        private void Log(string msg) =>
            System.Diagnostics.Debug.WriteLine($"[AutoConnect] {DateTime.Now:HH:mm:ss} {msg}");

        public void Dispose()
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
    }
}
