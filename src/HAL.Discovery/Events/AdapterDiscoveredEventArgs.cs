using System;
using HAL.Discovery.Models;

namespace HAL.Discovery.Events
{
    /// <summary>
    /// Event arguments for when an adapter is discovered.
    /// </summary>
    public class AdapterDiscoveredEventArgs : EventArgs
    {
        /// <summary>
        /// Gets the descriptor of the discovered adapter.
        /// </summary>
        public AdapterDescriptor Descriptor { get; }

        /// <summary>
        /// Gets the discovery mechanism that found this adapter.
        /// </summary>
        public DiscoveryMechanism Mechanism { get; }

        /// <summary>
        /// Gets whether this is a replacement for an existing adapter.
        /// </summary>
        public bool IsReplacement { get; }

        /// <summary>
        /// Gets the vendor name of the replaced adapter (if IsReplacement is true).
        /// </summary>
        public string ReplacedVendor { get; }

        /// <summary>
        /// Creates a new AdapterDiscoveredEventArgs.
        /// </summary>
        public AdapterDiscoveredEventArgs(AdapterDescriptor descriptor, DiscoveryMechanism mechanism)
        {
            Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
            Mechanism = mechanism;
        }

        /// <summary>
        /// Creates a new AdapterDiscoveredEventArgs for a replacement.
        /// </summary>
        public AdapterDiscoveredEventArgs(AdapterDescriptor descriptor, DiscoveryMechanism mechanism, string replacedVendor)
            : this(descriptor, mechanism)
        {
            IsReplacement = true;
            ReplacedVendor = replacedVendor;
        }
    }
}
