using HAL.Core.Enums;

namespace HAL.Core.Events
{
    public class DoorEvent : DeviceEvent
    {
        public int DoorId { get; set; }
        public DoorState PreviousState { get; set; }
        public DoorState CurrentState { get; set; }
        public string UserId { get; set; }
    }
}
