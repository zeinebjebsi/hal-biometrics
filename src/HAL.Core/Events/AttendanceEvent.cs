using HAL.Core.Enums;

namespace HAL.Core.Events
{
    public class AttendanceEvent : DeviceEvent
    {
        public string UserId { get; set; }
        public VerifyMode VerifyMode { get; set; }
        public AttendanceState State { get; set; }
        public int DoorId { get; set; }
        public bool IsValid { get; set; }
        public string WorkCode { get; set; }
    }
}
