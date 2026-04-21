using System;
using System.Collections.Generic;
using HAL.Runtime.Adapters;

namespace HAL.Api.Adapters
{
    /// <summary>
    /// Implementation of IAdapterSelector that routes vendor names to specific adapter implementations.
    /// For Hikvision devices, selects between Web (HTTP/ISAPI) and Native (SDK) adapters based on useNativeSdk option.
    /// </summary>
    public class AdapterSelector : IAdapterSelector
    {
        /// <summary>
        /// Selects the actual vendor name to use based on the requested vendor and options.
        /// </summary>
        /// <param name="vendorName">The requested vendor name (e.g., "Hikvision")</param>
        /// <param name="options">Connection options that may contain adapter selection flags</param>
        /// <returns>The actual vendor name to use (e.g., "HikvisionWeb" or "HikvisionNative")</returns>
        public string SelectVendor(string vendorName, Dictionary<string, object> options)
        {
            if (string.IsNullOrEmpty(vendorName))
                return vendorName;

            // Hikvision adapter selection logic
            if (vendorName.Equals("Hikvision", StringComparison.OrdinalIgnoreCase))
            {
                // Check for real-time mode first (highest priority)
                var useRealTime = options != null
                    && options.TryGetValue("useRealTime", out var rt)
                    && rt is bool rtb && rtb;

                if (useRealTime)
                    return "HikvisionPush";

                // Check for native SDK mode
                var useNative = options != null
                    && options.TryGetValue("useNativeSdk", out var v)
                    && v is bool b && b;

                return useNative ? "HikvisionNative" : "HikvisionWeb";
            }

            // For other vendors, return as-is
            return vendorName;
        }
    }
}
