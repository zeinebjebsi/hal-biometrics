using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Events;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IEventBus : IDisposable
    {
        IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : DeviceEvent;
        IDisposable Subscribe<TEvent>(Func<TEvent, Task> handler) where TEvent : DeviceEvent;
        IDisposable Subscribe<TEvent>(string deviceId, Action<TEvent> handler) where TEvent : DeviceEvent;
        IDisposable Subscribe<TEvent>(string deviceId, Func<TEvent, Task> handler) where TEvent : DeviceEvent;

        Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default) where TEvent : DeviceEvent;

        Task<OperationResult> StartListeningAsync(string deviceId, CancellationToken ct = default);
        Task<OperationResult> StopListeningAsync(string deviceId, CancellationToken ct = default);

        bool IsListening(string deviceId);
    }
}
