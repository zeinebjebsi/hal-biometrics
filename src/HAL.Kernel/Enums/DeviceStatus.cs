namespace HAL.Kernel.Enums
{
    /// <summary>
    /// Represents the connection status of a device.
    /// </summary>
    public enum DeviceStatus
    {
        Disconnected = 0,
        Connecting = 1,
        Connected = 2,
        Error = 3,
        Timeout = 4
    }
}
