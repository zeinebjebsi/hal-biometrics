using System;
using System.Collections.Generic;

namespace HAL.Core.Models
{
    public class AccessRule
    {
        public string UserId { get; set; }
        public List<int> DoorIds { get; set; } = new List<int>();
        public List<int> TimeZoneIds { get; set; } = new List<int>();
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool Enabled { get; set; } = true;
    }
}
