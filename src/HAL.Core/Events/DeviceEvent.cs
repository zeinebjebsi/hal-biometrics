using System;

namespace HAL.Core.Events
{
    public abstract class DeviceEvent
    {
        public string DeviceId { get; set; }
        public DateTime Timestamp { get; set; }
        public Guid EventId { get; set; } = Guid.NewGuid();

        protected DeviceEvent()
        {
            Timestamp = DateTime.Now;
        }
    }
}
