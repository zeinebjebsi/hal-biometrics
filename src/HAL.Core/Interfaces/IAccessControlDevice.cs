using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    public interface IAccessControlDevice : IDevice
    {
        // Door Control
        Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(CancellationToken ct = default);
        Task<OperationResult<Door>> GetDoorAsync(int doorId, CancellationToken ct = default);
        Task<OperationResult> OpenDoorAsync(int doorId, int delaySeconds = 5, CancellationToken ct = default);
        Task<OperationResult> LockDoorAsync(int doorId, CancellationToken ct = default);
        Task<OperationResult> UnlockDoorAsync(int doorId, CancellationToken ct = default);
        Task<OperationResult> SetDoorConfigAsync(Door door, CancellationToken ct = default);

        // Access Rules
        Task<OperationResult> SetAccessRuleAsync(AccessRule rule, CancellationToken ct = default);
        Task<OperationResult<AccessRule>> GetAccessRuleAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> DeleteAccessRuleAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> DeleteAllAccessRulesAsync(CancellationToken ct = default);

        // Time Zones
        Task<OperationResult<IEnumerable<AccessTimeZone>>> GetTimeZonesAsync(CancellationToken ct = default);
        Task<OperationResult> SetTimeZoneAsync(AccessTimeZone timeZone, CancellationToken ct = default);
        Task<OperationResult> DeleteTimeZoneAsync(int timeZoneId, CancellationToken ct = default);

        // First Card Unlock
        Task<OperationResult> EnableFirstCardUnlockAsync(int doorId, string userId, CancellationToken ct = default);
        Task<OperationResult> DisableFirstCardUnlockAsync(int doorId, CancellationToken ct = default);
    }
}
