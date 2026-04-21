using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Http;
using HAL.Abstractions;
using HAL.Api.Hubs;
using HAL.Api.Services;
using HAL.DependencyInjection;
using HAL.Runtime.Adapters;
using HAL.Runtime.Connection;
using HAL.Runtime.Events;
using HAL.Runtime.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Owin;
using Owin;

[assembly: OwinStartup(typeof(HAL.Api.Startup))]

namespace HAL.Api
{
    public class Startup
    {
        public void Configuration(IAppBuilder app)
        {
            // Custom CORS middleware for all requests (must be first)
            // This MUST set headers before anything else to ensure CORS works even on errors
            app.Use(async (context, next) =>
            {
                var origin = context.Request.Headers.Get("Origin");
                
                // ALWAYS set CORS headers FIRST before any processing
                // Allow localhost dev origins on any port (Vite may auto-increment ports: 5173, 5174, 5177, etc.)
                if (!string.IsNullOrEmpty(origin) &&
                    (origin.StartsWith("http://localhost:", System.StringComparison.OrdinalIgnoreCase) ||
                     origin.StartsWith("http://127.0.0.1:", System.StringComparison.OrdinalIgnoreCase)))
                {
                    context.Response.Headers.Set("Access-Control-Allow-Origin", origin);
                    context.Response.Headers.Set("Access-Control-Allow-Credentials", "true");
                }
                else if (!string.IsNullOrEmpty(origin))
                {
                    context.Response.Headers.Set("Access-Control-Allow-Origin", origin);
                }
                else
                {
                    context.Response.Headers.Set("Access-Control-Allow-Origin", "*");
                }
                
                context.Response.Headers.Set("Access-Control-Allow-Headers", "Content-Type, Accept, Authorization, X-Requested-With");
                context.Response.Headers.Set("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
                
                // Handle preflight OPTIONS request
                if (context.Request.Method == "OPTIONS")
                {
                    context.Response.StatusCode = 200;
                    return;
                }
                
                try
                {
                    await next();
                }
                catch (System.Exception ex)
                {
                    // On any error, ensure CORS headers are still present and return 500
                    if (!context.Response.Headers.ContainsKey("Access-Control-Allow-Origin"))
                    {
                        context.Response.Headers.Set("Access-Control-Allow-Origin", origin ?? "*");
                    }
                    context.Response.StatusCode = 500;
                    context.Response.ContentType = "application/json";
                    var errorJson = $"{{\"success\":false,\"message\":\"{ex.Message.Replace("\"", "'").Replace("\n", " ")}\"}}";
                    await context.Response.WriteAsync(errorJson);
                }
            });

            // Configure SignalR - Active les WebSockets / temps réel
            app.MapSignalR();

            // Serve a simple root page so browser gets a valid response at /
            app.Use(async (context, next) =>
            {
                if (context.Request.Path.Value == "/" || string.IsNullOrEmpty(context.Request.Path.Value))
                {
                    var html = @"<!DOCTYPE html><html><head><meta charset=""utf-8""/><title>HAL Service</title></head><body>
<h1>HAL Service</h1><p>API is running. Try:</p><ul>
<li><a href=""/api/health"">/api/health</a></li>
<li><a href=""/api/devices"">/api/devices</a></li>
</ul></body></html>";
                    context.Response.ContentType = "text/html; charset=utf-8";
                    context.Response.StatusCode = 200;
                    var bytes = Encoding.UTF8.GetBytes(html);
                    context.Response.ContentLength = bytes.Length;
                    await context.Response.Body.WriteAsync(bytes, 0, bytes.Length);
                    return;
                }
                await next();
            });

            // Configure Web API
            var config = new HttpConfiguration();

            // Register JWT authentication filter globally
            config.Filters.Add(new Infrastructure.JwtAuthenticationFilter());

            // Configure routes
            config.MapHttpAttributeRoutes();

            config.Routes.MapHttpRoute(
                name: "DefaultApi",
                routeTemplate: "api/{controller}/{id}",
                defaults: new { id = RouteParameter.Optional }
            );

            // Configure JSON serialization
            config.Formatters.JsonFormatter.SerializerSettings.ReferenceLoopHandling =
                Newtonsoft.Json.ReferenceLoopHandling.Ignore;
            config.Formatters.JsonFormatter.SerializerSettings.NullValueHandling =
                Newtonsoft.Json.NullValueHandling.Ignore;
            config.Formatters.JsonFormatter.SerializerSettings.ContractResolver =
                new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver();

            // Configure DI
            var services = new ServiceCollection();
            ConfigureServices(services);
            var serviceProvider = services.BuildServiceProvider();

