namespace HAL.Extensions.AccessControl.Enums
{
    public enum AlarmType
    {
        None = 0,
        DoorForcedOpen = 1,
        DoorOpenTooLong = 2,
        Tamper = 3,
        Intrusion = 4,
        Duress = 5,
        FireAlarm = 6,
        EmergencyButton = 7,
        AntiPassback = 8,
        InvalidAccess = 9
    }
}
