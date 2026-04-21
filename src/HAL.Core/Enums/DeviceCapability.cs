using System;

namespace HAL.Core.Enums
{
    [Flags]
    public enum DeviceCapability
    {
        None = 0,
        Fingerprint = 1 << 0,
        Face = 1 << 1,
        Card = 1 << 2,
        Password = 1 << 3,
        Palm = 1 << 4,
        Attendance = 1 << 5,
        AccessControl = 1 << 6,
        DoorControl = 1 << 7,
        Alarm = 1 << 8,
        RealTimeEvents = 1 << 9,
        MultiDoor = 1 << 10,
        AntiPassback = 1 << 11,
        TimeZones = 1 << 12,
        FirstCardUnlock = 1 << 13
    }
}
