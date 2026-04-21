using System.Web.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Owin;
using Microsoft.Owin;

namespace HAL.ZKTecoBridge
{
    /// <summary>
    /// OWIN Startup class for ZKTeco Bridge.
    /// </summary>
    public class Startup
    {
        /// <summary>
        /// Configures the OWIN pipeline.
        /// </summary>
        public void Configuration(IAppBuilder app)
        {
            // Custom CORS middleware for all requests
            app.Use(async (context, next) =>
            {
                // Add CORS headers to all responses
                context.Response.Headers.Set("Access-Control-Allow-Origin", "*");
                context.Response.Headers.Set("Access-Control-Allow-Headers", "Content-Type, Accept, Authorization, X-Requested-With");
                context.Response.Headers.Set("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
                
                // Handle preflight OPTIONS request
                if (context.Request.Method == "OPTIONS")
                {
                    context.Response.StatusCode = 200;
                    return;
                }
                
                await next();
            });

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
