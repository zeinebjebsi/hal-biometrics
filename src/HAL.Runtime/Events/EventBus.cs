using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Events;
using HAL.Core.Interfaces;
using HAL.Core.Results;
using HAL.Runtime.Adapters;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Events
{
    public class EventBus : IEventBus
    {
        private readonly ConnectionManager _connectionManager;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<Type, List<Subscription>> _subscriptions;
        private readonly ConcurrentDictionary<string, List<Subscription>> _deviceSubscriptions;
        private readonly ConcurrentDictionary<string, bool> _listeningDevices;
        private readonly SynchronizationContext _syncContext;
        private bool _disposed;

        public EventBus(ConnectionManager connectionManager, ILogger<EventBus> logger = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _logger = logger;
            _subscriptions = new ConcurrentDictionary<Type, List<Subscription>>();
            _deviceSubscriptions = new ConcurrentDictionary<string, List<Subscription>>();
            _listeningDevices = new ConcurrentDictionary<string, bool>();
            _syncContext = SynchronizationContext.Current;
        }

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : DeviceEvent
        {
            return Subscribe<TEvent>(null, handler);
        }

        public IDisposable Subscribe<TEvent>(Func<TEvent, Task> handler) where TEvent : DeviceEvent
        {
            return Subscribe<TEvent>(null, handler);
        }

        public IDisposable Subscribe<TEvent>(string deviceId, Action<TEvent> handler) where TEvent : DeviceEvent
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));

            var subscription = new Subscription
            {
                EventType = typeof(TEvent),
                DeviceId = deviceId,
                SyncHandler = obj => handler((TEvent)obj)
            };

            AddSubscription(subscription, deviceId);

            return new SubscriptionToken(() => RemoveSubscription(subscription, deviceId));
        }

        public IDisposable Subscribe<TEvent>(string deviceId, Func<TEvent, Task> handler) where TEvent : DeviceEvent
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));

            var subscription = new Subscription
            {
                EventType = typeof(TEvent),
                DeviceId = deviceId,
                AsyncHandler = obj => handler((TEvent)obj)
            };

            AddSubscription(subscription, deviceId);

            return new SubscriptionToken(() => RemoveSubscription(subscription, deviceId));
        }

        public async Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default) where TEvent : DeviceEvent
        {
            if (@event == null)
                throw new ArgumentNullException(nameof(@event));

            var eventType = typeof(TEvent);
            var tasks = new List<Task>();

            // Global subscriptions
            if (_subscriptions.TryGetValue(eventType, out var globalSubs))
            {
                foreach (var sub in globalSubs.ToArray())
                {
                    tasks.Add(InvokeHandler(sub, @event));
                }
            }

            // Device-specific subscriptions
            if (!string.IsNullOrEmpty(@event.DeviceId) &&
                _deviceSubscriptions.TryGetValue(@event.DeviceId, out var deviceSubs))
            {
                foreach (var sub in deviceSubs.ToArray())
                {
                    if (sub.EventType == eventType || sub.EventType.IsAssignableFrom(eventType))
                    {
                        tasks.Add(InvokeHandler(sub, @event));
                    }
                }
            }

            if (tasks.Count > 0)
            {
                await Task.WhenAll(tasks);
            }
        }

        public async Task<OperationResult> StartListeningAsync(string deviceId, CancellationToken ct = default)
        {
            if (_listeningDevices.ContainsKey(deviceId))
                return OperationResult.Ok();

            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter == null)
                return OperationResult.Fail($"Device not found: {deviceId}");

            _logger?.LogInformation("StartListeningAsync: deviceId={DeviceId}, adapter type={AdapterType}", deviceId, adapter.GetType().Name);

            // Handle DynamicAdapter (config-based adapters)
            if (adapter is DynamicAdapter dynamicAdapter)
            {
                dynamicAdapter.OnAttendance += async (s, e) => await PublishAsync(e, ct);
                dynamicAdapter.OnAccess += async (s, e) => await PublishAsync(e, ct);
                dynamicAdapter.OnAlarm += async (s, e) => await PublishAsync(e, ct);
                dynamicAdapter.OnDoor += async (s, e) => await PublishAsync(e, ct);
                dynamicAdapter.OnConnection += async (s, e) => await PublishAsync(e, ct);

                if (adapter is IRealTimeDevice realTimeDevice)
                {
                    var result = await realTimeDevice.StartRealTimeEventsAsync(ct);
                    if (result.Success)
                    {
                        _listeningDevices[deviceId] = true;
                        _logger?.LogInformation("Started listening to events from {DeviceId} (DynamicAdapter)", deviceId);
                    }
                    return result;
                }
            }

            // Handle typed adapters that implement IRealTimeDevice (e.g., ZKTecoAdapter, HikvisionAdapter)
            if (adapter is IRealTimeDevice typedRealTimeDevice)
            {
                // Subscribe to device events - events are defined on IRealTimeDevice interface
                typedRealTimeDevice.OnAttendance += async (s, e) => await PublishAsync(e, ct);
                typedRealTimeDevice.OnAccess += async (s, e) => await PublishAsync(e, ct);
                typedRealTimeDevice.OnAlarm += async (s, e) => await PublishAsync(e, ct);
                typedRealTimeDevice.OnDoor += async (s, e) => await PublishAsync(e, ct);
                typedRealTimeDevice.OnConnection += async (s, e) => await PublishAsync(e, ct);

                var result = await typedRealTimeDevice.StartRealTimeEventsAsync(ct);
                if (result.Success)
                {
                    _listeningDevices[deviceId] = true;
                    _logger?.LogInformation("Started listening to events from {DeviceId} (Typed adapter: {AdapterType})", deviceId, adapter.GetType().Name);
                }
                else
                {
                    _logger?.LogWarning("Failed to start real-time events for {DeviceId}: {Error}", deviceId, result.ErrorMessage);
                }
                return result;
            }

            _logger?.LogWarning("Device {DeviceId} (type: {AdapterType}) does not support real-time events", deviceId, adapter.GetType().Name);
            return OperationResult.Fail("Device does not support real-time events");
        }

        public async Task<OperationResult> StopListeningAsync(string deviceId, CancellationToken ct = default)
        {
            if (!_listeningDevices.TryRemove(deviceId, out _))
                return OperationResult.Ok();

            var adapter = _connectionManager.GetDevice(deviceId);
            if (adapter is IRealTimeDevice realTimeDevice)
            {
                var result = await realTimeDevice.StopRealTimeEventsAsync(ct);
                _logger?.LogInformation("Stopped listening to events from {DeviceId}", deviceId);
                return result;
            }

            return OperationResult.Ok();
        }

        public bool IsListening(string deviceId)
        {
            return _listeningDevices.ContainsKey(deviceId);
        }

        private void AddSubscription(Subscription subscription, string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId))
            {
                var list = _subscriptions.GetOrAdd(subscription.EventType, _ => new List<Subscription>());
                lock (list)
                {
                    list.Add(subscription);
                }
            }
            else
            {
                var list = _deviceSubscriptions.GetOrAdd(deviceId, _ => new List<Subscription>());
                lock (list)
                {
                    list.Add(subscription);
                }
            }
        }

        private void RemoveSubscription(Subscription subscription, string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId))
            {
                if (_subscriptions.TryGetValue(subscription.EventType, out var list))
                {
                    lock (list)
                    {
                        list.Remove(subscription);
                    }
                }
            }
            else
            {
                if (_deviceSubscriptions.TryGetValue(deviceId, out var list))
                {
                    lock (list)
                    {
                        list.Remove(subscription);
                    }
                }
            }
        }

        private async Task InvokeHandler(Subscription subscription, DeviceEvent @event)
        {
            try
            {
                if (subscription.AsyncHandler != null)
                {
                    await subscription.AsyncHandler(@event);
                }
                else if (subscription.SyncHandler != null)
                {
                    if (_syncContext != null)
                    {
                        _syncContext.Post(_ => subscription.SyncHandler(@event), null);
                    }
                    else
                    {
                        subscription.SyncHandler(@event);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error invoking event handler for {EventType}", @event.GetType().Name);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;

            foreach (var deviceId in _listeningDevices.Keys)
            {
                StopListeningAsync(deviceId).Wait();
            }

            _subscriptions.Clear();
            _deviceSubscriptions.Clear();
            _listeningDevices.Clear();

            _disposed = true;
        }

        private class Subscription
        {
            public Type EventType { get; set; }
            public string DeviceId { get; set; }
            public Action<object> SyncHandler { get; set; }
            public Func<object, Task> AsyncHandler { get; set; }
        }

        private class SubscriptionToken : IDisposable
        {
            private readonly Action _unsubscribe;
            private bool _disposed;

            public SubscriptionToken(Action unsubscribe)
            {
                _unsubscribe = unsubscribe;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _unsubscribe?.Invoke();
                _disposed = true;
            }
        }
    }
}
