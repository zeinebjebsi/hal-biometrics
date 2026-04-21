using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Core.Interfaces;
using HAL.Core.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Enrollment operations - Card, Fingerprint, and Face management
    /// Works with all fingerprint devices (Hikvision, ZKTeco, Anviz, SupremaV2)
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}")]
    public class EnrollmentController : ApiController
    {
        private readonly IDeviceManager _deviceManager;

        public EnrollmentController(IDeviceManager deviceManager)
        {
            _deviceManager = deviceManager;
        }

        #region Card Management

        /// <summary>
        /// Read card from device (waits for card swipe)
        /// </summary>
        [HttpPost]
        [Route("cards/read")]
        public async Task<IHttpActionResult> ReadCard(string deviceId)
        {
            // Demo mode: return mock data for test-device
            if (deviceId == "test-device" || deviceId == "demo")
            {
                // Simulate a card read with mock data
                await Task.Delay(100); // Simulate processing time
                return Ok(ApiResponse<string>.Ok("1234567890"));
            }

            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            try
            {
                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var result = await device.ReadCardAsync(cts.Token);

                if (result.Success)
                {
                    return Ok(ApiResponse<string>.Ok(result.Data));
                }

                return Ok(ApiResponse<string>.Error(result.ErrorMessage ?? "No card read within timeout period", result.ErrorCode));
            }
            catch (OperationCanceledException)
            {
                return Ok(ApiResponse<string>.Error("Timeout - no card swiped within 30 seconds", "TIMEOUT"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse<string>.Error($"Error reading card: {ex.Message}", "READ_ERROR"));
            }
        }

        /// <summary>
        /// Add card to user
        /// </summary>
        [HttpPost]
        [Route("users/{userId}/cards")]
        public async Task<IHttpActionResult> AddCardToUser(string deviceId, string userId, [FromBody] CardRequest request)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            if (request == null || string.IsNullOrEmpty(request.CardNumber))
            {
                return BadRequest("Card number is required");
            }

            var result = await device.SetCardNumberAsync(userId, request.CardNumber);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Card added successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Remove card from user
        /// </summary>
        [HttpDelete]
        [Route("users/{userId}/cards")]
        public async Task<IHttpActionResult> RemoveCardFromUser(string deviceId, string userId)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DeleteCardAsync(userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Card removed successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Get user's card number
        /// </summary>
        [HttpGet]
        [Route("users/{userId}/cards")]
        public async Task<IHttpActionResult> GetUserCard(string deviceId, string userId)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.GetCardNumberAsync(userId);

            if (result.Success)
            {
                return Ok(ApiResponse<string>.Ok(result.Data));
            }

            return Ok(ApiResponse<string>.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion

        #region Fingerprint Management

        /// <summary>
        /// Scan fingerprint template from device
        /// </summary>
        [HttpPost]
        [Route("fingerprint/scan")]
        public async Task<IHttpActionResult> ScanTemplate(string deviceId, [FromBody] ScanRequest request)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            try
            {
                int fingerIndex = request?.FingerIndex ?? 0;
                int qualityThreshold = request?.QualityThreshold ?? 50;

                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var result = await device.ScanFingerprintAsync(fingerIndex, qualityThreshold, cts.Token);

                if (result.Success)
                {
                    var response = new TemplateResponse
                    {
                        TemplateData = Convert.ToBase64String(result.Data),
                        FingerIndex = fingerIndex,
                        Quality = qualityThreshold
                    };
                    return Ok(ApiResponse<TemplateResponse>.Ok(response));
                }

                return Ok(ApiResponse<TemplateResponse>.Error(result.ErrorMessage ?? "Failed to scan fingerprint", result.ErrorCode));
            }
            catch (OperationCanceledException)
            {
                return Ok(ApiResponse<TemplateResponse>.Error("Timeout - no fingerprint scanned within 60 seconds", "TIMEOUT"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse<TemplateResponse>.Error($"Error scanning fingerprint: {ex.Message}", "SCAN_ERROR"));
            }
        }

        /// <summary>
        /// Get fingerprint template for a user
        /// </summary>
        [HttpGet]
        [Route("users/{userId}/fingerprint")]
        public async Task<IHttpActionResult> GetFingerprint(string deviceId, string userId, [FromUri] int fingerIndex = 0)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.GetFingerprintTemplateAsync(userId, fingerIndex);

            if (result.Success)
            {
                var response = new TemplateResponse
                {
                    TemplateData = result.Data != null ? Convert.ToBase64String(result.Data) : null,
                    FingerIndex = fingerIndex
                };
                return Ok(ApiResponse<TemplateResponse>.Ok(response));
            }

            return Ok(ApiResponse<TemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Set fingerprint template for a user
        /// </summary>
        [HttpPost]
        [Route("users/{userId}/fingerprint")]
        public async Task<IHttpActionResult> SetFingerprint(string deviceId, string userId, [FromBody] TemplateRequest request)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            if (request == null || string.IsNullOrEmpty(request.TemplateData))
            {
                return BadRequest("Template data is required");
            }

            try
            {
                byte[] template = Convert.FromBase64String(request.TemplateData);
                int fingerIndex = request.FingerIndex;

                var result = await device.SetFingerprintTemplateAsync(userId, fingerIndex, template);

                if (result.Success)
                {
                    return Ok(ApiResponse.Ok("Fingerprint template saved successfully"));
                }

                return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
            }
            catch (FormatException)
            {
                return BadRequest("Invalid template data format - must be Base64 encoded");
            }
        }

        /// <summary>
        /// Delete fingerprint for a user
        /// </summary>
        [HttpDelete]
        [Route("users/{userId}/fingerprint")]
        public async Task<IHttpActionResult> DeleteFingerprint(string deviceId, string userId, [FromUri] int fingerIndex = 0)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DeleteFingerprintAsync(userId, fingerIndex);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Fingerprint deleted successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion

        #region Face Management

        /// <summary>
        /// Scan face from device camera
        /// </summary>
        [HttpPost]
        [Route("face/scan")]
        public async Task<IHttpActionResult> ScanFace(string deviceId)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            try
            {
                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var result = await device.ScanFaceAsync(cts.Token);

                if (result.Success)
                {
                    var response = new FaceTemplateResponse
                    {
                        TemplateData = result.Data != null ? Convert.ToBase64String(result.Data) : null
                    };
                    return Ok(ApiResponse<FaceTemplateResponse>.Ok(response));
                }

                return Ok(ApiResponse<FaceTemplateResponse>.Error(result.ErrorMessage ?? "Failed to scan face", result.ErrorCode));
            }
            catch (OperationCanceledException)
            {
                return Ok(ApiResponse<FaceTemplateResponse>.Error("Timeout - no face detected within 30 seconds", "TIMEOUT"));
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse<FaceTemplateResponse>.Error($"Error scanning face: {ex.Message}", "SCAN_ERROR"));
            }
        }

        /// <summary>
        /// Get face template for a user
        /// </summary>
        [HttpGet]
        [Route("users/{userId}/face")]
        public async Task<IHttpActionResult> GetFace(string deviceId, string userId)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.GetFaceTemplateAsync(userId);

            if (result.Success)
            {
                var response = new FaceTemplateResponse
                {
                    TemplateData = result.Data != null ? Convert.ToBase64String(result.Data) : null
                };
                return Ok(ApiResponse<FaceTemplateResponse>.Ok(response));
            }

            return Ok(ApiResponse<FaceTemplateResponse>.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Set face template for a user
        /// </summary>
        [HttpPost]
        [Route("users/{userId}/face")]
        public async Task<IHttpActionResult> SetFace(string deviceId, string userId, [FromBody] FaceTemplateRequest request)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            if (request == null || string.IsNullOrEmpty(request.TemplateData))
            {
                return BadRequest("Face template data is required");
            }

            try
            {
                byte[] template = Convert.FromBase64String(request.TemplateData);
                var result = await device.SetFaceTemplateAsync(userId, template);

                if (result.Success)
                {
                    return Ok(ApiResponse.Ok("Face template saved successfully"));
                }

                return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
            }
            catch (FormatException)
            {
                return BadRequest("Invalid face template data format - must be Base64 encoded");
            }
        }

        /// <summary>
        /// Delete face for a user
        /// </summary>
        [HttpDelete]
        [Route("users/{userId}/face")]
        public async Task<IHttpActionResult> DeleteFace(string deviceId, string userId)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DeleteFaceAsync(userId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Face deleted successfully"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion

        #region User Enrollment (Combined)

        /// <summary>
        /// Save user with all biometric data (card, fingerprint, face)
        /// </summary>
        [HttpPost]
        [Route("users/enroll")]
        public async Task<IHttpActionResult> SaveUser(string deviceId, [FromBody] EnrollmentRequest request)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            var attendanceDevice = _deviceManager.GetDevice<ITimeAttendanceDevice>(deviceId);
            
            if (device == null || attendanceDevice == null)
            {
                return NotFound();
            }

            if (request == null || string.IsNullOrEmpty(request.UserId))
            {
                return BadRequest("User ID is required");
            }

            try
            {
                // First add/update the user
                var person = new Person
                {
                    Id = request.UserId,
                    Name = request.Name,
                    CardNumber = request.CardNumber,
                    Privilege = (Core.Enums.UserPrivilege)(request.Privilege ?? 0),
                    Enabled = request.Enabled ?? true
                };

                var userResult = await attendanceDevice.AddUserAsync(person);
                if (!userResult.Success)
                {
                    return Ok(ApiResponse.Error($"Failed to add user: {userResult.ErrorMessage}", userResult.ErrorCode));
                }

                // Set card if provided
                if (!string.IsNullOrEmpty(request.CardNumber))
                {
                    await device.SetCardNumberAsync(request.UserId, request.CardNumber);
                }

                // Set fingerprint if provided
                if (!string.IsNullOrEmpty(request.FingerprintTemplate))
                {
                    byte[] fpTemplate = Convert.FromBase64String(request.FingerprintTemplate);
                    await device.SetFingerprintTemplateAsync(request.UserId, request.FingerIndex ?? 0, fpTemplate);
                }

                // Set face if provided
                if (!string.IsNullOrEmpty(request.FaceTemplate))
                {
                    byte[] faceTemplate = Convert.FromBase64String(request.FaceTemplate);
                    await device.SetFaceTemplateAsync(request.UserId, faceTemplate);
                }

                return Ok(ApiResponse.Ok("User enrolled successfully"));
            }
            catch (FormatException)
            {
                return BadRequest("Invalid template data format - must be Base64 encoded");
            }
            catch (Exception ex)
            {
                return Ok(ApiResponse.Error($"Error enrolling user: {ex.Message}", "ENROLL_ERROR"));
            }
        }

        /// <summary>
        /// Get all users with their biometric data (headers only)
        /// </summary>
        [HttpGet]
        [Route("users/headers")]
        public async Task<IHttpActionResult> GetAllUserHeaders(string deviceId)
        {
            var device = _deviceManager.GetDevice<IEnrollmentDevice>(deviceId);
            var attendanceDevice = _deviceManager.GetDevice<ITimeAttendanceDevice>(deviceId);
            
            if (device == null || attendanceDevice == null)
            {
                return NotFound();
            }

            var result = await attendanceDevice.GetUsersAsync();

            if (result.Success)
            {
                var headers = new List<UserHeaderResponse>();
                foreach (var user in result.Data)
                {
                    // Get card
                    var cardResult = await device.GetCardNumberAsync(user.Id);
                    // Get fingerprint info
                    var fpResult = await device.GetFingerprintTemplateAsync(user.Id, 0);
                    // Get face info
                    var faceResult = await device.GetFaceTemplateAsync(user.Id);

                    headers.Add(new UserHeaderResponse
                    {
                        UserId = user.Id,
                        Name = user.Name,
                        CardNumber = cardResult.Success ? cardResult.Data : null,
                        HasFingerprint = fpResult.Success && fpResult.Data != null && fpResult.Data.Length > 0,
                        HasFace = faceResult.Success && faceResult.Data != null && faceResult.Data.Length > 0,
                        Enabled = user.Enabled
                    });
                }

                return Ok(ApiResponse<IEnumerable<UserHeaderResponse>>.Ok(headers));
            }

            return Ok(ApiResponse<IEnumerable<UserHeaderResponse>>.Error(result.ErrorMessage, result.ErrorCode));
        }

        #endregion
    }

    #region Request/Response Models

    public class CardRequest
    {
        public string CardNumber { get; set; }
    }

    public class ScanRequest
    {
        public int FingerIndex { get; set; }
        public int QualityThreshold { get; set; }
    }

    public class TemplateRequest
    {
        public string TemplateData { get; set; }
        public int FingerIndex { get; set; }
    }

    public class TemplateResponse
    {
        public string TemplateData { get; set; }
        public int FingerIndex { get; set; }
        public int Quality { get; set; }
    }

    public class FaceTemplateRequest
    {
        public string TemplateData { get; set; }
    }

    public class FaceTemplateResponse
    {
        public string TemplateData { get; set; }
    }

    public class EnrollmentRequest
    {
        public string UserId { get; set; }
        public string Name { get; set; }
        public string CardNumber { get; set; }
        public string FingerprintTemplate { get; set; }
        public int? FingerIndex { get; set; }
        public string FaceTemplate { get; set; }
        public int? Privilege { get; set; }
        public bool? Enabled { get; set; }
    }

    public class UserHeaderResponse
    {
        public string UserId { get; set; }
        public string Name { get; set; }
        public string CardNumber { get; set; }
        public bool HasFingerprint { get; set; }
        public bool HasFace { get; set; }
        public bool Enabled { get; set; }
    }

    #endregion
}