            config.DependencyResolver = new ServiceProviderDependencyResolver(serviceProvider);

            // Start auto-connect service (reconnects persisted devices + keep-alive)
            var autoConnect = serviceProvider.GetService<AutoConnectService>();
            autoConnect.StartAsync().ConfigureAwait(false);

            // Start event broadcaster - Connecte le système d'événements interne HAL avec SignalR
            var eventBus = serviceProvider.GetService<IEventBus>();
            var auditLogger = serviceProvider.GetService<IAuditLogger>();
            var broadcaster = new EventBroadcaster(eventBus, auditLogger);
            
            // Start event collector for polling-based devices
            var eventCollector = new EventCollectorService(eventBus);
            eventCollector.Start();
            
            // Store in global for cleanup on shutdown
            System.Web.Hosting.HostingEnvironment.RegisterObject(new EventCollectorShutdown(eventCollector));
            
            // Start health monitoring if enterprise services are enabled
            var healthMonitor = serviceProvider.GetService<IHealthMonitor>();
            if (healthMonitor != null)
            {
                healthMonitor.StartAsync().ConfigureAwait(false);
            }

            app.UseWebApi(config);
        }

        private void ConfigureServices(IServiceCollection services)
        {
            // Register IAdapterSelector for Hikvision Web/Native adapter selection
            services.AddSingleton<HAL.Runtime.Adapters.IAdapterSelector, Adapters.AdapterSelector>();

            // Register HAL services with enterprise features enabled
            services.AddHAL(config =>
            {
                // Register Hikvision Web adapter (HTTP/ISAPI) - for port 80
                config.AddAdapter<HAL.Adapters.Hikvision.WebHikvisionAdapter>("HikvisionWeb");
                
                // Register Hikvision Native adapter (SDK) - for port 8000
                config.AddAdapter<HAL.Adapters.Hikvision.HikvisionAdapter>("HikvisionNative");
                
                // Register Hikvision Push adapter (SDK with real-time events) - for real-time mode
                config.AddAdapter<HAL.Adapters.Hikvision.HikvisionPushAdapter>("HikvisionPush");
                
                // Register ZKTeco adapter (uses 32-bit bridge for zkemkeeper SDK)
                config.AddAdapter<HAL.Adapters.ZKTeco.ZKTecoAdapter>("ZKTeco");
             
                // Register Anviz adapter
                config.AddAdapter<HAL.Adapters.Anviz.AnvizAdapter>("Anviz");
                
                // Register SupremaV2 adapter
                config.AddAdapter<HAL.Adapters.SupremaV2.SupremaV2Adapter>("Suprema");

                // Enable enterprise services
                config.WithEnterpriseServices()
                      .WithRetryPolicy(3, System.TimeSpan.FromSeconds(1))
                      .WithCacheTtl(System.TimeSpan.FromMinutes(5));
            });

            // Register persistence and auto-connect services
            services.AddSingleton<DevicePersistenceService>();
            services.AddSingleton<AutoConnectService>();

            // Register auth controller
            services.AddTransient<Controllers.AuthController>();

            // Register core controllers
            services.AddTransient<Controllers.DevicesController>();
            services.AddTransient<Controllers.UsersController>();
            services.AddTransient<Controllers.AttendanceController>();
            services.AddTransient<Controllers.DoorsController>();
            services.AddTransient<Controllers.AccessControlController>();
            services.AddTransient<Controllers.EventsController>();
            services.AddTransient<Controllers.GenericDeviceController>();
            services.AddTransient<Controllers.EnrollmentController>();
            services.AddTransient<Controllers.BiometricDeviceV1Controller>();

            // Register enterprise service controllers
            services.AddTransient<Controllers.HealthController>();
            services.AddTransient<Controllers.AuditController>();
            services.AddTransient<Controllers.BackupController>();
            services.AddTransient<Controllers.BatchController>();
            services.AddTransient<Controllers.SchedulingController>();
            services.AddTransient<Controllers.TemplatesController>();
            services.AddTransient<Controllers.FirmwareController>();
            services.AddTransient<Controllers.AntiPassbackController>();
            services.AddTransient<Controllers.InterlockController>();
            services.AddTransient<Controllers.CacheController>();
        }
    }

    /// <summary>
    /// Helper class to properly shutdown EventCollectorService on app domain unload.
    /// </summary>
    public class EventCollectorShutdown : System.Web.Hosting.IRegisteredObject
    {
        private readonly EventCollectorService _service;

        public EventCollectorShutdown(EventCollectorService service)
        {
            _service = service;
        }

        public void Stop(bool immediate)
        {
            _service?.Dispose();
        }
    }
}
