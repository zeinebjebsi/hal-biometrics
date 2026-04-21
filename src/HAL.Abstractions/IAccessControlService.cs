using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IAccessControlService
    {
        // Door Control
        Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(
            string deviceId,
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

        // Access Rules
        Task<OperationResult> SetAccessRuleAsync(
            string deviceId,
            AccessRule rule,
            CancellationToken ct = default);

        Task<OperationResult<AccessRule>> GetAccessRuleAsync(
            string deviceId,
            string userId,
            CancellationToken ct = default);

        Task<OperationResult> DeleteAccessRuleAsync(
            string deviceId,
            string userId,
            CancellationToken ct = default);

        // Time Zones
        Task<OperationResult<IEnumerable<AccessTimeZone>>> GetTimeZonesAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult> SetTimeZoneAsync(
            string deviceId,
            AccessTimeZone timeZone,
            CancellationToken ct = default);
    }
}
