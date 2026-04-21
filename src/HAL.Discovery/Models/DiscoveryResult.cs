using System;
using System.Collections.Generic;

namespace HAL.Discovery.Models
{
    /// <summary>
    /// Contains the results of an adapter discovery operation.
    /// </summary>
    public class DiscoveryResult
    {
        /// <summary>
        /// Gets or sets the list of discovered adapters.
        /// </summary>
        public List<AdapterDescriptor> Adapters { get; set; } = new List<AdapterDescriptor>();

        /// <summary>
        /// Gets or sets the discovery mechanisms that were used.
        /// </summary>
        public DiscoveryMechanism MechanismsUsed { get; set; }

        /// <summary>
        /// Gets or sets whether the discovery operation completed successfully.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// Gets or sets any errors that occurred during discovery.
        /// </summary>
        public List<DiscoveryError> Errors { get; set; } = new List<DiscoveryError>();

        /// <summary>
        /// Gets or sets the timestamp when discovery started.
        /// </summary>
        public DateTime StartedAt { get; set; }

        /// <summary>
        /// Gets or sets the timestamp when discovery completed.
        /// </summary>
        public DateTime CompletedAt { get; set; }

        /// <summary>
        /// Gets the duration of the discovery operation.
        /// </summary>
        public TimeSpan Duration => CompletedAt - StartedAt;

        /// <summary>
        /// Gets the count of valid adapters discovered.
        /// </summary>
        public int ValidAdapterCount
        {
            get
            {
                int count = 0;
                foreach (var adapter in Adapters)
                {
                    if (adapter.IsValid)
                        count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Creates a successful discovery result.
        /// </summary>
        public static DiscoveryResult Successful(List<AdapterDescriptor> adapters, DiscoveryMechanism mechanisms)
        {
            return new DiscoveryResult
            {
                Adapters = adapters ?? new List<AdapterDescriptor>(),
                MechanismsUsed = mechanisms,
                Success = true,
                CompletedAt = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Creates a failed discovery result.
        /// </summary>
        public static DiscoveryResult Failed(string errorMessage, DiscoveryMechanism mechanisms)
        {
            return new DiscoveryResult
            {
                MechanismsUsed = mechanisms,
                Success = false,
                Errors = new List<DiscoveryError>
                {
                    new DiscoveryError { Message = errorMessage }
                },
                CompletedAt = DateTime.UtcNow
            };
        }
    }

    /// <summary>
    /// Represents an error that occurred during discovery.
    /// </summary>
    public class DiscoveryError
    {
        /// <summary>
        /// Gets or sets the error message.
        /// </summary>
        public string Message { get; set; }

        /// <summary>
        /// Gets or sets the discovery mechanism where the error occurred.
        /// </summary>
        public DiscoveryMechanism Mechanism { get; set; }

        /// <summary>
        /// Gets or sets the source path (file or assembly) where the error occurred.
        /// </summary>
        public string SourcePath { get; set; }

        /// <summary>
        /// Gets or sets the exception that caused the error (if any).
        /// </summary>
        public Exception Exception { get; set; }

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(SourcePath))
                return $"[{Mechanism}] {SourcePath}: {Message}";
            return $"[{Mechanism}] {Message}";
        }
    }
}
