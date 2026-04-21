using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Kernel.Events;
using HAL.Kernel.Results;

namespace HAL.Contracts
{
    /// <summary>
    /// Event bus for publishing and subscribing to device events.
    /// </summary>
    public interface IEventBus : IDisposable
    {
        /// <summary>
        /// Subscribe to events of a specific type from all devices.
        /// </summary>
        IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : DeviceEvent;

        /// <summary>
        /// Subscribe to events of a specific type from all devices (async handler).
        /// </summary>
        IDisposable Subscribe<TEvent>(Func<TEvent, Task> handler) where TEvent : DeviceEvent;

        /// <summary>
        /// Subscribe to events of a specific type from a specific device.
        /// </summary>
        IDisposable Subscribe<TEvent>(string deviceId, Action<TEvent> handler) where TEvent : DeviceEvent;

        /// <summary>
        /// Subscribe to events of a specific type from a specific device (async handler).
        /// </summary>
        IDisposable Subscribe<TEvent>(string deviceId, Func<TEvent, Task> handler) where TEvent : DeviceEvent;

        /// <summary>
        /// Publish an event to all subscribers.
        /// </summary>
        Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default) where TEvent : DeviceEvent;

        /// <summary>
        /// Start listening for real-time events from a device.
        /// </summary>
        Task<OperationResult> StartListeningAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Stop listening for real-time events from a device.
        /// </summary>
        Task<OperationResult> StopListeningAsync(string deviceId, CancellationToken ct = default);

        /// <summary>
        /// Check if currently listening to events from a device.
        /// </summary>
        bool IsListening(string deviceId);
    }
}
