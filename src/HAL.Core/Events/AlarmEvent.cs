using HAL.Core.Enums;

namespace HAL.Core.Events
{
    public class AlarmEvent : DeviceEvent
    {
        public AlarmType AlarmType { get; set; }
        public int DoorId { get; set; }
        public string UserId { get; set; }
        public bool IsActive { get; set; }
        public string Description { get; set; }
    }
}
