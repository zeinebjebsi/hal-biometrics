using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
    /// Service for managing device firmware.
    /// </summary>
    public class FirmwareService : IFirmwareService
    {
        private readonly ConnectionManager _connectionManager;
        private readonly IBackupService _backupService;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<string, FirmwareUpdateProgress> _activeUpdates;
        private readonly ConcurrentDictionary<string, List<FirmwareInfo>> _firmwareHistory;

        public event EventHandler<FirmwareUpdateProgress> OnProgress;

        public FirmwareService(
            ConnectionManager connectionManager,
            IBackupService backupService = null,
            ILogger<FirmwareService> logger = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _backupService = backupService;
            _logger = logger;
            _activeUpdates = new ConcurrentDictionary<string, FirmwareUpdateProgress>();
            _firmwareHistory = new ConcurrentDictionary<string, List<FirmwareInfo>>();
        }

        public async Task<OperationResult<FirmwareInfo>> GetCurrentFirmwareAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
            {
                return OperationResult<FirmwareInfo>.Fail($"Device not found: {deviceId}");
            }

            try
            {
                var infoResult = await adapter.GetDeviceInfoAsync(ct);
                if (!infoResult.Success)
                {
                    return OperationResult<FirmwareInfo>.Fail(infoResult.ErrorMessage);
                }

                var firmwareInfo = new FirmwareInfo
                {
                    Version = infoResult.Data.FirmwareVersion,
                    VendorName = adapter.VendorName,
                    ModelName = infoResult.Data.Model
                };

                return OperationResult<FirmwareInfo>.Ok(firmwareInfo);
            }
            catch (Exception ex)
            {
                return OperationResult<FirmwareInfo>.Fail(ex);
            }
        }

        public Task<OperationResult<FirmwareInfo>> CheckForUpdateAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            // In a real implementation, this would check a firmware repository
            // For now, we return that no update is available
            _logger?.LogInformation("Checking for firmware updates for device {DeviceId}", deviceId);

            return Task.FromResult(OperationResult<FirmwareInfo>.Fail("No firmware update available"));
        }

        public async Task<OperationResult> UpdateFromFileAsync(
            string deviceId,
            string firmwarePath,
            FirmwareUpdateOptions options = null,
            CancellationToken ct = default)
        {
            if (!File.Exists(firmwarePath))
            {
                return OperationResult.Fail($"Firmware file not found: {firmwarePath}");
            }

            using var stream = File.OpenRead(firmwarePath);
            return await UpdateFromStreamAsync(deviceId, stream, options, ct);
        }

        public async Task<OperationResult> UpdateFromStreamAsync(
            string deviceId,
            Stream firmwareStream,
            FirmwareUpdateOptions options = null,
            CancellationToken ct = default)
        {
            options = options ?? new FirmwareUpdateOptions();

            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
            {
                return OperationResult.Fail($"Device not found: {deviceId}");
            }

            // Initialize progress
            var progress = new FirmwareUpdateProgress
            {
                DeviceId = deviceId,
                Status = FirmwareUpdateStatus.Pending,
                PercentComplete = 0
            };
            _activeUpdates[deviceId] = progress;

            try
            {
                // Backup before update if requested
                if (options.BackupBeforeUpdate && _backupService != null)
                {
                    UpdateProgress(deviceId, FirmwareUpdateStatus.Validating, 5, "Creating backup...");

                    var backupResult = await _backupService.CreateBackupAsync(
                        deviceId, BackupType.All, "Pre-firmware update backup", ct);

                    if (!backupResult.Success)
                    {
                        _logger?.LogWarning("Failed to create backup before firmware update: {Error}", backupResult.ErrorMessage);
                    }
                }

                // Validate firmware
                if (options.VerifyIntegrity)
                {
                    UpdateProgress(deviceId, FirmwareUpdateStatus.Validating, 10, "Validating firmware...");
                    // In a real implementation, validate firmware signature/checksum
                }

                // Read firmware data
                UpdateProgress(deviceId, FirmwareUpdateStatus.Downloading, 20, "Reading firmware...");

                using var memoryStream = new MemoryStream();
                await firmwareStream.CopyToAsync(memoryStream);
                var firmwareData = memoryStream.ToArray();

                // Simulate firmware upload progress
                UpdateProgress(deviceId, FirmwareUpdateStatus.Installing, 30, "Uploading firmware...");

                // In a real implementation, this would use device-specific firmware upload
                // For now, we simulate the process
                for (int i = 30; i <= 80; i += 10)
                {
                    ct.ThrowIfCancellationRequested();
                    await Task.Delay(500, ct);
                    UpdateProgress(deviceId, FirmwareUpdateStatus.Installing, i, "Installing firmware...");
                }

                UpdateProgress(deviceId, FirmwareUpdateStatus.Installing, 90, "Finalizing installation...");

                // Record in history
                var currentFirmware = await GetCurrentFirmwareAsync(deviceId, ct);
                if (currentFirmware.Success)
                {
                    var history = _firmwareHistory.GetOrAdd(deviceId, _ => new List<FirmwareInfo>());
                    history.Add(currentFirmware.Data);
                }

                // Reboot if requested
                if (options.AutoReboot && adapter is IDevice device)
                {
                    UpdateProgress(deviceId, FirmwareUpdateStatus.Rebooting, 95, "Rebooting device...");
                    await device.RebootAsync(ct);
                }

                UpdateProgress(deviceId, FirmwareUpdateStatus.Completed, 100, "Firmware update completed");

                _logger?.LogInformation("Firmware update completed for device {DeviceId}", deviceId);

                return OperationResult.Ok();
            }
            catch (OperationCanceledException)
            {
                UpdateProgress(deviceId, FirmwareUpdateStatus.Cancelled, progress.PercentComplete, "Update cancelled");
                return OperationResult.Fail("Firmware update cancelled");
            }
            catch (Exception ex)
            {
                UpdateProgress(deviceId, FirmwareUpdateStatus.Failed, progress.PercentComplete, ex.Message);
                _logger?.LogError(ex, "Firmware update failed for device {DeviceId}", deviceId);
                return OperationResult.Fail(ex);
            }
            finally
            {
                _activeUpdates.TryRemove(deviceId, out _);
            }
        }

        public async Task<OperationResult> UpdateFromUrlAsync(
            string deviceId,
            string firmwareUrl,
            FirmwareUpdateOptions options = null,
            CancellationToken ct = default)
        {
            try
            {
                UpdateProgress(deviceId, FirmwareUpdateStatus.Downloading, 0, "Downloading firmware...");

                using var webClient = new System.Net.WebClient();
                var data = await webClient.DownloadDataTaskAsync(firmwareUrl);

                using var stream = new MemoryStream(data);
                return await UpdateFromStreamAsync(deviceId, stream, options, ct);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail($"Failed to download firmware: {ex.Message}");
            }
        }

        public Task<OperationResult<FirmwareUpdateProgress>> GetUpdateStatusAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            if (_activeUpdates.TryGetValue(deviceId, out var progress))
            {
                return Task.FromResult(OperationResult<FirmwareUpdateProgress>.Ok(progress));
            }

            return Task.FromResult(OperationResult<FirmwareUpdateProgress>.Fail("No active update"));
        }

        public Task<OperationResult> CancelUpdateAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            if (_activeUpdates.TryGetValue(deviceId, out var progress))
            {
                progress.Status = FirmwareUpdateStatus.Cancelled;
                // In a real implementation, we would need a way to cancel the operation
                return Task.FromResult(OperationResult.Ok());
            }

            return Task.FromResult(OperationResult.Fail("No active update to cancel"));
        }

        public async Task<OperationResult<FirmwareInfo>> ValidateFirmwareAsync(
            string firmwarePath,
            CancellationToken ct = default)
        {
            try
            {
                if (!File.Exists(firmwarePath))
                {
                    return OperationResult<FirmwareInfo>.Fail($"File not found: {firmwarePath}");
                }

                var fileInfo = new FileInfo(firmwarePath);

                // Compute checksum
                using var sha256 = SHA256.Create();
                using var stream = File.OpenRead(firmwarePath);
                var hash = sha256.ComputeHash(stream);
                var checksum = Convert.ToBase64String(hash);

                var info = new FirmwareInfo
                {
                    Size = fileInfo.Length,
                    Checksum = checksum
                };

                return OperationResult<FirmwareInfo>.Ok(info);
            }
            catch (Exception ex)
            {
                return OperationResult<FirmwareInfo>.Fail(ex);
            }
        }

        public Task<OperationResult<IEnumerable<FirmwareInfo>>> GetFirmwareHistoryAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            if (_firmwareHistory.TryGetValue(deviceId, out var history))
            {
                return Task.FromResult(OperationResult<IEnumerable<FirmwareInfo>>.Ok(history.AsEnumerable()));
            }

            return Task.FromResult(OperationResult<IEnumerable<FirmwareInfo>>.Ok(Enumerable.Empty<FirmwareInfo>()));
        }

        public Task<OperationResult> RollbackAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            // In a real implementation, this would restore previous firmware
            // Most devices don't support this directly
            return Task.FromResult(OperationResult.Fail("Firmware rollback not supported"));
        }

        public async Task<OperationResult<Dictionary<string, FirmwareUpdateProgress>>> BatchUpdateAsync(
            IEnumerable<string> deviceIds,
            string firmwarePath,
            FirmwareUpdateOptions options = null,
            int maxParallel = 3,
            CancellationToken ct = default)
        {
            var results = new Dictionary<string, FirmwareUpdateProgress>();
            var semaphore = new SemaphoreSlim(maxParallel);

            var tasks = deviceIds.Select(async deviceId =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    var result = await UpdateFromFileAsync(deviceId, firmwarePath, options, ct);
                    results[deviceId] = _activeUpdates.TryGetValue(deviceId, out var progress)
                        ? progress
                        : new FirmwareUpdateProgress
                        {
                            DeviceId = deviceId,
                            Status = result.Success ? FirmwareUpdateStatus.Completed : FirmwareUpdateStatus.Failed,
                            ErrorMessage = result.ErrorMessage
                        };
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);

            return OperationResult<Dictionary<string, FirmwareUpdateProgress>>.Ok(results);
        }

        private void UpdateProgress(string deviceId, FirmwareUpdateStatus status, double percent, string step)
        {
            if (_activeUpdates.TryGetValue(deviceId, out var progress))
            {
                progress.Status = status;
                progress.PercentComplete = percent;
                progress.CurrentStep = step;

                if (status == FirmwareUpdateStatus.Failed)
                {
                    progress.ErrorMessage = step;
                }

                OnProgress?.Invoke(this, progress);
            }
        }
    }
}
