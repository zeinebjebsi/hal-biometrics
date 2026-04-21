using HAL.Core.Enums;

namespace HAL.Core.Events
{
    public class AccessEvent : DeviceEvent
    {
        public string UserId { get; set; }
        public int DoorId { get; set; }
        public bool Granted { get; set; }
        public VerifyMode VerifyMode { get; set; }
        public string DenyReason { get; set; }
        public string CardNumber { get; set; }
    }
}
