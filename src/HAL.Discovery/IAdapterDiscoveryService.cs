using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Discovery.Events;
using HAL.Discovery.Models;

namespace HAL.Discovery
{
    /// <summary>
    /// Service for discovering and managing HAL adapters.
    /// Supports multiple discovery mechanisms: config files, assembly scanning, and plugin loading.
    /// </summary>
    public interface IAdapterDiscoveryService : IDisposable
    {
        /// <summary>
        /// Event raised when an adapter is discovered.
        /// </summary>
        event EventHandler<AdapterDiscoveredEventArgs> AdapterDiscovered;

        /// <summary>
        /// Event raised when discovery starts.
        /// </summary>
        event EventHandler<DiscoveryStartedEventArgs> DiscoveryStarted;

        /// <summary>
        /// Event raised when discovery completes.
        /// </summary>
        event EventHandler<DiscoveryCompletedEventArgs> DiscoveryCompleted;

        /// <summary>
        /// Event raised when a plugin is loaded or reloaded.
        /// </summary>
        event EventHandler<PluginLoadedEventArgs> PluginLoaded;

        /// <summary>
        /// Gets the list of discovered adapters.
        /// </summary>
        IReadOnlyList<AdapterDescriptor> DiscoveredAdapters { get; }

        /// <summary>
        /// Gets the discovery options.
        /// </summary>
        DiscoveryOptions Options { get; }

        /// <summary>
        /// Gets whether hot-reload is currently enabled.
        /// </summary>
        bool IsHotReloadEnabled { get; }

        /// <summary>
        /// Discovers adapters using all enabled mechanisms.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The discovery result containing all found adapters.</returns>
        Task<DiscoveryResult> DiscoverAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Discovers adapters using the specified mechanisms.
        /// </summary>
        /// <param name="mechanism">The discovery mechanisms to use.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The discovery result containing all found adapters.</returns>
        Task<DiscoveryResult> DiscoverAsync(DiscoveryMechanism mechanism, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets a discovered adapter by vendor name.
        /// </summary>
        /// <param name="vendorName">The vendor name.</param>
        /// <returns>The adapter descriptor, or null if not found.</returns>
        AdapterDescriptor GetAdapter(string vendorName);

        /// <summary>
        /// Gets all adapters that support a specific capability.
        /// </summary>
        /// <param name="capabilityId">The capability ID (e.g., "attendance.read").</param>
        /// <returns>List of adapters supporting the capability.</returns>
        IReadOnlyList<AdapterDescriptor> GetAdaptersByCapability(string capabilityId);

        /// <summary>
        /// Enables hot-reload monitoring for the plugins folder.
        /// </summary>
        void EnableHotReload();

        /// <summary>
        /// Disables hot-reload monitoring.
        /// </summary>
        void DisableHotReload();

        /// <summary>
        /// Refreshes the adapter list by running discovery again.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        Task<DiscoveryResult> RefreshAsync(CancellationToken cancellationToken = default);
    }
}
