using System;
using System.IO;
using HAL.Abstractions;
using HAL.Configuration.Loader;
using HAL.Contracts;
using HAL.Core.Interfaces;
using HAL.Discovery;
using HAL.Discovery.Models;
using HAL.Runtime.Adapters;
using HAL.Runtime.Connection;
using HAL.Runtime.Events;
using HAL.Runtime.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace HAL.DependencyInjection
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Adds the Hardware Abstraction Layer services to the service collection.
        /// </summary>
        /// <param name="services">The service collection.</param>
        /// <param name="configure">Configuration action for HAL options.</param>
        /// <returns>The service collection.</returns>
        public static IServiceCollection AddHAL(
            this IServiceCollection services,
            Action<HalOptions> configure = null)
        {
            var options = new HalOptions();
            configure?.Invoke(options);

            // Register configuration loader
            services.TryAddSingleton<IConfigurationLoader, JsonConfigurationLoader>();

            // Register discovery service if enabled
            if (options.Discovery.IsEnabled)
            {
                services.AddSingleton<IAdapterDiscoveryService>(sp =>
                {
                    var loggerFactory = sp.GetService<ILoggerFactory>();
                    var discoveryOptions = MapDiscoveryOptions(options.Discovery);
                    return new AdapterDiscoveryService(discoveryOptions,
                        loggerFactory?.CreateLogger<AdapterDiscoveryService>(),
                        loggerFactory);
                });
            }

            // Register adapter factory with configured adapters
            services.AddSingleton<AdapterFactory>(sp =>
            {
                var loggerFactory = sp.GetService<ILoggerFactory>();
                var configLoader = sp.GetRequiredService<IConfigurationLoader>();
                var factory = new AdapterFactory(loggerFactory);

                // Register explicitly configured adapters
                foreach (var adapter in options.Adapters)
                {
                    if (adapter.AdapterType != null)
                    {
                        factory.RegisterAdapterType(adapter.VendorName, adapter.AdapterType, adapter.LibraryPath);
                    }
                    else if (!string.IsNullOrEmpty(adapter.ConfigPath))
                    {
                        factory.RegisterAdapter(
                            adapter.VendorName,
                            adapter.ConfigPath,
                            adapter.LibraryPath);
                    }
                }

                // Run discovery if enabled
                if (options.Discovery.IsEnabled && options.Discovery.DiscoverOnStartup)
                {
                    var discoveryService = sp.GetService<IAdapterDiscoveryService>();
                    if (discoveryService != null)
                    {
                        var result = discoveryService.DiscoverAsync().GetAwaiter().GetResult();
                        RegisterDiscoveredAdapters(factory, result);

                        // Enable hot-reload if configured
                        if (options.Discovery.EnableHotReload)
                        {
                            discoveryService.EnableHotReload();
                        }
                    }
                }

                return factory;
            });

            // Register connection manager with optional IAdapterSelector
            services.AddSingleton<ConnectionManager>(sp =>
            {
                var factory = sp.GetRequiredService<AdapterFactory>();
                var selector = sp.GetService<IAdapterSelector>();
                var logger = sp.GetService<ILogger<ConnectionManager>>();
                return new ConnectionManager(factory, selector, logger);
            });

            // Register IDeviceRegistry (backed by ConnectionManager)
            services.AddSingleton<IDeviceRegistry>(sp => sp.GetRequiredService<ConnectionManager>());

            // Register event bus (use HAL.Abstractions.IEventBus for backward compatibility)
            services.AddSingleton<HAL.Abstractions.IEventBus>(sp =>
            {
                var connectionManager = sp.GetRequiredService<ConnectionManager>();
                var logger = sp.GetService<ILogger<EventBus>>();
                return new EventBus(connectionManager, logger);
            });

            // Register device manager
            services.AddSingleton<IDeviceManager>(sp =>
            {
                var factory = sp.GetRequiredService<AdapterFactory>();
                var connectionManager = sp.GetRequiredService<ConnectionManager>();
                return new DeviceManager(factory, connectionManager);
            });

            // Register enterprise services if enabled
            if (options.EnableEnterpriseServices)
            {
                // Retry Policy (use HAL.Abstractions.IRetryPolicy for backward compatibility)
                services.AddSingleton<HAL.Abstractions.IRetryPolicy>(sp =>
                {
                    var logger = sp.GetService<ILogger<RetryPolicy>>();
                    return new RetryPolicy(options.RetryMaxAttempts, options.RetryBaseDelay, null, logger);
                });

                // Health Monitor (use HAL.Abstractions.IHealthMonitor for backward compatibility)
                services.AddSingleton<HAL.Abstractions.IHealthMonitor>(sp =>
                {
                    var connectionManager = sp.GetRequiredService<ConnectionManager>();
                    var logger = sp.GetService<ILogger<HealthMonitorService>>();
                    return new HealthMonitorService(connectionManager, logger);
                });

                // Audit Logger
                services.AddSingleton<IAuditLogger>(sp =>
                {
                    var logger = sp.GetService<ILogger<AuditLoggerService>>();
                    return new AuditLoggerService(options.AuditLogDirectory, logger);
                });

                // Device Cache
                services.AddSingleton<IDeviceCache>(sp =>
                {
                    var logger = sp.GetService<ILogger<DeviceCacheService>>();
                    return new DeviceCacheService(logger);
                });

                // Backup Service
                services.AddSingleton<IBackupService>(sp =>
                {
                    var connectionManager = sp.GetRequiredService<ConnectionManager>();
                    var logger = sp.GetService<ILogger<BackupService>>();
                    var deviceCache = sp.GetService<IDeviceCache>();
                    return new BackupService(connectionManager, options.BackupDirectory, logger, deviceCache);
                });

                // Batch Operation Service
                services.AddSingleton<IBatchOperationService>(sp =>
                {
                    var connectionManager = sp.GetRequiredService<ConnectionManager>();
                    var logger = sp.GetService<ILogger<BatchOperationService>>();
                    return new BatchOperationService(connectionManager, logger);
                });

                // Anti-Passback Service
                services.AddSingleton<IAntiPassbackService>(sp =>
                {
                    var logger = sp.GetService<ILogger<AntiPassbackService>>();
                    return new AntiPassbackService(logger);
                });

                // Interlock Service
                services.AddSingleton<IInterlockService>(sp =>
                {
                    var logger = sp.GetService<ILogger<InterlockService>>();
                    return new InterlockService(logger);
                });

                // Device Template Service
                services.AddSingleton<IDeviceTemplateService>(sp =>
                {
                    var connectionManager = sp.GetRequiredService<ConnectionManager>();
                    var logger = sp.GetService<ILogger<DeviceTemplateService>>();
                    return new DeviceTemplateService(connectionManager, options.TemplateDirectory, logger);
                });

                // Firmware Service
                services.AddSingleton<IFirmwareService>(sp =>
                {
                    var connectionManager = sp.GetRequiredService<ConnectionManager>();
                    var backupService = sp.GetService<IBackupService>();
                    var logger = sp.GetService<ILogger<FirmwareService>>();
                    return new FirmwareService(connectionManager, backupService, logger);
                });

                // Scheduling Service
                services.AddSingleton<ISchedulingService>(sp =>
                {
                    var connectionManager = sp.GetRequiredService<ConnectionManager>();
                    var logger = sp.GetService<ILogger<SchedulingService>>();
                    return new SchedulingService(connectionManager, logger);
                });
            }

            return services;
        }

        /// <summary>
        /// Adds the ZKTeco adapter to the HAL.
        /// Note: ZKTeco SDK requires 32-bit process. Use HAL.ZKTecoBridge for 64-bit support.
        /// </summary>
        public static HalOptions AddZKTeco(this HalOptions options, string libraryPath = null)
        {
            var configPath = System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "adapters",
                "zkteco-sdk.json");
            return options.AddAdapter("ZKTeco", configPath, libraryPath);
        }

        /// <summary>
        /// Adds a custom adapter using configuration file.
        /// </summary>
        public static HalOptions AddConfigBasedAdapter(
            this HalOptions options,
            string vendorName,
            string configPath,
            string libraryPath = null)
        {
            return options.AddAdapter(vendorName, configPath, libraryPath);
        }

        /// <summary>
        /// Adds Access Control extension services (anti-passback, interlocks).
        /// This method separates domain-specific access control services from core HAL.
        /// </summary>
        public static IServiceCollection AddHalAccessControl(
            this IServiceCollection services,
            Action<AccessControlOptions> configure = null)
        {
            var options = new AccessControlOptions();
            configure?.Invoke(options);

            // Anti-Passback Service
            services.AddSingleton<IAntiPassbackService>(sp =>
            {
                var logger = sp.GetService<ILogger<AntiPassbackService>>();
                return new AntiPassbackService(logger);
            });

            // Interlock Service
            services.AddSingleton<IInterlockService>(sp =>
            {
                var logger = sp.GetService<ILogger<InterlockService>>();
                return new InterlockService(logger);
            });

            return services;
        }

        /// <summary>
        /// Adds Time Attendance extension services.
        /// This method separates domain-specific attendance services from core HAL.
        /// </summary>
        public static IServiceCollection AddHalAttendance(
            this IServiceCollection services,
            Action<AttendanceOptions> configure = null)
        {
            var options = new AttendanceOptions();
            configure?.Invoke(options);

            // Future attendance-specific services would be registered here
            // For now, attendance operations go through the device adapter directly

            return services;
        }

        /// <summary>
        /// Maps HalDiscoveryOptions to the Discovery module's DiscoveryOptions.
        /// </summary>
        private static DiscoveryOptions MapDiscoveryOptions(HalDiscoveryOptions halOptions)
        {
            var options = new DiscoveryOptions
            {
                EnabledMechanisms = (DiscoveryMechanism)(int)halOptions.EnabledMechanisms,
                EnableHotReload = halOptions.EnableHotReload,
                ConfigFilePatterns = halOptions.ConfigFilePatterns,
                DiscoverOnStartup = halOptions.DiscoverOnStartup,
                ValidateOnDiscovery = halOptions.ValidateOnDiscovery
            };

            if (!string.IsNullOrEmpty(halOptions.AdaptersFolder))
                options.AdaptersFolder = halOptions.AdaptersFolder;

            if (!string.IsNullOrEmpty(halOptions.PluginsFolder))
                options.PluginsFolder = halOptions.PluginsFolder;

            return options;
        }

        /// <summary>
        /// Registers adapters discovered by the discovery service.
        /// </summary>
        private static void RegisterDiscoveredAdapters(AdapterFactory factory, DiscoveryResult result)
        {
            if (result == null || !result.Success)
                return;

            foreach (var descriptor in result.Adapters)
            {
                if (!descriptor.IsValid)
                    continue;

                // Skip if already registered (explicit registrations take priority)
                if (factory.IsVendorRegistered(descriptor.VendorName))
                    continue;

                switch (descriptor.SourceType)
                {
                    case AdapterSourceType.ConfigurationFile:
                        if (descriptor.Configuration != null)
                        {
                            factory.RegisterAdapter(
                                descriptor.VendorName,
                                descriptor.Configuration,
                                descriptor.LibraryPath);
                        }
                        break;

                    case AdapterSourceType.CompiledType:
                    case AdapterSourceType.Plugin:
                        if (descriptor.AdapterType != null)
                        {
                            factory.RegisterAdapterType(
                                descriptor.VendorName,
                                descriptor.AdapterType,
                                descriptor.LibraryPath);
                        }
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Options for Access Control extension.
    /// </summary>
    public class AccessControlOptions
    {
        /// <summary>
        /// Enable anti-passback validation globally.
        /// </summary>
        public bool EnableAntiPassback { get; set; } = true;

        /// <summary>
        /// Enable door interlock logic globally.
        /// </summary>
        public bool EnableInterlocks { get; set; } = true;
    }

    /// <summary>
    /// Options for Time Attendance extension.
    /// </summary>
    public class AttendanceOptions
    {
        /// <summary>
        /// Enable automatic log collection.
        /// </summary>
        public bool EnableAutoLogCollection { get; set; } = false;

        /// <summary>
        /// Interval for automatic log collection in minutes.
        /// </summary>
        public int LogCollectionIntervalMinutes { get; set; } = 60;
    }
}
