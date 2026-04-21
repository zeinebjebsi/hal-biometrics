using HAL.Extensions.Attendance.Enums;

namespace HAL.Extensions.Attendance.Models
{
    public class BiometricTemplate
    {
        public string UserId { get; set; }
        public BiometricType Type { get; set; }
        public int Index { get; set; }
        public byte[] Data { get; set; }
        public int Size { get; set; }
        public bool IsValid { get; set; }
    }
}
