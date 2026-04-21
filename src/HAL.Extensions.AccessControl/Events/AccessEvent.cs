using HAL.Kernel.Events;

namespace HAL.Extensions.AccessControl.Events
{
    public class AccessEvent : DeviceEvent
    {
        public string UserId { get; set; }
        public int DoorId { get; set; }
        public bool Granted { get; set; }
        public string DenyReason { get; set; }
        public string CardNumber { get; set; }
    }
}
