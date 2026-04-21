using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Events;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IAlarmService
    {
        Task<OperationResult<IEnumerable<AlarmEvent>>> GetActiveAlarmsAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult<IEnumerable<AlarmEvent>>> GetAlarmHistoryAsync(
            string deviceId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);

        Task<OperationResult> AcknowledgeAlarmAsync(
            string deviceId,
            AlarmType alarmType,
            int doorId = 0,
            CancellationToken ct = default);

        Task<OperationResult> AcknowledgeAllAlarmsAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult> ArmAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult> DisarmAsync(
            string deviceId,
            CancellationToken ct = default);
    }
}
