using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Core.Events;
using HAL.Kernel;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Enums;
using HAL.Kernel.Models;
using HAL.Kernel.Results;

namespace HAL.Adapters.Hikvision
{
    /// <summary>
    /// Premier squelette d'adaptateur Hikvision.
    /// Implémente IDeviceAdapter mais ne contient pas encore les appels réels au SDK HCNetSDK.
    /// Cette classe sera enrichie étape par étape.
    /// </summary>
    public class HikvisionAdapter : IDeviceAdapter
    {
        private DeviceIdentity _identity;
        private DeviceStatus _status = DeviceStatus.Disconnected;
        private string _deviceId;
        private string _ipAddress;
        private int _port;

        public DeviceIdentity Identity => _identity;

        public string VendorName => "Hikvision";
        public string DeviceId => _deviceId;
        public string IpAddress => _ipAddress;
        public int Port => _port;

        HAL.Kernel.Enums.DeviceStatus IDeviceAdapter.Status => (HAL.Kernel.Enums.DeviceStatus)(int)_status;

        public IntPtr Handle => IntPtr.Zero;

        public IEnumerable<ICapability> Capabilities => Array.Empty<ICapability>();

        public event EventHandler<AttendanceEvent> OnAttendance;
        public event EventHandler<AccessEvent> OnAccess;
        public event EventHandler<AlarmEvent> OnAlarm;
        public event EventHandler<DoorEvent> OnDoor;
        public event EventHandler<ConnectionEvent> OnConnection;

        protected void RaiseAttendanceEvent(AttendanceEvent evt) => OnAttendance?.Invoke(this, evt);
        protected void RaiseAccessEvent(AccessEvent evt) => OnAccess?.Invoke(this, evt);
        protected void RaiseAlarmEvent(AlarmEvent evt) => OnAlarm?.Invoke(this, evt);
        protected void RaiseDoorEvent(DoorEvent evt) => OnDoor?.Invoke(this, evt);

        public Task<OperationResult> ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options = null, CancellationToken ct = default)
        {
            if (identity == null) throw new ArgumentNullException(nameof(identity));

            _identity = identity;
            _deviceId = identity.DeviceId;
            _ipAddress = identity.IpAddress;
            _port = identity.Port;
            _status = DeviceStatus.Connected;

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options = null, CancellationToken ct = default)
        {
            var identity = DeviceIdentity.CreateHttp(VendorName, $"http://{ipAddress}:{port}");
            return ConnectAsync(identity, options, ct);
        }

        public Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            _status = DeviceStatus.Disconnected;
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<DeviceInfo>.Fail("GetDeviceInfoAsync not implemented for Hikvision yet."));
        }

        public bool HasCapability(string capabilityId) => false;

        public ICapability GetCapability(string capabilityId) => null;

        public Task<OperationResult<T>> ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<T>.Fail($"Capability '{capabilityId}' is not implemented for Hikvision."));
        }

        public Task<OperationResult> ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail($"Capability '{capabilityId}' is not implemented for Hikvision."));
        }

        public Task<OperationResult<bool>> IsConnectionValidAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<bool>.Ok(_status == DeviceStatus.Connected));
        }

        public Task<OperationResult> EnsureConnectedOrReconnectAsync(CancellationToken ct = default)
        {
            if (_status == DeviceStatus.Connected)
                return Task.FromResult(OperationResult.Ok());
            return Task.FromResult(OperationResult.Fail("Device is not connected. Please reconnect."));
        }

        public void Dispose()
        {
            // No unmanaged resources yet.
        }
    }
}

