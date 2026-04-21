using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Real-time event operations
    /// </summary>
    [Authorize]
    [RoutePrefix("api/devices/{deviceId}/events")]
    public class EventsController : ApiController
    {
        private readonly IEventBus _eventBus;

        public EventsController(IEventBus eventBus)
        {
            _eventBus = eventBus;
        }

        /// <summary>
        /// Start listening for real-time events from a device
        /// </summary>
        /// <remarks>
        /// After starting, events will be broadcast via SignalR to connected clients.
        /// Connect to the SignalR hub at /signalr/hubs and subscribe to the device.
        /// </remarks>
        [HttpPost]
        [Route("start")]
        public async Task<IHttpActionResult> StartListening(string deviceId)
        {
            var result = await _eventBus.StartListeningAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Started listening for events. Connect via SignalR to receive them."));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Stop listening for real-time events from a device
        /// </summary>
        [HttpPost]
        [Route("stop")]
        public async Task<IHttpActionResult> StopListening(string deviceId)
        {
            var result = await _eventBus.StopListeningAsync(deviceId);

            if (result.Success)
            {
                return Ok(ApiResponse.Ok("Stopped listening for events"));
            }

            return Ok(ApiResponse.Error(result.ErrorMessage, result.ErrorCode));
        }

        /// <summary>
        /// Check if listening for events from a device
        /// </summary>
        [HttpGet]
        [Route("status")]
        public IHttpActionResult GetStatus(string deviceId)
        {
            var isListening = _eventBus.IsListening(deviceId);
            return Ok(ApiResponse<object>.Ok(new { IsListening = isListening }));
        }
    }
}
