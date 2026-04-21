using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Discovery.Events;
using HAL.Discovery.Models;
using HAL.Discovery.Providers;
using Microsoft.Extensions.Logging;

namespace HAL.Discovery
{
    /// <summary>
    /// Default implementation of IAdapterDiscoveryService.
    /// Coordinates multiple discovery providers and manages discovered adapters.
    /// </summary>
    public class AdapterDiscoveryService : IAdapterDiscoveryService
    {
        private readonly ILogger<AdapterDiscoveryService> _logger;
        private readonly ConfigFileDiscoveryProvider _configProvider;
        private readonly AssemblyDiscoveryProvider _assemblyProvider;
        private readonly PluginDiscoveryProvider _pluginProvider;
        private readonly Dictionary<string, AdapterDescriptor> _adapters;
        private readonly object _lock = new object();
        private bool _disposed;

        public event EventHandler<AdapterDiscoveredEventArgs> AdapterDiscovered;
        public event EventHandler<DiscoveryStartedEventArgs> DiscoveryStarted;
        public event EventHandler<DiscoveryCompletedEventArgs> DiscoveryCompleted;
        public event EventHandler<PluginLoadedEventArgs> PluginLoaded;

        public IReadOnlyList<AdapterDescriptor> DiscoveredAdapters
        {
            get
            {
                lock (_lock)
                {
                    return _adapters.Values.ToList();
                }
            }
        }

        public DiscoveryOptions Options { get; }
        public bool IsHotReloadEnabled => _pluginProvider?.IsHotReloadEnabled ?? false;

        public AdapterDiscoveryService(
            DiscoveryOptions options = null,
            ILogger<AdapterDiscoveryService> logger = null,
            ILoggerFactory loggerFactory = null)
        {
            Options = options ?? new DiscoveryOptions();
            _logger = logger;
            _adapters = new Dictionary<string, AdapterDescriptor>(StringComparer.OrdinalIgnoreCase);

            // Create providers
            _configProvider = new ConfigFileDiscoveryProvider(
                loggerFactory?.CreateLogger<ConfigFileDiscoveryProvider>());
            _configProvider.Options = Options;

            _assemblyProvider = new AssemblyDiscoveryProvider(
                loggerFactory?.CreateLogger<AssemblyDiscoveryProvider>());
            _assemblyProvider.Options = Options;

            _pluginProvider = new PluginDiscoveryProvider(
                loggerFactory?.CreateLogger<PluginDiscoveryProvider>());
            _pluginProvider.Options = Options;

            // Subscribe to plugin events
            _pluginProvider.PluginLoaded += OnPluginProviderPluginLoaded;
        }

        public async Task<DiscoveryResult> DiscoverAsync(CancellationToken cancellationToken = default)
        {
            return await DiscoverAsync(Options.EnabledMechanisms, cancellationToken);
        }

        public async Task<DiscoveryResult> DiscoverAsync(DiscoveryMechanism mechanism, CancellationToken cancellationToken = default)
        {
            var result = new DiscoveryResult
            {
                StartedAt = DateTime.UtcNow,
                MechanismsUsed = mechanism
            };

            _logger?.LogInformation("Starting adapter discovery with mechanisms: {Mechanisms}", mechanism);

            OnDiscoveryStarted(new DiscoveryStartedEventArgs(
                mechanism, Options.AdaptersFolder, Options.PluginsFolder));

            var allAdapters = new List<AdapterDescriptor>();

            try
            {
                // Config file scanning
                if ((mechanism & DiscoveryMechanism.ConfigFileScanning) != 0)
                {
                    _logger?.LogInformation("Running config file discovery...");
                    var configAdapters = await _configProvider.DiscoverAsync(cancellationToken);
                    allAdapters.AddRange(configAdapters);
                }

                // Assembly scanning
                if ((mechanism & DiscoveryMechanism.AssemblyScanning) != 0)
                {
                    _logger?.LogInformation("Running assembly discovery...");
                    var assemblyAdapters = await _assemblyProvider.DiscoverAsync(cancellationToken);
                    allAdapters.AddRange(assemblyAdapters);
                }

                // Plugin folder loading
                if ((mechanism & DiscoveryMechanism.PluginFolderLoading) != 0)
                {
                    _logger?.LogInformation("Running plugin discovery...");
                    var pluginAdapters = await _pluginProvider.DiscoverAsync(cancellationToken);
                    allAdapters.AddRange(pluginAdapters);
                }

                // Merge adapters (higher priority wins)
                MergeAdapters(allAdapters);

                result.Adapters = allAdapters;
                result.Success = true;
                result.CompletedAt = DateTime.UtcNow;

                _logger?.LogInformation("Discovery completed. Found {Count} adapters ({Valid} valid)",
                    allAdapters.Count, result.ValidAdapterCount);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Discovery failed");
                result.Success = false;
                result.Errors.Add(new DiscoveryError
                {
                    Message = ex.Message,
                    Exception = ex
                });
                result.CompletedAt = DateTime.UtcNow;
            }

            OnDiscoveryCompleted(new DiscoveryCompletedEventArgs(result));

            return result;
        }

