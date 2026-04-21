using HAL.Extensions.AccessControl.Enums;

namespace HAL.Extensions.AccessControl.Models
{
    public class Door
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public DoorState State { get; set; }
        public bool SensorEnabled { get; set; }
        public int LockDelay { get; set; } = 5;
        public int OpenTimeout { get; set; } = 30;
        public bool ForceOpenAlarmEnabled { get; set; }
        public bool OpenTooLongAlarmEnabled { get; set; }
    }
}
