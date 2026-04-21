using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Configuration.Models;
using HAL.Core.Enums;
using HAL.Core.Interfaces;
using HAL.Core.Models;
using HAL.Core.Results;

namespace HAL.Runtime.Adapters
{
    public interface IAdapter : IDisposable
    {
        string VendorName { get; }
        SdkDefinition Configuration { get; }
        IntPtr Handle { get; }
        DeviceStatus Status { get; }

        Task<OperationResult> ConnectAsync(string ipAddress, int port, CancellationToken ct = default);
        Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options, CancellationToken ct = default);
        Task<OperationResult> DisconnectAsync(CancellationToken ct = default);
        Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default);

        Task<OperationResult<T>> InvokeAsync<T>(string section, string operation, params object[] parameters);
        Task<OperationResult> InvokeAsync(string section, string operation, params object[] parameters);
    }
}
