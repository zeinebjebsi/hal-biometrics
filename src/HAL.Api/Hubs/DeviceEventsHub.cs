using System;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Api.Models;
using HAL.Core.Events;
using Microsoft.AspNet.SignalR;
using Microsoft.AspNet.SignalR.Hubs;

namespace HAL.Api.Hubs
{
    /// <summary>
    /// SignalR hub for real-time device events (Legacy ASP.NET SignalR)
    /// </summary>
    [HubName("deviceEvents")]
    public class DeviceEventsHub : Hub
    {
        private readonly IEventBus _eventBus;

        public DeviceEventsHub(IEventBus eventBus)
        {
            _eventBus = eventBus;
        }

        /// <summary>
        /// Subscribe to events from a specific device
        /// </summary>
        public async Task SubscribeToDevice(string deviceId)
        {
            await Groups.Add(Context.ConnectionId, deviceId);
            await Groups.Add(Context.ConnectionId, "all");
        }

        /// <summary>
        /// Unsubscribe from a device
        /// </summary>
        public async Task UnsubscribeFromDevice(string deviceId)
        {
            await Groups.Remove(Context.ConnectionId, deviceId);
        }

        /// <summary>
        /// Subscribe to all device events
        /// </summary>
        public async Task SubscribeToAll()
        {
            await Groups.Add(Context.ConnectionId, "all");
        }

        public override Task OnConnected()
        {
            return base.OnConnected();
        }

        public override Task OnDisconnected(bool stopCalled)
        {
            return base.OnDisconnected(stopCalled);
        }
    }

    /// <summary>
    /// Service to broadcast events to SignalR clients
    /// </summary>
    public class EventBroadcaster : IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IHubContext _hubContext;
        private readonly IAuditLogger _auditLogger;
        private IDisposable _attendanceSubscription;
        private IDisposable _accessSubscription;
        private IDisposable _doorSubscription;
        private IDisposable _alarmSubscription;
        private IDisposable _connectionSubscription;

        public EventBroadcaster(IEventBus eventBus, IAuditLogger auditLogger)
        {
            _eventBus = eventBus;
            _auditLogger = auditLogger;
            _hubContext = GlobalHost.ConnectionManager.GetHubContext<DeviceEventsHub>();

            SubscribeToEvents();
        }

        private void SubscribeToEvents()
        {
            _attendanceSubscription = _eventBus.Subscribe<AttendanceEvent>(OnAttendanceEvent);
            _accessSubscription = _eventBus.Subscribe<AccessEvent>(OnAccessEvent);
            _doorSubscription = _eventBus.Subscribe<DoorEvent>(OnDoorEvent);
            _alarmSubscription = _eventBus.Subscribe<AlarmEvent>(OnAlarmEvent);
            _connectionSubscription = _eventBus.Subscribe<ConnectionEvent>(OnConnectionEvent);
        }

        private void OnAttendanceEvent(AttendanceEvent evt)
        {
            _ = _auditLogger.LogAsync(new AuditEntry
            {
                Timestamp = DateTime.UtcNow,
                DeviceId = evt.DeviceId,
                UserId = evt.UserId,
                OperationType = evt.State == HAL.Core.Enums.AttendanceState.CheckIn
                    ? AuditOperationType.AccessGranted
                    : AuditOperationType.Custom,
                CustomOperationType = evt.State == HAL.Core.Enums.AttendanceState.CheckIn ? "CheckIn" : "CheckOut",
                Description = $"User {evt.UserId} - {evt.VerifyMode}",
                Success = true
            });

            var message = new EventMessage
            {
                EventType = "attendance",
                DeviceId = evt.DeviceId,
                Timestamp = evt.Timestamp,
                Data = new
                {
                    evt.UserId,
                    VerifyMode = evt.VerifyMode.ToString(),
                    State = evt.State.ToString(),
                    evt.DoorId,
                    evt.IsValid
                }
            };

            BroadcastEvent(evt.DeviceId, message);
        }

        private void OnAccessEvent(AccessEvent evt)
        {
            var message = new EventMessage
            {
                EventType = "access",
                DeviceId = evt.DeviceId,
                Timestamp = evt.Timestamp,
                Data = new
                {
                    evt.UserId,
                    evt.DoorId,
                    evt.Granted,
                    VerifyMode = evt.VerifyMode.ToString(),
                    evt.DenyReason,
                    evt.CardNumber
                }
            };

            BroadcastEvent(evt.DeviceId, message);
        }

        private void OnDoorEvent(DoorEvent evt)
        {
            var message = new EventMessage
            {
                EventType = "door",
                DeviceId = evt.DeviceId,
                Timestamp = evt.Timestamp,
                Data = new
                {
                    evt.DoorId,
                    PreviousState = evt.PreviousState.ToString(),
                    CurrentState = evt.CurrentState.ToString(),
                    evt.UserId
                }
            };

            BroadcastEvent(evt.DeviceId, message);
        }

        private void OnAlarmEvent(AlarmEvent evt)
        {
            var message = new EventMessage
            {
                EventType = "alarm",
                DeviceId = evt.DeviceId,
                Timestamp = evt.Timestamp,
                Data = new
                {
                    AlarmType = evt.AlarmType.ToString(),
                    evt.DoorId,
                    evt.UserId,
                    evt.IsActive,
                    evt.Description
                }
            };

            BroadcastEvent(evt.DeviceId, message);
        }

        private void OnConnectionEvent(ConnectionEvent evt)
        {
            var isConnected = evt.CurrentStatus == HAL.Core.Enums.DeviceStatus.Connected;
            _ = _auditLogger.LogAsync(new AuditEntry
            {
                Timestamp = DateTime.UtcNow,
                DeviceId = evt.DeviceId,
                OperationType = isConnected ? AuditOperationType.Connect : AuditOperationType.Disconnect,
                Description = $"Device {(isConnected ? "connected" : "disconnected")}: {evt.ErrorMessage ?? string.Empty}",
                Success = isConnected
            });

            var message = new EventMessage
            {
                EventType = "connection",
                DeviceId = evt.DeviceId,
                Timestamp = evt.Timestamp,
                Data = new
                {
                    PreviousStatus = evt.PreviousStatus.ToString(),
                    CurrentStatus = evt.CurrentStatus.ToString(),
                    evt.ErrorMessage
                }
            };

            BroadcastEvent(evt.DeviceId, message);
        }

        private void BroadcastEvent(string deviceId, EventMessage message)
        {
            // Broadcast to device-specific group
            if (!string.IsNullOrEmpty(deviceId))
            {
                _hubContext.Clients.Group(deviceId).onEvent(message);
            }

            // Broadcast to all subscribers
            _hubContext.Clients.Group("all").onEvent(message);
        }

        public void Dispose()
        {
            _attendanceSubscription?.Dispose();
            _accessSubscription?.Dispose();
            _doorSubscription?.Dispose();
            _alarmSubscription?.Dispose();
            _connectionSubscription?.Dispose();
        }
    }
}
