using HAL.Extensions.AccessControl.Enums;
using HAL.Kernel.Events;

namespace HAL.Extensions.AccessControl.Events
{
    public class DoorEvent : DeviceEvent
    {
        public int DoorId { get; set; }
        public DoorState PreviousState { get; set; }
        public DoorState CurrentState { get; set; }
        public string UserId { get; set; }
    }
}
