using System;
using System.Collections.Generic;

namespace HAL.Extensions.AccessControl.Models
{
    public class AccessTimeZone
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public List<TimeInterval> Intervals { get; set; } = new List<TimeInterval>();
    }

    public class TimeInterval
    {
        public DayOfWeek DayOfWeek { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
    }
}
