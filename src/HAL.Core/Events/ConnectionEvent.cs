using HAL.Core.Enums;

namespace HAL.Core.Events
{
    public class ConnectionEvent : DeviceEvent
    {
        public DeviceStatus PreviousStatus { get; set; }
        public DeviceStatus CurrentStatus { get; set; }
        public string ErrorMessage { get; set; }
    }
}
