using System;
using HAL.Extensions.Attendance.Enums;

namespace HAL.Extensions.Attendance.Models
{
    public class AttendanceLog
    {
        public string UserId { get; set; }
        public DateTime Timestamp { get; set; }
        public VerifyMode VerifyMode { get; set; }
        public AttendanceState State { get; set; }
        public string DeviceId { get; set; }
        public int DoorId { get; set; }
        public bool IsValid { get; set; } = true;
        public string WorkCode { get; set; }
    }
}
