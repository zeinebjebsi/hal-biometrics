using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Extensions.Attendance.Enums;
using HAL.Extensions.Attendance.Models;
using HAL.Kernel.Results;

namespace HAL.Extensions.Attendance.Interfaces
{
    /// <summary>
    /// Interface for devices that support biometric enrollment.
    /// </summary>
    public interface IEnrollmentDevice
    {
        Task<OperationResult<IEnumerable<BiometricTemplate>>> GetBiometricsAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> SetBiometricAsync(BiometricTemplate template, CancellationToken ct = default);
        Task<OperationResult> DeleteBiometricAsync(string userId, BiometricType type, int index = -1, CancellationToken ct = default);

        Task<OperationResult> StartEnrollmentAsync(string userId, BiometricType type, CancellationToken ct = default);
        Task<OperationResult> CancelEnrollmentAsync(CancellationToken ct = default);

        Task<OperationResult<int>> GetFingerprintCountAsync(CancellationToken ct = default);
        Task<OperationResult<int>> GetFaceCountAsync(CancellationToken ct = default);
    }
}
