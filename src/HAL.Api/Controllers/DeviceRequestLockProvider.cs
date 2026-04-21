using System;
using System.Collections.Concurrent;
using System.Threading;

namespace HAL.Api.Controllers
{
    internal static class DeviceRequestLockProvider
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        public static SemaphoreSlim ForDevice(string deviceId)
        {
            return Locks.GetOrAdd(deviceId ?? string.Empty, _ => new SemaphoreSlim(1, 1));
        }
    }
}
