using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    public interface IDevice
    {
        string DeviceId { get; }
        string IpAddress { get; }
        int Port { get; }
        string VendorName { get; }
        DeviceStatus Status { get; }
        IDeviceCapabilities Capabilities { get; }

        Task<OperationResult> ConnectAsync(CancellationToken ct = default);
        Task<OperationResult> DisconnectAsync(CancellationToken ct = default);
        Task<OperationResult<DeviceInfo>> GetInfoAsync(CancellationToken ct = default);
        Task<OperationResult> SyncTimeAsync(CancellationToken ct = default);
        Task<OperationResult> RebootAsync(CancellationToken ct = default);
    }
}
