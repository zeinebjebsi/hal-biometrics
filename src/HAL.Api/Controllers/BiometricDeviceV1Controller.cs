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
using Newtonsoft.Json;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// V1 API Compatibility Controller for Biometric Device operations
    /// Maps v1 endpoints to v2 implementation using shared IDeviceManager (Singleton)
    /// </summary>
    [Authorize]
    [RoutePrefix("api/v1/biometricDevice")]
    public class BiometricDeviceV1Controller : ApiController
    {
        private readonly IDeviceManager _deviceManager;

        public BiometricDeviceV1Controller(IDeviceManager deviceManager)
        {
            _deviceManager = deviceManager;
        }

        #region Device Connection (V1 Compatibility)

        /// <summary>
        /// V1: Connect to device
        /// POST /api/v1/biometricDevice/connect
        /// </summary>
        [HttpPost]
        [Route("connect")]
        public async Task<IHttpActionResult> Connect([FromBody] V1ConnectRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.IpAddress) || string.IsNullOrEmpty(request.VendorName))
            {
                return BadRequest("IpAddress and VendorName are required");
            }

            try
            {
                var result = await _deviceManager.ConnectAsync(
                    request.IpAddress,
                    request.Port,
                    request.VendorName,
                    request.Options);

                if (result.Success)
                {
                    return Ok(new V1ConnectResponse
                    {
                        Success = true,
                        DeviceId = result.Data?.DeviceId,
                        Message = "Device connected successfully"
                    });
                }

                return Ok(new V1ConnectResponse
                {
                    Success = false,
                    Message = result.ErrorMessage ?? "Unknown error"
                });
            }
            catch (Exception ex)
            {
                var root = ex;
                while (root.InnerException != null) root = root.InnerException;
                return Ok(new V1ConnectResponse
                {
                    Success = false,
                    Message = $"{root.GetType().Name}: {root.Message}"
                });
            }
        }

        /// <summary>
        /// V1: Get device info
        /// POST /api/v1/biometricDevice/info
        /// </summary>
        [HttpPost]
        [Route("info")]
        public async Task<IHttpActionResult> GetInfo([FromBody] V1DeviceRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.SerialNumber))
            {
                return BadRequest("SerialNumber is required");
            }

            var device = _deviceManager.GetDevice(request.SerialNumber);
            if (device == null)
            {
                return NotFound();
            }

            var infoResult = await device.GetInfoAsync();
            if (infoResult.Success)
            {
                return Ok(new V1DeviceInfoResponse
                {
                    Success = true,
                    SerialNumber = infoResult.Data.SerialNumber,
                    Model = infoResult.Data.Model,
                    Manufacturer = infoResult.Data.Manufacturer,
                    FirmwareVersion = infoResult.Data.FirmwareVersion,
                    UserCount = infoResult.Data.UserCount,
                    LogCount = infoResult.Data.LogCount
                });
            }

            return Ok(new V1DeviceInfoResponse { Success = false, Message = infoResult.ErrorMessage });
        }

        #endregion

        #region Card Management (V1 Compatibility)

        /// <summary>
        /// V1: Read card from device
        /// POST /api/v1/biometricDevice/readCard
        /// </summary>
        [HttpPost]
        [Route("readCard")]
        public async Task<IHttpActionResult> ReadCard([FromBody] V1DeviceRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.SerialNumber))
            {
                return BadRequest("SerialNumber is required");
            }

            var device = _deviceManager.GetDevice<IEnrollmentDevice>(request.SerialNumber);
            if (device == null)
            {
                return NotFound();
            }

            try
            {
                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var result = await device.ReadCardAsync(cts.Token);

                if (result.Success && !string.IsNullOrEmpty(result.Data))
                {
                    return Ok(new V1CardResponse
                    {
                        Success = true,
                        Id = 1,
                        CardNumber = result.Data,
                        CardType = "RFID",
                        Version = 1
                    });
                }

                // Card not read - return empty but valid response
                return Ok(new V1CardResponse
                {
                    Success = true,
                    Id = 0,
                    CardNumber = null,
                    CardType = "NONE",
                    Version = 1
                });
            }
            catch (OperationCanceledException)
            {
                return Ok(new V1CardResponse
                {
                    Success = true,
                    Id = 0,
                    CardNumber = null,
                    CardType = "NONE",
                    Version = 1
                });
            }
            catch (Exception ex)
            {
                return Ok(new V1CardResponse
                {
                    Success = false,
                    Id = 0,
                    CardNumber = null,
                    CardType = "ERROR",
                    Version = 1,
                    Message = ex.Message
                });
            }
        }

        /// <summary>
        /// V1: Add card to user
        /// POST /api/v1/biometricDevice/addCardToUser?userId={userId}
        /// </summary>
        [HttpPost]
        [Route("addCardToUser")]
        public async Task<IHttpActionResult> AddCardToUser([FromUri] string userId, [FromBody] V1AddCardRequest request)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("userId query parameter is required");
            }

            if (request == null || string.IsNullOrEmpty(request.SerialNumber))
            {
                return BadRequest("SerialNumber is required in body");
            }

            if (string.IsNullOrEmpty(request.CardNumber))
            {
                return BadRequest("CardNumber is required");
            }

            var device = _deviceManager.GetDevice<IEnrollmentDevice>(request.SerialNumber);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.SetCardNumberAsync(userId, request.CardNumber);

            if (result.Success)
            {
                return Ok(new V1OperationResponse
                {
                    Success = true,
                    Message = "Card added successfully"
                });
            }

            return Ok(new V1OperationResponse
            {
                Success = false,
                Message = result.ErrorMessage ?? "Failed to add card"
            });
        }

        /// <summary>
        /// V1: Remove card from user
        /// DELETE /api/v1/biometricDevice/removeCardFromUser?userId={userId}&cardNumber={cardNumber}
        /// </summary>
        [HttpDelete]
        [Route("removeCardFromUser")]
        public async Task<IHttpActionResult> RemoveCardFromUser(
            [FromUri] string userId, 
            [FromUri] string cardNumber, 
            [FromBody] V1DeviceRequest request)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("userId query parameter is required");
            }

            if (request == null || string.IsNullOrEmpty(request.SerialNumber))
            {
                return BadRequest("SerialNumber is required in body");
            }

            var device = _deviceManager.GetDevice<IEnrollmentDevice>(request.SerialNumber);
            if (device == null)
            {
                return NotFound();
            }

            var result = await device.DeleteCardAsync(userId);

            if (result.Success)
            {
                return Ok(new V1OperationResponse
                {
                    Success = true,
                    Message = "Card removed successfully"
                });
            }

            return Ok(new V1OperationResponse
            {
                Success = false,
                Message = result.ErrorMessage ?? "Failed to remove card"
            });
        }

        /// <summary>
        /// V1: Get user info (including cards)
        /// POST /api/v1/biometricDevice/user?userId={userId}
        /// </summary>
        [HttpPost]
        [Route("user")]
        public async Task<IHttpActionResult> GetUser([FromUri] string userId, [FromBody] V1DeviceRequest request)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return BadRequest("userId query parameter is required");
            }

            if (request == null || string.IsNullOrEmpty(request.SerialNumber))
            {
                return BadRequest("SerialNumber is required in body");
            }

            var enrollmentDevice = _deviceManager.GetDevice<IEnrollmentDevice>(request.SerialNumber);
            var attendanceDevice = _deviceManager.GetDevice<ITimeAttendanceDevice>(request.SerialNumber);
            
            if (enrollmentDevice == null || attendanceDevice == null)
            {
                return NotFound();
            }

            // Get user info
            var usersResult = await attendanceDevice.GetUsersAsync();
            if (!usersResult.Success)
            {
                return Ok(new V1UserResponse
                {
                    Success = false,
                    Message = usersResult.ErrorMessage
                });
            }

            var user = usersResult.Data?.FirstOrDefault(u => u.Id == userId);
            if (user == null)
            {
                return Ok(new V1UserResponse
                {
                    Success = false,
                    Message = "User not found"
                });
            }

            // Get card info
            var cardResult = await enrollmentDevice.GetCardNumberAsync(userId);
            var cards = new List<V1UserCard>();
            if (cardResult.Success && !string.IsNullOrEmpty(cardResult.Data))
            {
                cards.Add(new V1UserCard
                {
                    CardNumber = cardResult.Data,
                    CardType = "RFID"
                });
            }

            return Ok(new V1UserResponse
            {
                Success = true,
                UserId = user.Id,
                Name = user.Name,
                Cards = cards,
                Enabled = user.Enabled
            });
        }

        #endregion

        #region V1 Request/Response Models

        public class V1ConnectRequest
        {
            public string IpAddress { get; set; }
            public int Port { get; set; }
            public string VendorName { get; set; }
            
            [JsonProperty("options")]
            public Dictionary<string, object> Options { get; set; }
        }

        public class V1ConnectResponse
        {
            public bool Success { get; set; }
            public string DeviceId { get; set; }
            public string Message { get; set; }
        }

        public class V1DeviceRequest
        {
            [JsonProperty("serialNumber")]
            public string SerialNumber { get; set; }
        }

        public class V1DeviceInfoResponse
        {
            public bool Success { get; set; }
            public string Message { get; set; }
            public string SerialNumber { get; set; }
            public string Model { get; set; }
            public string Manufacturer { get; set; }
            public string FirmwareVersion { get; set; }
            public int UserCount { get; set; }
            public int LogCount { get; set; }
        }

        public class V1AddCardRequest : V1DeviceRequest
        {
            public string CardNumber { get; set; }
            public string CardType { get; set; }
            public string CustomIdentifier { get; set; }
        }

        public class V1CardResponse
        {
            public bool Success { get; set; }
            public string Message { get; set; }
            public int Id { get; set; }
            public string CardNumber { get; set; }
            public string CardType { get; set; }
            public int Version { get; set; }
        }

        public class V1OperationResponse
        {
            public bool Success { get; set; }
            public string Message { get; set; }
        }

        public class V1UserCard
        {
            public string CardNumber { get; set; }
            public string CardType { get; set; }
        }

        public class V1UserResponse
        {
            public bool Success { get; set; }
            public string Message { get; set; }
            public string UserId { get; set; }
            public string Name { get; set; }
            public List<V1UserCard> Cards { get; set; } = new List<V1UserCard>();
            public bool Enabled { get; set; }
        }

        #endregion
    }
}
