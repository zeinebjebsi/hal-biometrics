using HAL.Core.Enums;

namespace HAL.Core.Models
{
    public class BiometricTemplate
    {
        public string UserId { get; set; }
        public BiometricType Type { get; set; }
        public int Index { get; set; }
        public byte[] Data { get; set; }
        public int Size { get; set; }
        public bool IsValid { get; set; }
        public string Format { get; set; }
    }
}
