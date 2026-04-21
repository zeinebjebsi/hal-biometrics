using HAL.Extensions.AccessControl.Enums;
using HAL.Kernel.Events;

namespace HAL.Extensions.AccessControl.Events
{
    public class AlarmEvent : DeviceEvent
    {
        public AlarmType AlarmType { get; set; }
        public int DoorId { get; set; }
        public string UserId { get; set; }
        public bool Acknowledged { get; set; }
    }
}
