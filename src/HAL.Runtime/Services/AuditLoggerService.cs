using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for audit logging of device operations.
    /// </summary>
    public class AuditLoggerService : IAuditLogger
    {
        // Use a sorted list protected by a lock so we can remove entries (purge) and load from disk.
        private readonly List<AuditEntry> _entries;
        private readonly object _entriesLock = new object();
        private readonly ILogger _logger;
        private readonly string _storagePath;
        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);

        public AuditLoggerService(string storagePath = null, ILogger<AuditLoggerService> logger = null)
        {
            _entries = new List<AuditEntry>();
            _logger = logger;
            _storagePath = storagePath ?? Path.Combine(Path.GetTempPath(), "HAL", "Audit");

            if (!Directory.Exists(_storagePath))
            {
                Directory.CreateDirectory(_storagePath);
            }

            LoadPersistedEntries();
        }

        /// <summary>
        /// Load all previously persisted entries from disk so history survives restarts.
        /// </summary>
        private void LoadPersistedEntries()
        {
            try
            {
                var files = Directory.GetFiles(_storagePath, "audit_*.jsonl")
                    .OrderBy(f => f)
                    .ToList();

                foreach (var file in files)
                {
                    foreach (var line in File.ReadLines(file))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        try
                        {
                            var entry = JsonConvert.DeserializeObject<AuditEntry>(line);
                            if (entry != null) _entries.Add(entry);
                        }
                        catch { /* skip malformed lines */ }
                    }
                }

                _logger?.LogInformation("[Audit] Loaded {Count} persisted entries from disk.", _entries.Count);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[Audit] Failed to load persisted entries.");
            }
        }

        public async Task LogAsync(AuditEntry entry, CancellationToken ct = default)
        {
            lock (_entriesLock) { _entries.Add(entry); }

            _logger?.LogInformation(
                "[AUDIT] {Operation} on {DeviceId} - {Success}: {Description}",
                entry.OperationType,
                entry.DeviceId,
                entry.Success ? "Success" : "Failed",
                entry.Description ?? entry.ErrorMessage);

            // Persist to file
            await PersistEntryAsync(entry, ct);
        }

        public async Task<OperationResult<T>> LogOperationAsync<T>(
            string deviceId,
            AuditOperationType operationType,
            Func<Task<OperationResult<T>>> operation,
            string description = null,
            string operatorId = null,
            CancellationToken ct = default)
        {
            var entry = new AuditEntry
            {
                DeviceId = deviceId,
                OperationType = operationType,
                OperatorId = operatorId,
                Description = description
            };

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var result = await operation();
                stopwatch.Stop();

                entry.Success = result.Success;
                entry.ErrorMessage = result.ErrorMessage;
                entry.Duration = stopwatch.Elapsed;

                await LogAsync(entry, ct);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                entry.Success = false;
                entry.ErrorMessage = ex.Message;
                entry.Duration = stopwatch.Elapsed;

                await LogAsync(entry, ct);

                throw;
            }
        }

        public async Task<OperationResult> LogOperationAsync(
            string deviceId,
            AuditOperationType operationType,
            Func<Task<OperationResult>> operation,
            string description = null,
            string operatorId = null,
            CancellationToken ct = default)
        {
            var entry = new AuditEntry
            {
                DeviceId = deviceId,
                OperationType = operationType,
                OperatorId = operatorId,
                Description = description
            };

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var result = await operation();
                stopwatch.Stop();

                entry.Success = result.Success;
                entry.ErrorMessage = result.ErrorMessage;
                entry.Duration = stopwatch.Elapsed;

                await LogAsync(entry, ct);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                entry.Success = false;
                entry.ErrorMessage = ex.Message;
                entry.Duration = stopwatch.Elapsed;

                await LogAsync(entry, ct);

                throw;
            }
        }

        public Task<OperationResult<IEnumerable<AuditEntry>>> QueryAsync(AuditQuery query, CancellationToken ct = default)
        {
            try
            {
                List<AuditEntry> snapshot;
                lock (_entriesLock) { snapshot = _entries.ToList(); }
                var results = snapshot.AsEnumerable();

                if (query.From.HasValue)
                    results = results.Where(e => e.Timestamp >= query.From.Value);

                if (query.To.HasValue)
                    results = results.Where(e => e.Timestamp <= query.To.Value);

                if (!string.IsNullOrEmpty(query.DeviceId))
                    results = results.Where(e => e.DeviceId == query.DeviceId);

                if (query.OperationType.HasValue)
                    results = results.Where(e => e.OperationType == query.OperationType.Value);

                if (query.MinSeverity.HasValue)
                    results = results.Where(e => e.Severity >= query.MinSeverity.Value);

                if (!string.IsNullOrEmpty(query.UserId))
                    results = results.Where(e => e.UserId == query.UserId);

                if (!string.IsNullOrEmpty(query.OperatorId))
                    results = results.Where(e => e.OperatorId == query.OperatorId);

                if (query.SuccessOnly.HasValue)
                    results = results.Where(e => e.Success == query.SuccessOnly.Value);

                results = results
                    .OrderByDescending(e => e.Timestamp)
                    .Skip(query.Skip)
                    .Take(query.Take);

                return Task.FromResult(OperationResult<IEnumerable<AuditEntry>>.Ok(results.ToList()));
            }
            catch (Exception ex)
            {
                return Task.FromResult(OperationResult<IEnumerable<AuditEntry>>.Fail(ex));
            }
        }

        public Task<OperationResult<IEnumerable<AuditEntry>>> GetByDeviceAsync(
            string deviceId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default)
        {
            return QueryAsync(new AuditQuery
            {
                DeviceId = deviceId,
                From = from,
                To = to
            }, ct);
        }

        public Task<OperationResult<int>> CountAsync(AuditQuery query, CancellationToken ct = default)
        {
            try
            {
                List<AuditEntry> snapshot;
                lock (_entriesLock) { snapshot = _entries.ToList(); }
                var results = snapshot.AsEnumerable();

                if (query.From.HasValue)
                    results = results.Where(e => e.Timestamp >= query.From.Value);

                if (query.To.HasValue)
                    results = results.Where(e => e.Timestamp <= query.To.Value);

                if (!string.IsNullOrEmpty(query.DeviceId))
                    results = results.Where(e => e.DeviceId == query.DeviceId);

                if (query.OperationType.HasValue)
                    results = results.Where(e => e.OperationType == query.OperationType.Value);

                return Task.FromResult(OperationResult<int>.Ok(results.Count()));
            }
            catch (Exception ex)
            {
                return Task.FromResult(OperationResult<int>.Fail(ex));
            }
        }

        public async Task<OperationResult<string>> ExportAsync(
            AuditQuery query,
            string format = "json",
            CancellationToken ct = default)
        {
            try
            {
                var result = await QueryAsync(query, ct);
                if (!result.Success)
                {
                    return OperationResult<string>.Fail(result.ErrorMessage);
                }

                var fileName = $"audit_export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.{format}";
                var filePath = Path.Combine(_storagePath, fileName);

                var json = JsonConvert.SerializeObject(result.Data, Formatting.Indented);
                File.WriteAllText(filePath, json);

                return OperationResult<string>.Ok(filePath);
            }
            catch (Exception ex)
            {
                return OperationResult<string>.Fail(ex);
            }
        }

        public Task<OperationResult<int>> PurgeAsync(DateTime olderThan, CancellationToken ct = default)
        {
            try
            {
                int removed;
                lock (_entriesLock)
                {
                    removed = _entries.RemoveAll(e => e.Timestamp < olderThan);
                }

                // Also delete persisted log files older than olderThan
                foreach (var file in Directory.GetFiles(_storagePath, "audit_*.jsonl"))
                {
                    try
                    {
                        // File names are audit_yyyyMMdd.jsonl — parse the date from the name
                        var name = Path.GetFileNameWithoutExtension(file); // audit_20250101
                        var datePart = name.Substring("audit_".Length);    // 20250101
                        if (DateTime.TryParseExact(datePart, "yyyyMMdd",
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.None, out var fileDate))
                        {
                            if (fileDate < olderThan.Date)
                                File.Delete(file);
                        }
                    }
                    catch { /* skip undeletable files */ }
                }

                _logger?.LogInformation("Purged {Count} audit entries older than {Date}", removed, olderThan);
                return Task.FromResult(OperationResult<int>.Ok(removed));
            }
            catch (Exception ex)
            {
                return Task.FromResult(OperationResult<int>.Fail(ex));
            }
        }

        private async Task PersistEntryAsync(AuditEntry entry, CancellationToken ct)
        {
            await _writeLock.WaitAsync(ct);
            try
            {
                var fileName = $"audit_{DateTime.UtcNow:yyyyMMdd}.jsonl";
                var filePath = Path.Combine(_storagePath, fileName);

                var json = JsonConvert.SerializeObject(entry);
                File.AppendAllText(filePath, json + Environment.NewLine);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to persist audit entry");
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }
}