        private void MergeAdapters(IEnumerable<AdapterDescriptor> newAdapters)
        {
            lock (_lock)
            {
                foreach (var adapter in newAdapters)
                {
                    if (string.IsNullOrWhiteSpace(adapter.VendorName))
                        continue;

                    if (_adapters.TryGetValue(adapter.VendorName, out var existing))
                    {
                        // Higher priority wins
                        if (adapter.Priority > existing.Priority)
                        {
                            _adapters[adapter.VendorName] = adapter;
                            OnAdapterDiscovered(new AdapterDiscoveredEventArgs(
                                adapter, adapter.DiscoveredBy, existing.VendorName));
                            _logger?.LogInformation(
                                "Replaced adapter {Vendor} (priority {Old} -> {New})",
                                adapter.VendorName, existing.Priority, adapter.Priority);
                        }
                        else if (adapter.Priority == existing.Priority)
                        {
                            // Same priority - prefer newer source types
                            if (GetSourceTypePriority(adapter.SourceType) > GetSourceTypePriority(existing.SourceType))
                            {
                                _adapters[adapter.VendorName] = adapter;
                                OnAdapterDiscovered(new AdapterDiscoveredEventArgs(
                                    adapter, adapter.DiscoveredBy, existing.VendorName));
                                _logger?.LogInformation(
                                    "Replaced adapter {Vendor} (source type: {Old} -> {New})",
                                    adapter.VendorName, existing.SourceType, adapter.SourceType);
                            }
                        }
                    }
                    else
                    {
                        _adapters[adapter.VendorName] = adapter;
                        OnAdapterDiscovered(new AdapterDiscoveredEventArgs(adapter, adapter.DiscoveredBy));
                    }
                }
            }
        }

        private int GetSourceTypePriority(AdapterSourceType sourceType)
        {
            switch (sourceType)
            {
                case AdapterSourceType.Plugin: return 3;
                case AdapterSourceType.CompiledType: return 2;
                case AdapterSourceType.ConfigurationFile: return 1;
                case AdapterSourceType.ManualRegistration: return 4;
                default: return 0;
            }
        }

        public AdapterDescriptor GetAdapter(string vendorName)
        {
            if (string.IsNullOrWhiteSpace(vendorName))
                return null;

            lock (_lock)
            {
                _adapters.TryGetValue(vendorName, out var adapter);
                return adapter;
            }
        }

        public IReadOnlyList<AdapterDescriptor> GetAdaptersByCapability(string capabilityId)
        {
            if (string.IsNullOrWhiteSpace(capabilityId))
                return new List<AdapterDescriptor>();

            lock (_lock)
            {
                return _adapters.Values
                    .Where(a => a.IsValid && a.SupportedCapabilities != null &&
                               a.SupportedCapabilities.Contains(capabilityId, StringComparer.OrdinalIgnoreCase))
                    .ToList();
            }
        }

        public void EnableHotReload()
        {
            _pluginProvider.EnableHotReload();
            _logger?.LogInformation("Hot-reload enabled");
        }

        public void DisableHotReload()
        {
            _pluginProvider.DisableHotReload();
            _logger?.LogInformation("Hot-reload disabled");
        }

        public async Task<DiscoveryResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            _logger?.LogInformation("Refreshing adapter discovery...");

            lock (_lock)
            {
                _adapters.Clear();
            }

            return await DiscoverAsync(cancellationToken);
        }

        private void OnPluginProviderPluginLoaded(object sender, PluginLoadedEventArgs e)
        {
            if (e.Success && e.Adapters != null)
            {
                MergeAdapters(e.Adapters);
            }

            PluginLoaded?.Invoke(this, e);
        }

        protected virtual void OnAdapterDiscovered(AdapterDiscoveredEventArgs e)
        {
            AdapterDiscovered?.Invoke(this, e);
        }

        protected virtual void OnDiscoveryStarted(DiscoveryStartedEventArgs e)
        {
            DiscoveryStarted?.Invoke(this, e);
        }

        protected virtual void OnDiscoveryCompleted(DiscoveryCompletedEventArgs e)
        {
            DiscoveryCompleted?.Invoke(this, e);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _pluginProvider.PluginLoaded -= OnPluginProviderPluginLoaded;
                    _pluginProvider.Dispose();
                }

                _disposed = true;
            }
        }
    }
}
