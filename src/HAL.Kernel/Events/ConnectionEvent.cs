using HAL.Kernel.Enums;

namespace HAL.Kernel.Events
{
    /// <summary>
    /// Event raised when a device's connection status changes.
    /// </summary>
    public class ConnectionEvent : DeviceEvent
    {
        public DeviceStatus PreviousStatus { get; set; }
        public DeviceStatus CurrentStatus { get; set; }
        public string ErrorMessage { get; set; }
    }
}
