using System.Collections.Generic;
using Newtonsoft.Json;

namespace HAL.Configuration.Models
{
    public class MethodMapping
    {
        [JsonProperty("nativeFunction")]
        public string NativeFunction { get; set; }

        [JsonProperty("comMethod")]
        public string ComMethod { get; set; }

        [JsonProperty("parameters")]
        public List<ParameterMapping> Parameters { get; set; } = new List<ParameterMapping>();

        [JsonProperty("returns")]
        public ReturnMapping Returns { get; set; }

        /// <summary>
        /// Sequence of methods to execute before the iterator (pre-call).
        /// </summary>
        [JsonProperty("sequence")]
        public List<MethodMapping> Sequence { get; set; }

        /// <summary>
        /// Iterator configuration for methods that return collections.
        /// </summary>
        [JsonProperty("iterator")]
        public IteratorMapping Iterator { get; set; }

        /// <summary>
        /// Cleanup method to execute after iteration.
        /// </summary>
        [JsonProperty("finally")]
        public MethodMapping Finally { get; set; }

        /// <summary>
        /// Multiple method calls to aggregate results (for getInfo).
        /// </summary>
        [JsonProperty("multiple")]
        public List<MultipleMethodMapping> Multiple { get; set; }

        /// <summary>
        /// Object mapping for single method results.
        /// </summary>
        [JsonProperty("mapping")]
        public Dictionary<string, PropertyMapping> Mapping { get; set; }

        [JsonProperty("preCall")]
        public List<string> PreCall { get; set; }

        [JsonProperty("postCall")]
        public List<string> PostCall { get; set; }

        [JsonProperty("errorHandling")]
        public ErrorHandlingConfig ErrorHandling { get; set; }

        [JsonProperty("dangerous")]
        public bool Dangerous { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        /// <summary>
        /// Fallback method to try if the primary method fails.
        /// This enables support for different device models/firmware versions.
        /// </summary>
        [JsonProperty("fallback")]
        public MethodMapping Fallback { get; set; }

        /// <summary>
        /// List of alternate methods to try in order if primary fails.
        /// More flexible than single fallback.
        /// </summary>
        [JsonProperty("alternates")]
        public List<MethodMapping> Alternates { get; set; }
    }

    public class ParameterMapping
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("nativeParam")]
        public string NativeParam { get; set; }

        [JsonProperty("comParam")]
        public string ComParam { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("direction")]
        public string Direction { get; set; } = "In";

        [JsonProperty("default")]
        public object Default { get; set; }

        [JsonProperty("required")]
        public bool Required { get; set; } = true;

        [JsonProperty("converter")]
        public string Converter { get; set; }

        [JsonProperty("fixedValue")]
        public object FixedValue { get; set; }

        public bool IsOut => Direction?.Equals("Out", System.StringComparison.OrdinalIgnoreCase) == true;
        public bool IsRef => Direction?.Equals("Ref", System.StringComparison.OrdinalIgnoreCase) == true;
        public bool IsInOut => Direction?.Equals("InOut", System.StringComparison.OrdinalIgnoreCase) == true;
        public bool IsByRef => IsOut || IsRef || IsInOut;
    }

    public class ReturnMapping
    {
        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("successValue")]
        public object SuccessValue { get; set; }

        [JsonProperty("successCondition")]
        public string SuccessCondition { get; set; }

        [JsonProperty("errorCodeParam")]
        public string ErrorCodeParam { get; set; }

        [JsonProperty("converter")]
        public string Converter { get; set; }

        /// <summary>
        /// Name of the parameter to extract the return value from.
        /// </summary>
        [JsonProperty("fromParam")]
        public string FromParam { get; set; }

        /// <summary>
        /// Comma-separated list of parameters to extract composite values from.
        /// </summary>
        [JsonProperty("fromParams")]
        public string FromParams { get; set; }
    }

    /// <summary>
    /// Iterator mapping for methods that iterate over collections.
    /// </summary>
    public class IteratorMapping
    {
        [JsonProperty("comMethod")]
        public string ComMethod { get; set; }

        [JsonProperty("nativeFunction")]
        public string NativeFunction { get; set; }

        [JsonProperty("parameters")]
        public List<ParameterMapping> Parameters { get; set; } = new List<ParameterMapping>();

        [JsonProperty("mapping")]
        public Dictionary<string, PropertyMapping> Mapping { get; set; }

        /// <summary>
        /// Fallback iterator method for older devices.
        /// </summary>
        [JsonProperty("fallback")]
        public IteratorMapping Fallback { get; set; }
    }

    /// <summary>
    /// Mapping for multiple method calls that aggregate results.
    /// </summary>
    public class MultipleMethodMapping
    {
        [JsonProperty("comMethod")]
        public string ComMethod { get; set; }

        [JsonProperty("nativeFunction")]
        public string NativeFunction { get; set; }

        [JsonProperty("parameters")]
        public List<ParameterMapping> Parameters { get; set; } = new List<ParameterMapping>();

        [JsonProperty("mapping")]
        public ResultPropertyMapping Mapping { get; set; }
    }

    /// <summary>
    /// Mapping for extracting a result property from a method call.
    /// </summary>
    public class ResultPropertyMapping
    {
        [JsonProperty("property")]
        public string Property { get; set; }

        [JsonProperty("fromParam")]
        public string FromParam { get; set; }
    }

    public class ErrorHandlingConfig
    {
        [JsonProperty("getErrorMethod")]
        public string GetErrorMethod { get; set; }

        [JsonProperty("errorCodes")]
        public Dictionary<string, string> ErrorCodes { get; set; }
    }
}
