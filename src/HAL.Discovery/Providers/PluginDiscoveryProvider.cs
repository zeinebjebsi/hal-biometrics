using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HAL.Discovery.Events;
using HAL.Discovery.Models;
using Microsoft.Extensions.Logging;

namespace HAL.Discovery.Providers
{
    /// <summary>
    /// Discovery provider that loads adapter DLLs from the plugins folder.
    /// Supports hot-reload via FileSystemWatcher.
    /// </summary>
    public class PluginDiscoveryProvider : IDiscoveryProvider, IDisposable
    {
        private readonly ILogger<PluginDiscoveryProvider> _logger;
        private readonly AssemblyDiscoveryProvider _assemblyScanner;
        private FileSystemWatcher _watcher;
        private readonly Dictionary<string, List<AdapterDescriptor>> _loadedPlugins;
        private bool _disposed;

        public DiscoveryMechanism Mechanism => DiscoveryMechanism.PluginFolderLoading;
        public DiscoveryOptions Options { get; set; }

        /// <summary>
        /// Event raised when a plugin is loaded or reloaded.
        /// </summary>
        public event EventHandler<PluginLoadedEventArgs> PluginLoaded;

        /// <summary>
        /// Gets whether hot-reload is currently enabled.
        /// </summary>
        public bool IsHotReloadEnabled => _watcher != null && _watcher.EnableRaisingEvents;

        public PluginDiscoveryProvider(ILogger<PluginDiscoveryProvider> logger = null)
        {
            _logger = logger;
            _assemblyScanner = new AssemblyDiscoveryProvider(null);
            _loadedPlugins = new Dictionary<string, List<AdapterDescriptor>>(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<IEnumerable<AdapterDescriptor>> DiscoverAsync(CancellationToken cancellationToken = default)
        {
            var adapters = new List<AdapterDescriptor>();

            if (Options == null)
            {
                _logger?.LogWarning("Discovery options not set, using defaults");
                Options = new DiscoveryOptions();
            }

            _assemblyScanner.Options = Options;

            var pluginsFolder = Options.PluginsFolder;

            if (!Directory.Exists(pluginsFolder))
            {
                _logger?.LogInformation("Plugins folder does not exist: {Folder}", pluginsFolder);
                return adapters;
            }

            _logger?.LogInformation("Scanning plugins folder: {Folder}", pluginsFolder);

            var dllFiles = Directory.GetFiles(pluginsFolder, "*.dll", SearchOption.AllDirectories);

            foreach (var dllPath in dllFiles)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var pluginAdapters = await LoadPluginAsync(dllPath, cancellationToken);
                adapters.AddRange(pluginAdapters);
            }

            return adapters;
        }

        /// <summary>
        /// Loads a plugin from the specified path.
        /// </summary>
        public Task<IReadOnlyList<AdapterDescriptor>> LoadPluginAsync(string pluginPath, CancellationToken cancellationToken = default)
        {
            var adapters = new List<AdapterDescriptor>();

            try
            {
                _logger?.LogInformation("Loading plugin: {Path}", pluginPath);

                // Load assembly bytes to allow hot-reload (file won't be locked)
                var assemblyBytes = File.ReadAllBytes(pluginPath);

                // Check for PDB for debugging
                var pdbPath = Path.ChangeExtension(pluginPath, ".pdb");
                byte[] pdbBytes = null;
                if (File.Exists(pdbPath))
                {
                    pdbBytes = File.ReadAllBytes(pdbPath);
                }

                Assembly assembly;
                if (pdbBytes != null)
                {
                    assembly = Assembly.Load(assemblyBytes, pdbBytes);
                }
                else
                {
                    assembly = Assembly.Load(assemblyBytes);
                }

                // Scan the loaded assembly
                var discoveredAdapters = _assemblyScanner.ScanAssembly(assembly, cancellationToken);

                foreach (var descriptor in discoveredAdapters)
                {
                    // Update source type to Plugin
                    descriptor.SourceType = AdapterSourceType.Plugin;
                    descriptor.DiscoveredBy = DiscoveryMechanism.PluginFolderLoading;
                    descriptor.AssemblyPath = pluginPath;

                    // Resolve library paths relative to plugin location
                    if (!string.IsNullOrEmpty(descriptor.LibraryPath) &&
                        !Path.IsPathRooted(descriptor.LibraryPath))
                    {
                        var pluginDir = Path.GetDirectoryName(pluginPath);
                        descriptor.LibraryPath = Path.Combine(pluginDir, descriptor.LibraryPath);
                    }

                    if (Options?.ValidateOnDiscovery == true)
                    {
                        descriptor.IsValid = Validate(descriptor);
                    }
                    else
                    {
                        descriptor.IsValid = true;
                    }

                    adapters.Add(descriptor);
                    _logger?.LogInformation("Discovered adapter in plugin: {Vendor} ({Type})",
                        descriptor.VendorName, descriptor.AdapterType?.Name);
                }

                // Track loaded plugin
                _loadedPlugins[pluginPath] = adapters;

                // Raise event
                OnPluginLoaded(new PluginLoadedEventArgs(pluginPath, adapters));
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to load plugin: {Path}", pluginPath);
                OnPluginLoaded(new PluginLoadedEventArgs(pluginPath, ex.Message));
            }

            return Task.FromResult<IReadOnlyList<AdapterDescriptor>>(adapters);
        }

        /// <summary>
        /// Enables hot-reload monitoring for the plugins folder.
        /// </summary>
        public void EnableHotReload()
        {
            if (Options == null)
            {
                Options = new DiscoveryOptions();
            }

            var pluginsFolder = Options.PluginsFolder;

            if (!Directory.Exists(pluginsFolder))
            {
                _logger?.LogWarning("Cannot enable hot-reload: plugins folder does not exist: {Folder}", pluginsFolder);
                return;
            }

            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = true;
                return;
            }

            _watcher = new FileSystemWatcher(pluginsFolder)
            {
                Filter = "*.dll",
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
                IncludeSubdirectories = true
            };

            _watcher.Changed += OnPluginFileChanged;
            _watcher.Created += OnPluginFileChanged;
            _watcher.Renamed += OnPluginFileRenamed;

            _watcher.EnableRaisingEvents = true;
            _logger?.LogInformation("Hot-reload enabled for plugins folder: {Folder}", pluginsFolder);
        }

