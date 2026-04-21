using System;
using HAL.Discovery.Models;

namespace HAL.Discovery.Events
{
    /// <summary>
    /// Event arguments for when discovery starts.
    /// </summary>
    public class DiscoveryStartedEventArgs : EventArgs
    {
        /// <summary>
        /// Gets the discovery mechanisms being used.
        /// </summary>
        public DiscoveryMechanism Mechanisms { get; }

        /// <summary>
        /// Gets the adapters folder being scanned.
        /// </summary>
        public string AdaptersFolder { get; }

        /// <summary>
        /// Gets the plugins folder being scanned.
        /// </summary>
        public string PluginsFolder { get; }

        /// <summary>
        /// Gets the timestamp when discovery started.
        /// </summary>
        public DateTime StartedAt { get; }

        /// <summary>
        /// Creates a new DiscoveryStartedEventArgs.
        /// </summary>
        public DiscoveryStartedEventArgs(DiscoveryMechanism mechanisms, string adaptersFolder, string pluginsFolder)
        {
            Mechanisms = mechanisms;
            AdaptersFolder = adaptersFolder;
            PluginsFolder = pluginsFolder;
            StartedAt = DateTime.UtcNow;
        }
    }
}
