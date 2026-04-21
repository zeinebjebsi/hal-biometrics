using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Device template operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/templates")]
    public class TemplatesController : ApiController
    {
        private readonly IDeviceTemplateService _templateService;

        public TemplatesController(IDeviceTemplateService templateService)
        {
            _templateService = templateService;
        }

        /// <summary>
        /// Get all templates
        /// </summary>
        [HttpGet]
        [Route("")]
        public async Task<IHttpActionResult> GetAll([FromUri] string vendorName = null)
        {
            var result = await _templateService.GetTemplatesAsync(vendorName);

            if (result.Success)
            {
                var responses = result.Data.Select(MapToResponse).ToList();
                return Ok(ApiResponse<IEnumerable<DeviceTemplateResponse>>.Ok(responses));
            }

            return Ok(ApiResponse<IEnumerable<DeviceTemplateResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get a specific template
        /// </summary>
        [HttpGet]
        [Route("{templateId}")]
        public async Task<IHttpActionResult> Get(string templateId)
        {
            var result = await _templateService.GetTemplateAsync(templateId);

            if (result.Success)
            {
                return Ok(ApiResponse<DeviceTemplateResponse>.Ok(MapToResponse(result.Data)));
            }

            return Ok(ApiResponse<DeviceTemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Create a template from a device
        /// </summary>
        [HttpPost]
        [Route("create-from-device/{deviceId}")]
        public async Task<IHttpActionResult> CreateFromDevice(string deviceId, [FromUri] string name, [FromUri] string description = null)
        {
            if (string.IsNullOrEmpty(name))
            {
                return BadRequest("Template name is required");
            }

            var result = await _templateService.CreateFromDeviceAsync(deviceId, name, description);

            if (result.Success)
            {
                return Ok(ApiResponse<DeviceTemplateResponse>.Ok(MapToResponse(result.Data), "Template created from device"));
            }

            return Ok(ApiResponse<DeviceTemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Create a template manually
        /// </summary>
        [HttpPost]
        [Route("")]
        public async Task<IHttpActionResult> Create([FromBody] DeviceTemplateRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.Name))
            {
                return BadRequest("Template name is required");
            }

            var template = new DeviceTemplate
            {
                Name = request.Name,
                Description = request.Description,
                VendorName = request.VendorName,
                Settings = request.Settings ?? new Dictionary<string, object>()
            };

            var result = await _templateService.CreateTemplateAsync(template);

            if (result.Success)
            {
                return Ok(ApiResponse<DeviceTemplateResponse>.Ok(MapToResponse(result.Data), "Template created"));
            }

            return Ok(ApiResponse<DeviceTemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Apply a template to a device
        /// </summary>
        [HttpPost]
        [Route("{templateId}/apply/{deviceId}")]
        public async Task<IHttpActionResult> ApplyToDevice(string templateId, string deviceId, [FromUri] bool overwrite = false)
        {
            var result = await _templateService.ApplyTemplateAsync(templateId, deviceId, overwrite);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(new
                {
                    result.Data.Success,
                    result.Data.DoorsConfigured,
                    result.Data.TimeZonesConfigured,
                    result.Data.AccessRulesConfigured,
                    result.Data.SettingsApplied,
                    result.Data.Warnings,
                    result.Data.Skipped
                }, "Template applied to device"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Apply a template to multiple devices
        /// </summary>
        [HttpPost]
        [Route("{templateId}/apply")]
        public async Task<IHttpActionResult> ApplyToDevices(string templateId, [FromBody] List<string> deviceIds, [FromUri] bool overwrite = false)
        {
            if (deviceIds == null || !deviceIds.Any())
            {
                return BadRequest("DeviceIds are required");
            }

            var result = await _templateService.ApplyTemplateAsync(templateId, deviceIds, overwrite);

            if (result.Success)
            {
                return Ok(ApiResponse<object>.Ok(result.Data, "Template applied to devices"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Update a template
        /// </summary>
        [HttpPut]
        [Route("{templateId}")]
        public async Task<IHttpActionResult> Update(string templateId, [FromBody] DeviceTemplateRequest request)
        {
            if (request == null)
            {
                return BadRequest("Request body is required");
            }

            var template = new DeviceTemplate
            {
                Id = templateId,
                Name = request.Name,
                Description = request.Description,
                VendorName = request.VendorName,
                Settings = request.Settings ?? new Dictionary<string, object>()
            };

            var result = await _templateService.UpdateTemplateAsync(template);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Template updated"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Delete a template
        /// </summary>
        [HttpDelete]
        [Route("{templateId}")]
        public async Task<IHttpActionResult> Delete(string templateId)
        {
            var result = await _templateService.DeleteTemplateAsync(templateId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Template deleted"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Duplicate a template
        /// </summary>
        [HttpPost]
        [Route("{templateId}/duplicate")]
        public async Task<IHttpActionResult> Duplicate(string templateId, [FromUri] string newName)
        {
            if (string.IsNullOrEmpty(newName))
            {
                return BadRequest("newName is required");
            }

            var result = await _templateService.DuplicateTemplateAsync(templateId, newName);

            if (result.Success)
            {
                return Ok(ApiResponse<DeviceTemplateResponse>.Ok(MapToResponse(result.Data), "Template duplicated"));
            }

            return Ok(ApiResponse<DeviceTemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Compare a template with a device
        /// </summary>
        [HttpGet]
        [Route("{templateId}/compare/{deviceId}")]
        public async Task<IHttpActionResult> Compare(string templateId, string deviceId)
        {
            var result = await _templateService.CompareWithDeviceAsync(templateId, deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse<TemplateComparisonResult>.Ok(result.Data));
            }

            return Ok(ApiResponse<TemplateComparisonResult>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Export a template to JSON
        /// </summary>
        [HttpGet]
        [Route("{templateId}/export")]
        public async Task<IHttpActionResult> Export(string templateId)
        {
            var result = await _templateService.ExportTemplateAsync(templateId);

            if (result.Success)
            {
                return Ok(ApiResponse<string>.Ok(result.Data, "Template exported"));
            }

            return Ok(ApiResponse<string>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Import a template from JSON
        /// </summary>
        [HttpPost]
        [Route("import")]
        public async Task<IHttpActionResult> Import([FromBody] string templateJson)
        {
            if (string.IsNullOrEmpty(templateJson))
            {
                return BadRequest("Template JSON is required");
            }

            var result = await _templateService.ImportTemplateAsync(templateJson);

            if (result.Success)
            {
                return Ok(ApiResponse<DeviceTemplateResponse>.Ok(MapToResponse(result.Data), "Template imported"));
            }

            return Ok(ApiResponse<DeviceTemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        private DeviceTemplateResponse MapToResponse(DeviceTemplate template)
        {
            return new DeviceTemplateResponse
            {
                TemplateId = template.Id,
                Name = template.Name,
                Description = template.Description,
                VendorName = template.VendorName,
                CreatedAt = template.CreatedAt,
                ModifiedAt = template.ModifiedAt
            };
        }
    }
}
