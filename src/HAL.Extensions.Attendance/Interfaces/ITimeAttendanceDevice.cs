using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Extensions.Attendance.Models;
using HAL.Kernel.Results;

namespace HAL.Extensions.Attendance.Interfaces
{
    /// <summary>
    /// Interface for devices that support time attendance operations.
    /// </summary>
    public interface ITimeAttendanceDevice
    {
        Task<OperationResult<IEnumerable<Person>>> GetUsersAsync(CancellationToken ct = default);
        Task<OperationResult<Person>> GetUserAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> AddUserAsync(Person person, CancellationToken ct = default);
        Task<OperationResult> UpdateUserAsync(Person person, CancellationToken ct = default);
        Task<OperationResult> DeleteUserAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> DeleteAllUsersAsync(CancellationToken ct = default);
        Task<OperationResult<int>> GetUserCountAsync(CancellationToken ct = default);

        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(CancellationToken ct = default);
        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(DateTime from, DateTime to, CancellationToken ct = default);
        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(string userId, CancellationToken ct = default);
        Task<OperationResult> ClearLogsAsync(CancellationToken ct = default);
        Task<OperationResult<int>> GetLogCountAsync(CancellationToken ct = default);
    }
}
