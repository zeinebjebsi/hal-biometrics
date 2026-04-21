using System;
using System.Collections.Generic;
using HAL.Core.Enums;

namespace HAL.Core.Models
{
    public class Person
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string CardNumber { get; set; }
        public string Pin { get; set; }
        public UserPrivilege Privilege { get; set; }
        public bool Enabled { get; set; } = true;
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public List<int> AccessGroups { get; set; } = new List<int>();
        public Dictionary<string, string> CustomFields { get; set; } = new Dictionary<string, string>();
    }
}
