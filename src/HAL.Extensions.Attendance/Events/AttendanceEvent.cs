using System;
using HAL.Extensions.Attendance.Enums;
using HAL.Kernel.Events;

namespace HAL.Extensions.Attendance.Events
{
    public class AttendanceEvent : DeviceEvent
    {
        public string UserId { get; set; }
        public VerifyMode VerifyMode { get; set; }
        public AttendanceState State { get; set; }
        public int DoorId { get; set; }
        public bool IsValid { get; set; }
    }
}
