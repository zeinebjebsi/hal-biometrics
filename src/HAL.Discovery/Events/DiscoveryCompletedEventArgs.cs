using System;
using HAL.Discovery.Models;

namespace HAL.Discovery.Events
{
    /// <summary>
    /// Event arguments for when discovery completes.
    /// </summary>
    public class DiscoveryCompletedEventArgs : EventArgs
    {
        /// <summary>
        /// Gets the discovery result.
        /// </summary>
        public DiscoveryResult Result { get; }

        /// <summary>
        /// Gets the timestamp when discovery completed.
        /// </summary>
        public DateTime CompletedAt { get; }

        /// <summary>
        /// Creates a new DiscoveryCompletedEventArgs.
        /// </summary>
        public DiscoveryCompletedEventArgs(DiscoveryResult result)
        {
            Result = result ?? throw new ArgumentNullException(nameof(result));
            CompletedAt = DateTime.UtcNow;
        }
    }
}
