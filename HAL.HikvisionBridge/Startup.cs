using System.Web.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Owin;

namespace HAL.HikvisionBridge
{
    /// <summary>
    /// OWIN Startup class for Hikvision Bridge.
    /// </summary>
    public class Startup
    {
        /// <summary>
        /// Configures the OWIN pipeline.
        /// </summary>
        public void Configuration(IAppBuilder app)
        {
            var config = new HttpConfiguration();

            // Attribute routing
            config.MapHttpAttributeRoutes();

            // Remove XML formatter, use JSON only
            config.Formatters.Remove(config.Formatters.XmlFormatter);

            // Configure JSON serializer
            config.Formatters.JsonFormatter.SerializerSettings = new JsonSerializerSettings
            {
                ContractResolver = new CamelCasePropertyNamesContractResolver(),
                NullValueHandling = NullValueHandling.Ignore,
                ReferenceLoopHandling = ReferenceLoopHandling.Ignore
            };

            // Add Web API to the pipeline
            app.UseWebApi(config);
        }
    }
}
