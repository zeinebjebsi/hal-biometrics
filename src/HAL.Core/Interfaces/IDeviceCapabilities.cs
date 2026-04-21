using HAL.Core.Enums;

namespace HAL.Core.Interfaces
{
    public interface IDeviceCapabilities
    {
        DeviceCapability Capabilities { get; }

        bool SupportsFingerprint { get; }
        bool SupportsFace { get; }
        bool SupportsCard { get; }
        bool SupportsPassword { get; }
        bool SupportsPalm { get; }
        bool SupportsAttendance { get; }
        bool SupportsAccessControl { get; }
        bool SupportsDoorControl { get; }
        bool SupportsAlarm { get; }
        bool SupportsRealTimeEvents { get; }
        bool SupportsMultiDoor { get; }
        bool SupportsVideo { get; }
        int MaxDoors { get; }
        int MaxUsers { get; }
        int MaxFingerprints { get; }
        int MaxFaces { get; }
        int MaxCards { get; }
    }
}
