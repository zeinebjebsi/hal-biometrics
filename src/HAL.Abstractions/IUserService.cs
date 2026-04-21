using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IUserService
    {
        Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult<Person>> GetUserAsync(
            string deviceId,
            string userId,
            CancellationToken ct = default);

        Task<OperationResult> AddUserAsync(
            string deviceId,
            Person person,
            CancellationToken ct = default);

        Task<OperationResult> UpdateUserAsync(
            string deviceId,
            Person person,
            CancellationToken ct = default);

        Task<OperationResult> DeleteUserAsync(
            string deviceId,
            string userId,
            CancellationToken ct = default);

        Task<OperationResult> SyncUserAsync(
            Person person,
            IEnumerable<string> deviceIds,
            CancellationToken ct = default);

        Task<OperationResult> SetBiometricAsync(
            string deviceId,
            string userId,
            BiometricTemplate template,
            CancellationToken ct = default);

        Task<OperationResult<BiometricTemplate>> GetBiometricAsync(
            string deviceId,
            string userId,
            BiometricType type,
            int index = 0,
            CancellationToken ct = default);

        Task<OperationResult> DeleteBiometricAsync(
            string deviceId,
            string userId,
            BiometricType type,
            int index = 0,
            CancellationToken ct = default);
    }
}
