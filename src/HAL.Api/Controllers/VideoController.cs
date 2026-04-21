using System;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Video streaming operations for Hikvision devices
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}/video")]
    public class VideoController : ApiController
    {
        private readonly IDeviceManager _deviceManager;

        public VideoController(IDeviceManager deviceManager = null)
        {
            _deviceManager = deviceManager;
        }

        /// <summary>
        /// Start live video stream
        /// </summary>
        [HttpPost]
        [Route("live/start")]
        public async Task<IHttpActionResult> StartLiveStream(string deviceId, [FromUri] int channel = 1)
        {
            var device = _deviceManager.GetDevice(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            // Check if device supports video
            var capabilities = device.Capabilities;
            if (capabilities == null || !capabilities.SupportsVideo)
            {
                return Ok(ApiResponse.Error("Device does not support video streaming"));
            }

            // For now, return the RTSP URL
            var rtspUrl = $"rtsp://{device.IpAddress}:{device.Port}/Streaming/Channels/{channel}01";
            
            return Ok(ApiResponse<object>.Ok(new 
            { 
                streamUrl = rtspUrl,
                channel = channel,
                protocol = "RTSP",
                message = "Use the RTSP URL with a compatible player (VLC, etc.)"
            }, "Live stream URL generated"));
        }

        /// <summary>
        /// Get live stream URL
        /// </summary>
        [HttpGet]
        [Route("live/url")]
        public IHttpActionResult GetLiveStreamUrl(string deviceId, [FromUri] int channel = 1)
        {
            var device = _deviceManager.GetDevice(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var rtspUrl = $"rtsp://{device.IpAddress}:{device.Port}/Streaming/Channels/{channel}01";
            
            return Ok(ApiResponse<object>.Ok(new 
            { 
                rtspUrl = rtspUrl,
                httpUrl = $"http://{device.IpAddress}:{device.Port}/ISAPI/Streaming/channels/{channel}01/picture",
                channel = channel
            }));
        }

        /// <summary>
        /// Get snapshot from camera
        /// </summary>
        [HttpGet]
        [Route("snapshot")]
        public IHttpActionResult GetSnapshot(string deviceId, [FromUri] int channel = 1)
        {
            var device = _deviceManager.GetDevice(deviceId);
            if (device == null)
            {
                return NotFound();
            }

            var snapshotUrl = $"http://{device.IpAddress}:{device.Port}/ISAPI/Streaming/channels/{channel}01/picture";
            
            return Ok(ApiResponse<object>.Ok(new 
            { 
                snapshotUrl = snapshotUrl,
                channel = channel,
                message = "Use this URL to get a JPEG snapshot from the camera"
            }));
        }
    }
}
