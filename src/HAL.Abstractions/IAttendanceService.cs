using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    public interface IAttendanceService
    {
        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(
            string deviceId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);

        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsByUserAsync(
            string deviceId,
            string userId,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);

        Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsFromAllDevicesAsync(
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default);

        Task<OperationResult> ClearLogsAsync(
            string deviceId,
            CancellationToken ct = default);

        Task<OperationResult<int>> GetLogCountAsync(
            string deviceId,
            CancellationToken ct = default);
    }
}
