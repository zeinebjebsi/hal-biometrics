using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Events;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    public interface ISecurityDevice : IDevice
    {
        // Alarm Management
        Task<OperationResult> ArmAlarmAsync(CancellationToken ct = default);
        Task<OperationResult> DisarmAlarmAsync(CancellationToken ct = default);
        Task<OperationResult> AcknowledgeAlarmAsync(AlarmType alarmType, int doorId = 0, CancellationToken ct = default);
        Task<OperationResult<IEnumerable<AlarmEvent>>> GetActiveAlarmsAsync(CancellationToken ct = default);

        // Alarm History
        Task<OperationResult<IEnumerable<AlarmEvent>>> GetAlarmHistoryAsync(
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);

        // Auxiliary Outputs
        Task<OperationResult> SetAuxiliaryOutputAsync(int outputId, bool state, CancellationToken ct = default);
        Task<OperationResult<bool>> GetAuxiliaryOutputAsync(int outputId, CancellationToken ct = default);

        // Auxiliary Inputs
        Task<OperationResult<bool>> GetAuxiliaryInputAsync(int inputId, CancellationToken ct = default);
    }
}
