using System.Collections.Generic;

namespace HAL.Runtime.Adapters
{
    /// <summary>
    /// Interface for selecting the appropriate adapter vendor based on connection options.
    /// Implements the Strategy pattern for runtime adapter selection.
    /// </summary>
    public interface IAdapterSelector
    {
        /// <summary>
        /// Selects the actual vendor name to use based on the requested vendor and options.
        /// </summary>
        /// <param name="vendorName">The requested vendor name (e.g., "Hikvision")</param>
        /// <param name="options">Connection options that may contain adapter selection flags</param>
        /// <returns>The actual vendor name to use (e.g., "HikvisionWeb" or "HikvisionNative")</returns>
        string SelectVendor(string vendorName, Dictionary<string, object> options);
    }
}
