using System;
using HAL.Core.Enums;

namespace HAL.Core.Models
{
    public class DeviceInfo
    {
        public string SerialNumber { get; set; }
        public string Model { get; set; }
        public string Manufacturer { get; set; }
        public string FirmwareVersion { get; set; }
        public string IpAddress { get; set; }
        public string MacAddress { get; set; }
        public string VendorName { get; set; }
        public int UserCapacity { get; set; }
        public int UserCount { get; set; }
        public int FingerprintCapacity { get; set; }
        public int FingerprintCount { get; set; }
        public int FaceCapacity { get; set; }
        public int FaceCount { get; set; }
        public int LogCapacity { get; set; }
        public int LogCount { get; set; }
        public DeviceCapability Capabilities { get; set; }
        public DateTime? DeviceTime { get; set; }
    }
}
