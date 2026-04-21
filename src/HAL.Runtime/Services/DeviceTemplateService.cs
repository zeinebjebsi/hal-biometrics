using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Interfaces;
using HAL.Core.Results;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for managing device configuration templates.
    /// </summary>
    public class DeviceTemplateService : IDeviceTemplateService
    {
        private readonly ConcurrentDictionary<string, DeviceTemplate> _templates;
        private readonly ConnectionManager _connectionManager;
        private readonly ILogger _logger;
        private readonly string _storagePath;

        public DeviceTemplateService(ConnectionManager connectionManager, string storagePath = null, ILogger<DeviceTemplateService> logger = null)
        {
            _templates = new ConcurrentDictionary<string, DeviceTemplate>();
            _connectionManager = connectionManager;
            _logger = logger;
            _storagePath = storagePath ?? Path.Combine(Path.GetTempPath(), "HAL", "Templates");

            if (!Directory.Exists(_storagePath))
            {
                Directory.CreateDirectory(_storagePath);
            }

            LoadTemplates();
        }

        public async Task<OperationResult<DeviceTemplate>> CreateTemplateAsync(
            DeviceTemplate template,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(template.Id))
            {
                template.Id = Guid.NewGuid().ToString();
            }

            template.CreatedAt = DateTime.UtcNow;

            _templates[template.Id] = template;
            await SaveTemplateAsync(template, ct);

            _logger?.LogInformation("Created template {TemplateId}: {Name}", template.Id, template.Name);

            return OperationResult<DeviceTemplate>.Ok(template);
        }

        public async Task<OperationResult<DeviceTemplate>> CreateFromDeviceAsync(
            string deviceId,
            string templateName,
            string description = null,
            CancellationToken ct = default)
        {
            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
            {
                return OperationResult<DeviceTemplate>.Fail($"Device not found: {deviceId}");
            }

            var template = new DeviceTemplate
            {
                Name = templateName,
                Description = description,
                VendorName = adapter.VendorName
            };

            // Extract door configuration
            if (adapter is IAccessControlDevice acDevice)
            {
                var doorsResult = await acDevice.GetDoorsAsync(ct);
                if (doorsResult.Success)
                {
                    template.Doors = doorsResult.Data.ToList();
                }

                var tzResult = await acDevice.GetTimeZonesAsync(ct);
                if (tzResult.Success)
                {
                    template.TimeZones = tzResult.Data.ToList();
                }
            }

            return await CreateTemplateAsync(template, ct);
        }

        public Task<OperationResult<DeviceTemplate>> GetTemplateAsync(
            string templateId,
            CancellationToken ct = default)
        {
            if (_templates.TryGetValue(templateId, out var template))
            {
                return Task.FromResult(OperationResult<DeviceTemplate>.Ok(template));
            }

            return Task.FromResult(OperationResult<DeviceTemplate>.Fail($"Template not found: {templateId}"));
        }

        public Task<OperationResult<IEnumerable<DeviceTemplate>>> GetTemplatesAsync(
            string vendorName = null,
            CancellationToken ct = default)
        {
            var templates = _templates.Values.AsEnumerable();

            if (!string.IsNullOrEmpty(vendorName))
            {
                templates = templates.Where(t => t.VendorName?.Equals(vendorName, StringComparison.OrdinalIgnoreCase) == true);
            }

            return Task.FromResult(OperationResult<IEnumerable<DeviceTemplate>>.Ok(
                templates.OrderByDescending(t => t.CreatedAt).ToList()));
        }

        public async Task<OperationResult> UpdateTemplateAsync(
            DeviceTemplate template,
            CancellationToken ct = default)
        {
            if (!_templates.ContainsKey(template.Id))
            {
                return OperationResult.Fail($"Template not found: {template.Id}");
            }

            template.ModifiedAt = DateTime.UtcNow;
            _templates[template.Id] = template;
            await SaveTemplateAsync(template, ct);

            _logger?.LogInformation("Updated template {TemplateId}", template.Id);

            return OperationResult.Ok();
        }

        public Task<OperationResult> DeleteTemplateAsync(
            string templateId,
            CancellationToken ct = default)
        {
            if (_templates.TryRemove(templateId, out _))
            {
                var filePath = Path.Combine(_storagePath, $"{templateId}.json");
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }

                _logger?.LogInformation("Deleted template {TemplateId}", templateId);
                return Task.FromResult(OperationResult.Ok());
            }

            return Task.FromResult(OperationResult.Fail($"Template not found: {templateId}"));
        }

        public async Task<OperationResult<TemplateApplyResult>> ApplyTemplateAsync(
            string templateId,
            string deviceId,
            bool overwriteExisting = false,
            CancellationToken ct = default)
        {
            if (!_templates.TryGetValue(templateId, out var template))
            {
                return OperationResult<TemplateApplyResult>.Fail($"Template not found: {templateId}");
            }

            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
            {
                return OperationResult<TemplateApplyResult>.Fail($"Device not found: {deviceId}");
            }

            var result = new TemplateApplyResult { Success = true };

            _logger?.LogInformation("Applying template {TemplateId} to device {DeviceId}", templateId, deviceId);

            // Apply door configuration
            if (template.Doors.Any() && adapter is IAccessControlDevice acDevice)
            {
                foreach (var door in template.Doors)
                {
                    ct.ThrowIfCancellationRequested();

                    var setResult = await acDevice.SetDoorConfigAsync(door, ct);
                    if (setResult.Success)
                    {
                        result.DoorsConfigured++;
                    }
                    else
                    {
                        result.Warnings.Add($"Failed to configure door {door.Id}: {setResult.ErrorMessage}");
                    }
                }
            }

            // Apply time zones
            if (template.TimeZones.Any() && adapter is IAccessControlDevice acDevice2)
            {
                foreach (var tz in template.TimeZones)
                {
                    ct.ThrowIfCancellationRequested();

                    var setResult = await acDevice2.SetTimeZoneAsync(tz, ct);
                    if (setResult.Success)
                    {
                        result.TimeZonesConfigured++;
                    }
                    else
                    {
                        result.Warnings.Add($"Failed to configure time zone {tz.Id}: {setResult.ErrorMessage}");
                    }
                }
            }

            // Apply access rules
            if (template.DefaultAccessRules.Any() && adapter is IAccessControlDevice acDevice3)
            {
                foreach (var rule in template.DefaultAccessRules)
                {
                    ct.ThrowIfCancellationRequested();

                    var setResult = await acDevice3.SetAccessRuleAsync(rule, ct);
                    if (setResult.Success)
                    {
                        result.AccessRulesConfigured++;
                    }
                    else
                    {
                        result.Warnings.Add($"Failed to configure access rule for {rule.UserId}: {setResult.ErrorMessage}");
                    }
                }
            }

            _logger?.LogInformation(
                "Template applied: {Doors} doors, {TimeZones} time zones, {AccessRules} access rules",
                result.DoorsConfigured, result.TimeZonesConfigured, result.AccessRulesConfigured);

            return OperationResult<TemplateApplyResult>.Ok(result);
        }

        public async Task<OperationResult<Dictionary<string, TemplateApplyResult>>> ApplyTemplateAsync(
            string templateId,
            IEnumerable<string> deviceIds,
            bool overwriteExisting = false,
            CancellationToken ct = default)
        {
            var results = new Dictionary<string, TemplateApplyResult>();

            foreach (var deviceId in deviceIds)
            {
                ct.ThrowIfCancellationRequested();

                var result = await ApplyTemplateAsync(templateId, deviceId, overwriteExisting, ct);
                results[deviceId] = result.Success
                    ? result.Data
                    : new TemplateApplyResult { Success = false, ErrorMessage = result.ErrorMessage };
            }

            return OperationResult<Dictionary<string, TemplateApplyResult>>.Ok(results);
        }

        public async Task<OperationResult<TemplateComparisonResult>> CompareWithDeviceAsync(
            string templateId,
            string deviceId,
            CancellationToken ct = default)
        {
            if (!_templates.TryGetValue(templateId, out var template))
            {
                return OperationResult<TemplateComparisonResult>.Fail($"Template not found: {templateId}");
            }

            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
            {
                return OperationResult<TemplateComparisonResult>.Fail($"Device not found: {deviceId}");
            }

            var result = new TemplateComparisonResult { IsMatch = true };

            if (adapter is IAccessControlDevice acDevice)
            {
                // Compare doors
                var doorsResult = await acDevice.GetDoorsAsync(ct);
                if (doorsResult.Success)
                {
                    var deviceDoors = doorsResult.Data.ToList();
                    var templateDoorIds = template.Doors.Select(d => d.Id).ToHashSet();
                    var deviceDoorIds = deviceDoors.Select(d => d.Id).ToHashSet();

                    var missingOnDevice = templateDoorIds.Except(deviceDoorIds);
                    var extraOnDevice = deviceDoorIds.Except(templateDoorIds);

                    foreach (var doorId in missingOnDevice)
                    {
                        result.MissingOnDevice.Add($"Door {doorId}");
                        result.IsMatch = false;
                    }

                    foreach (var doorId in extraOnDevice)
                    {
                        result.ExtraOnDevice.Add($"Door {doorId}");
                    }
                }

                // Compare time zones
                var tzResult = await acDevice.GetTimeZonesAsync(ct);
                if (tzResult.Success)
                {
                    var deviceTz = tzResult.Data.ToList();
                    var templateTzIds = template.TimeZones.Select(t => t.Id).ToHashSet();
                    var deviceTzIds = deviceTz.Select(t => t.Id).ToHashSet();

                    var missingOnDevice = templateTzIds.Except(deviceTzIds);
                    foreach (var tzId in missingOnDevice)
                    {
                        result.MissingOnDevice.Add($"TimeZone {tzId}");
                        result.IsMatch = false;
                    }
                }
            }

            return OperationResult<TemplateComparisonResult>.Ok(result);
        }

        public async Task<OperationResult<DeviceTemplate>> DuplicateTemplateAsync(
            string templateId,
            string newName,
            CancellationToken ct = default)
        {
            if (!_templates.TryGetValue(templateId, out var original))
            {
                return OperationResult<DeviceTemplate>.Fail($"Template not found: {templateId}");
            }

            var duplicate = JsonConvert.DeserializeObject<DeviceTemplate>(
                JsonConvert.SerializeObject(original));

            duplicate.Id = Guid.NewGuid().ToString();
            duplicate.Name = newName;
            duplicate.CreatedAt = DateTime.UtcNow;
            duplicate.ModifiedAt = null;

            return await CreateTemplateAsync(duplicate, ct);
        }

        public Task<OperationResult<string>> ExportTemplateAsync(
            string templateId,
            CancellationToken ct = default)
        {
            if (!_templates.TryGetValue(templateId, out var template))
            {
                return Task.FromResult(OperationResult<string>.Fail($"Template not found: {templateId}"));
            }

            var json = JsonConvert.SerializeObject(template, Formatting.Indented);
            return Task.FromResult(OperationResult<string>.Ok(json));
        }

        public async Task<OperationResult<DeviceTemplate>> ImportTemplateAsync(
            string json,
            CancellationToken ct = default)
        {
            try
            {
                var template = JsonConvert.DeserializeObject<DeviceTemplate>(json);
                template.Id = Guid.NewGuid().ToString(); // Generate new ID
                template.CreatedAt = DateTime.UtcNow;

                return await CreateTemplateAsync(template, ct);
            }
            catch (Exception ex)
            {
                return OperationResult<DeviceTemplate>.Fail($"Failed to import template: {ex.Message}");
            }
        }

        private Task SaveTemplateAsync(DeviceTemplate template, CancellationToken ct)
        {
            var filePath = Path.Combine(_storagePath, $"{template.Id}.json");
            var json = JsonConvert.SerializeObject(template, Formatting.Indented);
            File.WriteAllText(filePath, json);
            return Task.CompletedTask;
        }

        private void LoadTemplates()
        {
            try
            {
                foreach (var file in Directory.GetFiles(_storagePath, "*.json"))
                {
                    var json = File.ReadAllText(file);
                    var template = JsonConvert.DeserializeObject<DeviceTemplate>(json);
                    if (template != null)
                    {
                        _templates[template.Id] = template;
                    }
                }

                _logger?.LogInformation("Loaded {Count} templates", _templates.Count);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading templates");
            }
        }
    }
}
