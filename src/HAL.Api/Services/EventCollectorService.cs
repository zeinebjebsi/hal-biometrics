using System;
using System.Threading;
using HAL.Abstractions;

namespace HAL.Api.Services
{
    /// <summary>
    /// Service that collects events from devices via polling and publishes them to EventBus.
    /// Works for devices that don't support native real-time events.
    /// </summary>
    public class EventCollectorService : IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly Timer _pollingTimer;
        private readonly TimeSpan _pollingInterval;
        private bool _isRunning;
        private bool _disposed;

        public EventCollectorService(
            IEventBus eventBus,
            TimeSpan? pollingInterval = null)
        {
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _pollingInterval = pollingInterval ?? TimeSpan.FromSeconds(3);
            _pollingTimer = new Timer(OnPollingTick, null, Timeout.Infinite, Timeout.Infinite);
        }

        /// <summary>
        /// Starts the event collection service.
        /// </summary>
        public void Start()
        {
            if (_isRunning) return;
            
            _isRunning = true;
            _pollingTimer.Change(TimeSpan.Zero, _pollingInterval);
        }

        /// <summary>
        /// Stops the event collection service.
        /// </summary>
        public void Stop()
        {
            if (!_isRunning) return;
            
            _isRunning = false;
            _pollingTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }

        private void OnPollingTick(object state)
        {
            // Polling logic would go here
            // For now, this is a placeholder for future implementation
            // The actual polling is done via the bridge's event collection
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            Stop();
            _pollingTimer?.Dispose();
        }
    }
}
