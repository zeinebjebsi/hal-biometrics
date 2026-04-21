using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Device configuration template.
    /// </summary>
    public class DeviceTemplate
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; }
        public string Description { get; set; }
        public string VendorName { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ModifiedAt { get; set; }

        /// <summary>
        /// Door configurations.
        /// </summary>
        public List<Door> Doors { get; set; } = new List<Door>();

        /// <summary>
        /// Access time zone configurations.
        /// </summary>
        public List<AccessTimeZone> TimeZones { get; set; } = new List<AccessTimeZone>();

        /// <summary>
        /// Default access rules to apply.
        /// </summary>
        public List<AccessRule> DefaultAccessRules { get; set; } = new List<AccessRule>();

        /// <summary>
        /// Device settings (key-value pairs).
        /// </summary>
        public Dictionary<string, object> Settings { get; set; } = new Dictionary<string, object>();

        /// <summary>
        /// Communication settings.
        /// </summary>
        public CommunicationSettings CommunicationSettings { get; set; }

        /// <summary>
        /// Tags for categorization.
        /// </summary>
        public List<string> Tags { get; set; } = new List<string>();
    }

    /// <summary>
    /// Communication settings for a device.
    /// </summary>
    public class CommunicationSettings
    {
        public int? Port { get; set; }
        public int? Timeout { get; set; }
        public bool? UseSsl { get; set; }
        public string Protocol { get; set; }
    }

    /// <summary>
    /// Result of applying a template.
    /// </summary>
    public class TemplateApplyResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public int DoorsConfigured { get; set; }
        public int TimeZonesConfigured { get; set; }
        public int AccessRulesConfigured { get; set; }
        public int SettingsApplied { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
        public List<string> Skipped { get; set; } = new List<string>();
    }

    /// <summary>
    /// Service for managing device configuration templates.
    /// </summary>
    public interface IDeviceTemplateService
    {
        /// <summary>
        /// Create a new template.
        /// </summary>
        Task<OperationResult<DeviceTemplate>> CreateTemplateAsync(
            DeviceTemplate template,
            CancellationToken ct = default);

        /// <summary>
        /// Create a template from an existing device's configuration.
        /// </summary>
        Task<OperationResult<DeviceTemplate>> CreateFromDeviceAsync(
            string deviceId,
            string templateName,
            string description = null,
            CancellationToken ct = default);

        /// <summary>
        /// Get a template by ID.
        /// </summary>
        Task<OperationResult<DeviceTemplate>> GetTemplateAsync(
            string templateId,
            CancellationToken ct = default);

        /// <summary>
        /// Get all templates.
        /// </summary>
        Task<OperationResult<IEnumerable<DeviceTemplate>>> GetTemplatesAsync(
            string vendorName = null,
            CancellationToken ct = default);

        /// <summary>
        /// Update a template.
        /// </summary>
        Task<OperationResult> UpdateTemplateAsync(
            DeviceTemplate template,
            CancellationToken ct = default);

        /// <summary>
        /// Delete a template.
        /// </summary>
        Task<OperationResult> DeleteTemplateAsync(
            string templateId,
            CancellationToken ct = default);

        /// <summary>
        /// Apply a template to a device.
        /// </summary>
        Task<OperationResult<TemplateApplyResult>> ApplyTemplateAsync(
            string templateId,
            string deviceId,
            bool overwriteExisting = false,
            CancellationToken ct = default);

        /// <summary>
        /// Apply a template to multiple devices.
        /// </summary>
        Task<OperationResult<Dictionary<string, TemplateApplyResult>>> ApplyTemplateAsync(
            string templateId,
            IEnumerable<string> deviceIds,
            bool overwriteExisting = false,
            CancellationToken ct = default);

        /// <summary>
        /// Compare a device's configuration with a template.
        /// </summary>
        Task<OperationResult<TemplateComparisonResult>> CompareWithDeviceAsync(
            string templateId,
            string deviceId,
            CancellationToken ct = default);

        /// <summary>
        /// Duplicate a template.
        /// </summary>
        Task<OperationResult<DeviceTemplate>> DuplicateTemplateAsync(
            string templateId,
            string newName,
            CancellationToken ct = default);

        /// <summary>
        /// Export a template to JSON.
        /// </summary>
        Task<OperationResult<string>> ExportTemplateAsync(
            string templateId,
            CancellationToken ct = default);

        /// <summary>
        /// Import a template from JSON.
        /// </summary>
        Task<OperationResult<DeviceTemplate>> ImportTemplateAsync(
            string json,
            CancellationToken ct = default);
    }

    /// <summary>
    /// Result of comparing a template with a device.
    /// </summary>
    public class TemplateComparisonResult
    {
        public bool IsMatch { get; set; }
        public List<string> Differences { get; set; } = new List<string>();
        public List<string> MissingOnDevice { get; set; } = new List<string>();
        public List<string> ExtraOnDevice { get; set; } = new List<string>();
    }
}
