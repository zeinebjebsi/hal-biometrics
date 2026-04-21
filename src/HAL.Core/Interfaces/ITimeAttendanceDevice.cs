using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    public interface ITimeAttendanceDevice : IDevice
    {
        // User Management
        Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(CancellationToken ct = default);
        Task<OperationResult<Person>> GetUserAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> AddUserAsync(Person person, CancellationToken ct = default);
        Task<OperationResult> UpdateUserAsync(Person person, CancellationToken ct = default);
        Task<OperationResult> DeleteUserAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> DeleteAllUsersAsync(CancellationToken ct = default);
        Task<OperationResult<int>> GetUserCountAsync(CancellationToken ct = default);

        // Attendance Logs
        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);
        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(
            string userId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);
        Task<OperationResult> ClearLogsAsync(CancellationToken ct = default);
        Task<OperationResult<int>> GetLogCountAsync(CancellationToken ct = default);

        // Biometrics
        Task<OperationResult> SetBiometricAsync(string userId, BiometricTemplate template, CancellationToken ct = default);
        Task<OperationResult<BiometricTemplate>> GetBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default);
        Task<OperationResult<IEnumerable<BiometricTemplate>>> GetAllBiometricsAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> DeleteBiometricAsync(string userId, BiometricType type, int index = 0, CancellationToken ct = default);
        Task<OperationResult> DeleteAllBiometricsAsync(string userId, CancellationToken ct = default);
    }
}
