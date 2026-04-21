using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Extensions.AccessControl.Models;
using HAL.Kernel.Results;

namespace HAL.Extensions.AccessControl.Interfaces
{
    /// <summary>
    /// Interface for devices that support access control operations.
    /// </summary>
    public interface IAccessControlDevice
    {
        Task<OperationResult<IEnumerable<Door>>> GetDoorsAsync(CancellationToken ct = default);
        Task<OperationResult> OpenDoorAsync(int doorId, int delaySeconds = 5, CancellationToken ct = default);
        Task<OperationResult> LockDoorAsync(int doorId, CancellationToken ct = default);
        Task<OperationResult> UnlockDoorAsync(int doorId, CancellationToken ct = default);

        Task<OperationResult<IEnumerable<AccessRule>>> GetAccessRulesAsync(CancellationToken ct = default);
        Task<OperationResult> SetAccessRuleAsync(AccessRule rule, CancellationToken ct = default);
        Task<OperationResult> DeleteAccessRuleAsync(string userId, CancellationToken ct = default);

        Task<OperationResult<IEnumerable<AccessTimeZone>>> GetTimeZonesAsync(CancellationToken ct = default);
        Task<OperationResult> SetTimeZoneAsync(AccessTimeZone timeZone, CancellationToken ct = default);
    }
}
