using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Discovery.Models;

namespace HAL.Discovery.Providers
{
    /// <summary>
    /// Interface for adapter discovery providers.
    /// Each provider implements a specific discovery mechanism.
    /// </summary>
    public interface IDiscoveryProvider
    {
        /// <summary>
        /// Gets the discovery mechanism this provider implements.
        /// </summary>
        DiscoveryMechanism Mechanism { get; }

        /// <summary>
        /// Gets or sets the discovery options.
        /// </summary>
        DiscoveryOptions Options { get; set; }

        /// <summary>
        /// Discovers adapters using this provider's mechanism.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>List of discovered adapter descriptors.</returns>
        Task<IEnumerable<AdapterDescriptor>> DiscoverAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Validates a discovered adapter descriptor.
        /// </summary>
        /// <param name="descriptor">The adapter descriptor to validate.</param>
        /// <returns>True if the adapter is valid; otherwise false.</returns>
        bool Validate(AdapterDescriptor descriptor);
    }
}
