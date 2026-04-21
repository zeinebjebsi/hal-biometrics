using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IDoorService
    {
        Task<OperationResult<IEnumerable<Door>>> GetAllDoorsAsync(CancellationToken ct = default);

        Task<OperationResult<Door>> GetDoorAsync(
            string deviceId,
            int doorId,
            CancellationToken ct = default);

        Task<OperationResult<DoorState>> GetDoorStateAsync(
            string deviceId,
            int doorId,
            CancellationToken ct = default);

        Task<OperationResult> OpenDoorAsync(
            string deviceId,
            int doorId,
            int delaySeconds = 5,
            CancellationToken ct = default);

        Task<OperationResult> LockDoorAsync(
            string deviceId,
            int doorId,
            CancellationToken ct = default);

        Task<OperationResult> UnlockDoorAsync(
            string deviceId,
            int doorId,
            CancellationToken ct = default);

        Task<OperationResult> OpenAllDoorsAsync(
            string deviceId,
            int delaySeconds = 5,
            CancellationToken ct = default);

        Task<OperationResult> LockAllDoorsAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult> SetDoorConfigAsync(
            string deviceId,
            Door door,
            CancellationToken ct = default);
    }
}
