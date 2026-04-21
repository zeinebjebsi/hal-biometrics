using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Events;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    public interface IRealTimeDevice : IDevice
    {
        bool IsListening { get; }

        Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default);
        Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default);

        event EventHandler<AttendanceEvent> OnAttendance;
        event EventHandler<AccessEvent> OnAccess;
        event EventHandler<AlarmEvent> OnAlarm;
        event EventHandler<DoorEvent> OnDoor;
        event EventHandler<ConnectionEvent> OnConnection;
    }
}