        /// <summary>
        /// Disables hot-reload monitoring.
        /// </summary>
        public void DisableHotReload()
        {
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _logger?.LogInformation("Hot-reload disabled");
            }
        }

        private async void OnPluginFileChanged(object sender, FileSystemEventArgs e)
        {
            _logger?.LogInformation("Plugin file changed: {Path}", e.FullPath);

            // Wait a bit for the file to be fully written
            await Task.Delay(500);

            try
            {
                var adapters = await LoadPluginAsync(e.FullPath);
                OnPluginLoaded(new PluginLoadedEventArgs(e.FullPath, adapters, isReload: true));
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error reloading plugin: {Path}", e.FullPath);
            }
        }

        private async void OnPluginFileRenamed(object sender, RenamedEventArgs e)
        {
            _logger?.LogInformation("Plugin file renamed: {OldPath} -> {NewPath}", e.OldFullPath, e.FullPath);

            if (e.FullPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                await Task.Delay(500);

                try
                {
                    var adapters = await LoadPluginAsync(e.FullPath);
                    OnPluginLoaded(new PluginLoadedEventArgs(e.FullPath, adapters, isReload: false));
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error loading renamed plugin: {Path}", e.FullPath);
                }
            }
        }

        protected virtual void OnPluginLoaded(PluginLoadedEventArgs e)
        {
            PluginLoaded?.Invoke(this, e);
        }

        public bool Validate(AdapterDescriptor descriptor)
        {
            // Use same validation as AssemblyDiscoveryProvider
            return _assemblyScanner.Validate(descriptor);
        }

        /// <summary>
        /// Gets the adapters loaded from a specific plugin.
        /// </summary>
        public IReadOnlyList<AdapterDescriptor> GetPluginAdapters(string pluginPath)
        {
            if (_loadedPlugins.TryGetValue(pluginPath, out var adapters))
            {
                return adapters;
            }
            return new List<AdapterDescriptor>();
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
                    if (_watcher != null)
                    {
                        _watcher.EnableRaisingEvents = false;
                        _watcher.Changed -= OnPluginFileChanged;
                        _watcher.Created -= OnPluginFileChanged;
                        _watcher.Renamed -= OnPluginFileRenamed;
                        _watcher.Dispose();
                        _watcher = null;
                    }
                }

                _disposed = true;
            }
        }
    }
}
