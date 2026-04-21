using System;
using System.Collections.Generic;
using HAL.Discovery.Models;

namespace HAL.Discovery.Events
{
    /// <summary>
    /// Event arguments for when a plugin is loaded or reloaded.
    /// </summary>
    public class PluginLoadedEventArgs : EventArgs
    {
        /// <summary>
        /// Gets the path to the plugin assembly.
        /// </summary>
        public string PluginPath { get; }

        /// <summary>
        /// Gets the adapters discovered in the plugin.
        /// </summary>
        public IReadOnlyList<AdapterDescriptor> Adapters { get; }

        /// <summary>
        /// Gets whether this is a reload (hot-reload) event.
        /// </summary>
        public bool IsReload { get; }

        /// <summary>
        /// Gets the timestamp when the plugin was loaded.
        /// </summary>
        public DateTime LoadedAt { get; }

        /// <summary>
        /// Gets whether the plugin was loaded successfully.
        /// </summary>
        public bool Success { get; }

        /// <summary>
        /// Gets the error message if loading failed.
        /// </summary>
        public string ErrorMessage { get; }

        /// <summary>
        /// Creates a successful PluginLoadedEventArgs.
        /// </summary>
        public PluginLoadedEventArgs(string pluginPath, IReadOnlyList<AdapterDescriptor> adapters, bool isReload = false)
        {
            PluginPath = pluginPath ?? throw new ArgumentNullException(nameof(pluginPath));
            Adapters = adapters ?? new List<AdapterDescriptor>();
            IsReload = isReload;
            Success = true;
            LoadedAt = DateTime.UtcNow;
        }

        /// <summary>
        /// Creates a failed PluginLoadedEventArgs.
        /// </summary>
        public PluginLoadedEventArgs(string pluginPath, string errorMessage, bool isReload = false)
        {
            PluginPath = pluginPath ?? throw new ArgumentNullException(nameof(pluginPath));
            Adapters = new List<AdapterDescriptor>();
            IsReload = isReload;
            Success = false;
            ErrorMessage = errorMessage;
            LoadedAt = DateTime.UtcNow;
        }
    }
}
