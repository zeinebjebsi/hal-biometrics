using Newtonsoft.Json;

namespace HAL.Configuration.Models
{
    public class PropertyMapping
    {
        [JsonProperty("nativeField")]
        public string NativeField { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("converter")]
        public string Converter { get; set; }

        [JsonProperty("compositeFields")]
        public string[] CompositeFields { get; set; }

        [JsonProperty("compositeFormat")]
        public string CompositeFormat { get; set; }

        [JsonProperty("default")]
        public object Default { get; set; }
    }
}
