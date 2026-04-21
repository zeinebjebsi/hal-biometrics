using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Contracts;
using HAL.Core.Interfaces;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Capabilities.Domains;
using HAL.Core.Results;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for backing up and restoring device data.
    /// </summary>
    public class BackupService : IBackupService
    {
        private readonly ConnectionManager _connectionManager;
        private readonly IDeviceCache _deviceCache;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<string, BackupInfo> _backups;
        private string _backupDirectory;
        private int _maxBackupsPerDevice = 10;
        private TimeSpan _maxAge = TimeSpan.FromDays(30);

        public BackupService(ConnectionManager connectionManager, string backupDirectory = null, ILogger<BackupService> logger = null, IDeviceCache deviceCache = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _deviceCache = deviceCache;
            _logger = logger;
            _backups = new ConcurrentDictionary<string, BackupInfo>();
            _backupDirectory = backupDirectory ?? Path.Combine(Path.GetTempPath(), "HAL", "Backups");

            if (!Directory.Exists(_backupDirectory))
            {
                Directory.CreateDirectory(_backupDirectory);
            }

            LoadExistingBackups();
        }

        public async Task<OperationResult<BackupInfo>> CreateBackupAsync(
            string deviceId,
            BackupType dataTypes = BackupType.All,
            string description = null,
            CancellationToken ct = default)
        {
            var fileName = $"backup_{deviceId}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json";
            var filePath = Path.Combine(_backupDirectory, fileName);

            return await CreateBackupAsync(deviceId, filePath, dataTypes, description, ct);
        }

        public async Task<OperationResult<BackupInfo>> CreateBackupAsync(
            string deviceId,
            string outputPath,
            BackupType dataTypes = BackupType.All,
            string description = null,
            CancellationToken ct = default)
        {
            try
            {
                var legacyAdapter = _connectionManager.GetDevice(deviceId);
                var registryAdapter = ((IDeviceRegistry)_connectionManager).GetDevice(deviceId);
                if (legacyAdapter == null && registryAdapter == null)
                {
                    return OperationResult<BackupInfo>.Fail($"Device not found: {deviceId}");
                }

                var backupData = new Dictionary<string, object>();
                var itemCounts = new Dictionary<string, int>();

                _logger?.LogInformation("Starting backup for device {DeviceId}", deviceId);

                // Backup users — try cache first (instant), fall back to live device fetch.
                // ZKTeco live fetch via CZKEM SDK can take minutes; cache is populated by
                // the Users page and is up-to-date for normal usage patterns.
                if ((dataTypes & BackupType.Users) != 0)
                {
                    List<Core.Models.Person> users = null;

                    // 1. Try backend cache
                    if (_deviceCache != null)
                    {
                        var cached = await _deviceCache.GetUsersAsync(deviceId);
                        if (cached.Success && cached.Data != null)
                        {
                            users = cached.Data.ToList();
                            _logger?.LogInformation("Backup: loaded {Count} users from cache for {DeviceId}", users.Count, deviceId);
                        }
                    }

                    // 2. Cache miss → fetch from device with a 90-second cap
                    if (users == null)
                    {
                        using var fetchCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        fetchCts.CancelAfter(TimeSpan.FromSeconds(90));
                        try
                        {
                            if (legacyAdapter is ITimeAttendanceDevice taDevice)
                            {
                                var r = await taDevice.GetUsersAsync(fetchCts.Token);
                                if (r.Success) users = r.Data.ToList();
                            }
                            else if (registryAdapter != null)
                            {
                                var r = await registryAdapter.ExecuteAsync<IEnumerable<Core.Models.Person>>(
                                    AttendanceCapabilities.AttendanceUsers, "getAll", null, fetchCts.Token);
                                if (r.Success && r.Data != null) users = r.Data.ToList();
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            _logger?.LogWarning("Backup: user fetch timed out for {DeviceId} — users not included", deviceId);
                        }
                    }

                    if (users != null)
                    {
                        backupData["users"] = users;
                        itemCounts["Users"] = users.Count;
                    }
                }

                // Backup attendance logs — try cache first, fall back to live fetch with 90-second cap.
                if ((dataTypes & BackupType.AttendanceLogs) != 0)
                {
                    List<Core.Models.AttendanceLog> logs = null;

                    // 1. Try backend cache
                    if (_deviceCache != null)
                    {
                        var cached = await _deviceCache.GetLogsAsync(deviceId);
                        if (cached.Success && cached.Data != null)
                        {
                            logs = cached.Data.ToList();
                            _logger?.LogInformation("Backup: loaded {Count} logs from cache for {DeviceId}", logs.Count, deviceId);
                        }
                    }

                    // 2. Cache miss → fetch from device with a 90-second cap
                    if (logs == null)
                    {
                        using var fetchCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        fetchCts.CancelAfter(TimeSpan.FromSeconds(90));
                        try
                        {
                            if (legacyAdapter is ITimeAttendanceDevice taDevice2)
                            {
                                var r = await taDevice2.GetLogsAsync(ct: fetchCts.Token);
                                if (r.Success) logs = r.Data.ToList();
                            }
                            else if (registryAdapter != null)
                            {
                                var r = await registryAdapter.ExecuteAsync<IEnumerable<Core.Models.AttendanceLog>>(
                                    AttendanceCapabilities.AttendanceRead, "getAll", null, fetchCts.Token);
                                if (r.Success && r.Data != null) logs = r.Data.ToList();
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            _logger?.LogWarning("Backup: log fetch timed out for {DeviceId} — logs not included", deviceId);
                        }
                    }

                    if (logs != null)
                    {
                        backupData["attendanceLogs"] = logs;
                        itemCounts["AttendanceLogs"] = logs.Count;
                    }
                }

                // Backup doors
                if ((dataTypes & BackupType.DoorConfiguration) != 0 && legacyAdapter is IAccessControlDevice acDevice)
                {
                    var doorsResult = await acDevice.GetDoorsAsync(ct);
                    if (doorsResult.Success)
                    {
                        var doors = doorsResult.Data.ToList();
                        backupData["doors"] = doors;
                        itemCounts["Doors"] = doors.Count;
                    }
                }

                // Backup time zones
                if ((dataTypes & BackupType.TimeZones) != 0 && legacyAdapter is IAccessControlDevice acDevice2)
                {
                    var tzResult = await acDevice2.GetTimeZonesAsync(ct);
                    if (tzResult.Success)
                    {
                        var timeZones = tzResult.Data.ToList();
                        backupData["timeZones"] = timeZones;
                        itemCounts["TimeZones"] = timeZones.Count;
                    }
                }

                // Serialize and save
                var json = JsonConvert.SerializeObject(backupData, Formatting.Indented);
                File.WriteAllText(outputPath, json);

                // Create backup info
                var fileInfo = new FileInfo(outputPath);
                var backupInfo = new BackupInfo
                {
                    DeviceId = deviceId,
                    DeviceName = deviceId,
                    VendorName = legacyAdapter?.VendorName ?? registryAdapter?.VendorName,
                    IncludedData = dataTypes,
                    SizeBytes = fileInfo.Length,
                    FilePath = outputPath,
                    Checksum = ComputeChecksum(outputPath),
                    Description = description,
                    ItemCounts = itemCounts
                };

                _backups[backupInfo.Id] = backupInfo;

                // Save backup metadata
                await SaveBackupMetadataAsync(backupInfo, ct);

                // Enforce retention policy
                await EnforceRetentionAsync(deviceId, ct);

                _logger?.LogInformation("Backup created: {BackupId} ({Size} bytes)", backupInfo.Id, backupInfo.SizeBytes);

                return OperationResult<BackupInfo>.Ok(backupInfo);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error creating backup for device {DeviceId}", deviceId);
                return OperationResult<BackupInfo>.Fail(ex);
            }
        }

        public async Task<OperationResult<RestoreResult>> RestoreBackupAsync(
            string deviceId,
            string backupId,
            RestoreOptions options = null,
            CancellationToken ct = default)
        {
            if (!_backups.TryGetValue(backupId, out var backupInfo))
            {
                return OperationResult<RestoreResult>.Fail($"Backup not found: {backupId}");
            }

            return await RestoreFromFileAsync(deviceId, backupInfo.FilePath, options, ct);
        }

        public async Task<OperationResult<RestoreResult>> RestoreFromFileAsync(
            string deviceId,
            string filePath,
            RestoreOptions options = null,
            CancellationToken ct = default)
        {
            try
            {
                using var stream = File.OpenRead(filePath);
                return await RestoreFromStreamAsync(deviceId, stream, options, ct);
            }
            catch (Exception ex)
            {
                return OperationResult<RestoreResult>.Fail(ex);
            }
        }

        public async Task<OperationResult<RestoreResult>> RestoreFromStreamAsync(
            string deviceId,
            Stream stream,
            RestoreOptions options = null,
            CancellationToken ct = default)
        {
            options = options ?? new RestoreOptions();
            var result = new RestoreResult();
            var stopwatch = Stopwatch.StartNew();

            try
            {
                var adapter = _connectionManager.GetDevice(deviceId);
                var registryAdapter = ((IDeviceRegistry)_connectionManager).GetDevice(deviceId);
                if (adapter == null && registryAdapter == null)
                {
                    return OperationResult<RestoreResult>.Fail($"Device not found: {deviceId}");
                }

                using var reader = new StreamReader(stream);
                var json = await reader.ReadToEndAsync();
                var backupData = JsonConvert.DeserializeObject<Dictionary<string, object>>(json);

                _logger?.LogInformation("Restoring backup to device {DeviceId}", deviceId);

                // Restore users
                if ((options.DataToRestore & BackupType.Users) != 0 &&
                    backupData.ContainsKey("users") &&
                    adapter is ITimeAttendanceDevice taDevice)
                {
                    var users = JsonConvert.DeserializeObject<List<Core.Models.Person>>(
                        backupData["users"].ToString());

                    int restored = 0, skipped = 0;

                    foreach (var user in users)
                    {
                        ct.ThrowIfCancellationRequested();

                        if (options.SkipExistingUsers)
                        {
                            var existingResult = await taDevice.GetUserAsync(user.Id, ct);
                            if (existingResult.Success)
                            {
                                skipped++;
                                continue;
                            }
                        }

                        var addResult = await taDevice.AddUserAsync(user, ct);
                        if (addResult.Success)
                            restored++;
                        else
                            result.Warnings.Add($"Failed to restore user {user.Id}: {addResult.ErrorMessage}");
                    }

                    result.RestoredCounts["Users"] = restored;
                    result.SkippedCounts["Users"] = skipped;
                }
                else if ((options.DataToRestore & BackupType.Users) != 0 &&
                         backupData.ContainsKey("users") &&
                         registryAdapter != null)
                {
                    var users = JsonConvert.DeserializeObject<List<Core.Models.Person>>(
                        backupData["users"].ToString());
                    int restored = 0;
                    foreach (var user in users)
                    {
                        ct.ThrowIfCancellationRequested();
                        var addResult = await registryAdapter.ExecuteAsync(
                            AttendanceCapabilities.AttendanceUsers,
                            "add",
                            new Dictionary<string, object> { ["user"] = user },
                            ct);
                        if (addResult.Success) restored++;
                        else result.Warnings.Add($"Failed to restore user {user.Id}: {addResult.ErrorMessage}");
                    }
                    result.RestoredCounts["Users"] = restored;
                }

                stopwatch.Stop();
                result.Success = true;
                result.Duration = stopwatch.Elapsed;

                _logger?.LogInformation("Restore completed in {Duration}ms", result.Duration.TotalMilliseconds);

                return OperationResult<RestoreResult>.Ok(result);
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                result.Success = false;
                result.ErrorMessage = ex.Message;
                result.Duration = stopwatch.Elapsed;

                _logger?.LogError(ex, "Error restoring backup to device {DeviceId}", deviceId);

                return OperationResult<RestoreResult>.Fail(ex);
            }
        }

        public Task<OperationResult<IEnumerable<BackupInfo>>> ListBackupsAsync(
            string deviceId = null,
            CancellationToken ct = default)
        {
            var backups = _backups.Values.AsEnumerable();

            if (!string.IsNullOrEmpty(deviceId))
            {
                backups = backups.Where(b => b.DeviceId == deviceId);
            }

            return Task.FromResult(OperationResult<IEnumerable<BackupInfo>>.Ok(
                backups.OrderByDescending(b => b.CreatedAt).ToList()));
        }

        public Task<OperationResult<BackupInfo>> GetBackupInfoAsync(string backupId, CancellationToken ct = default)
        {
            if (_backups.TryGetValue(backupId, out var info))
            {
                return Task.FromResult(OperationResult<BackupInfo>.Ok(info));
            }

            return Task.FromResult(OperationResult<BackupInfo>.Fail($"Backup not found: {backupId}"));
        }

        public Task<OperationResult> DeleteBackupAsync(string backupId, CancellationToken ct = default)
        {
            if (_backups.TryRemove(backupId, out var info))
            {
                try
                {
                    if (File.Exists(info.FilePath))
                    {
                        File.Delete(info.FilePath);
                    }

                    var metaPath = info.FilePath + ".meta";
                    if (File.Exists(metaPath))
                    {
                        File.Delete(metaPath);
                    }

                    _logger?.LogInformation("Deleted backup {BackupId}", backupId);
                    return Task.FromResult(OperationResult.Ok());
                }
                catch (Exception ex)
                {
                    return Task.FromResult(OperationResult.Fail(ex));
                }
            }

            return Task.FromResult(OperationResult.Fail($"Backup not found: {backupId}"));
        }

        public Task<OperationResult<bool>> VerifyBackupAsync(string backupId, CancellationToken ct = default)
        {
            if (!_backups.TryGetValue(backupId, out var info))
            {
                return Task.FromResult(OperationResult<bool>.Fail($"Backup not found: {backupId}"));
            }

            if (!File.Exists(info.FilePath))
            {
                return Task.FromResult(OperationResult<bool>.Ok(false));
            }

            var currentChecksum = ComputeChecksum(info.FilePath);
            var isValid = currentChecksum == info.Checksum;

            return Task.FromResult(OperationResult<bool>.Ok(isValid));
        }

        public Task<OperationResult<Stream>> ExportBackupAsync(string backupId, CancellationToken ct = default)
        {
            if (!_backups.TryGetValue(backupId, out var info))
            {
                return Task.FromResult(OperationResult<Stream>.Fail($"Backup not found: {backupId}"));
            }

            if (!File.Exists(info.FilePath))
            {
                return Task.FromResult(OperationResult<Stream>.Fail("Backup file not found"));
            }

            var stream = File.OpenRead(info.FilePath);
            return Task.FromResult(OperationResult<Stream>.Ok(stream));
        }

        public async Task<OperationResult<RestoreResult>> CloneDeviceAsync(
            string sourceDeviceId,
            string targetDeviceId,
            BackupType dataTypes = BackupType.All,
            RestoreOptions options = null,
            CancellationToken ct = default)
        {
            // Create backup from source
            var backupResult = await CreateBackupAsync(sourceDeviceId, dataTypes, $"Clone to {targetDeviceId}", ct);
            if (!backupResult.Success)
            {
                return OperationResult<RestoreResult>.Fail(backupResult.ErrorMessage);
            }

            // Restore to target
            var restoreResult = await RestoreBackupAsync(targetDeviceId, backupResult.Data.Id, options, ct);

            // Optionally delete the temporary backup
            await DeleteBackupAsync(backupResult.Data.Id, ct);

            return restoreResult;
        }

        public void SetBackupDirectory(string path)
        {
            _backupDirectory = path;
            if (!Directory.Exists(_backupDirectory))
            {
                Directory.CreateDirectory(_backupDirectory);
            }
        }

        public void ConfigureRetention(int maxBackupsPerDevice, TimeSpan maxAge)
        {
            _maxBackupsPerDevice = maxBackupsPerDevice;
            _maxAge = maxAge;
        }

        private string ComputeChecksum(string filePath)
        {
            using var sha256 = SHA256.Create();
            using var stream = File.OpenRead(filePath);
            var hash = sha256.ComputeHash(stream);
            return Convert.ToBase64String(hash);
        }

        private Task SaveBackupMetadataAsync(BackupInfo info, CancellationToken ct)
        {
            var metaPath = info.FilePath + ".meta";
            var json = JsonConvert.SerializeObject(info, Formatting.Indented);
            File.WriteAllText(metaPath, json);
            return Task.CompletedTask;
        }

        private void LoadExistingBackups()
        {
            try
            {
                foreach (var metaFile in Directory.GetFiles(_backupDirectory, "*.meta"))
                {
                    var json = File.ReadAllText(metaFile);
                    var info = JsonConvert.DeserializeObject<BackupInfo>(json);
                    if (info != null && File.Exists(info.FilePath))
                    {
                        _backups[info.Id] = info;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading existing backups");
            }
        }

        private async Task EnforceRetentionAsync(string deviceId, CancellationToken ct)
        {
            var deviceBackups = _backups.Values
                .Where(b => b.DeviceId == deviceId)
                .OrderByDescending(b => b.CreatedAt)
                .ToList();

            // Remove old backups
            var cutoff = DateTime.UtcNow - _maxAge;
            var toDelete = deviceBackups.Where(b => b.CreatedAt < cutoff).ToList();

            // Also remove excess backups
            if (deviceBackups.Count > _maxBackupsPerDevice)
            {
                toDelete.AddRange(deviceBackups.Skip(_maxBackupsPerDevice));
            }

            foreach (var backup in toDelete.Distinct())
            {
                await DeleteBackupAsync(backup.Id, ct);
            }
        }
    }
}
