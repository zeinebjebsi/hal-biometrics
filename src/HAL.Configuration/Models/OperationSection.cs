using System.Collections.Generic;
using Newtonsoft.Json;

namespace HAL.Configuration.Models
{
    public class OperationSection
    {
        [JsonProperty("methods")]
        public Dictionary<string, MethodMapping> Methods { get; set; } = new Dictionary<string, MethodMapping>();

        [JsonProperty("tableName")]
        public string TableName { get; set; }

        [JsonProperty("fieldMappings")]
        public Dictionary<string, PropertyMapping> FieldMappings { get; set; }
    }
}
