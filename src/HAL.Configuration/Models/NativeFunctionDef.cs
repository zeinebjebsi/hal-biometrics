using System.Collections.Generic;
using Newtonsoft.Json;

namespace HAL.Configuration.Models
{
    public class NativeFunctionDef
    {
        [JsonProperty("entryPoint")]
        public string EntryPoint { get; set; }

        [JsonProperty("returnType")]
        public string ReturnType { get; set; }

        [JsonProperty("parameters")]
        public List<NativeParamDef> Parameters { get; set; } = new List<NativeParamDef>();

        [JsonProperty("callingConvention")]
        public string CallingConvention { get; set; }

        [JsonProperty("setLastError")]
        public bool SetLastError { get; set; }

        [JsonProperty("characterSet")]
        public string CharacterSet { get; set; }
    }

    public class NativeParamDef
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("direction")]
        public string Direction { get; set; } = "In";

        [JsonProperty("marshalAs")]
        public string MarshalAs { get; set; }

        [JsonProperty("sizeParam")]
        public string SizeParam { get; set; }
    }
}
