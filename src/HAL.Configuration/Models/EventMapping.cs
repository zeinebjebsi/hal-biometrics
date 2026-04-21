using System.Collections.Generic;
using Newtonsoft.Json;

namespace HAL.Configuration.Models
{
    public class EventsConfig
    {
        [JsonProperty("realtime")]
        public RealTimeConfig RealTime { get; set; }
    }

    public class RealTimeConfig
    {
        [JsonProperty("enableMethod")]
        public string EnableMethod { get; set; }

        [JsonProperty("disableMethod")]
        public string DisableMethod { get; set; }

        [JsonProperty("eventMask")]
        public int EventMask { get; set; } = 65535;

        [JsonProperty("callbacks")]
        public Dictionary<string, CallbackMapping> Callbacks { get; set; }
    }

    public class CallbackMapping
    {
        [JsonProperty("nativeCallback")]
        public string NativeCallback { get; set; }

        [JsonProperty("delegateType")]
        public string DelegateType { get; set; }

        [JsonProperty("eventType")]
        public string EventType { get; set; }

        [JsonProperty("mapping")]
        public Dictionary<string, PropertyMapping> Mapping { get; set; }
    }
}
