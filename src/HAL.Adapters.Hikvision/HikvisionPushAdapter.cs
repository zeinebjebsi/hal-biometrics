using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Core.Events;
using HAL.Core.Interfaces;
using HAL.Kernel;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Enums;
using HAL.Kernel.Models;
using HAL.Kernel.Results;
using CoreOperationResult = HAL.Core.Results.OperationResult;
using CoreDeviceInfo = HAL.Core.Models.DeviceInfo;
using KernelDeviceInfo = HAL.Kernel.Models.DeviceInfo;

namespace HAL.Adapters.Hikvision
{
    /// <summary>
    /// Adaptateur Hikvision avec support Push pour recevoir les événements en temps réel.
    /// Hérite de HikvisionAdapter et ajoute la gestion des callbacks pour les alarmes et événements.
    /// Implements IRealTimeDevice for standard real-time event support.
    /// </summary>
    public class HikvisionPushAdapter : HikvisionAdapter, IRealTimeDevice, IDevice
    {
        private int _alarmHandle = -1;
        private HikvisionNativePush.MSGCallBack _messageCallback;
        private HikvisionNativePush.ExceptionCallBack _exceptionCallback;
        private bool _pushEnabled = false;
        private readonly object _pushLock = new object();

        #region Events

        /// <summary>
        /// Événement déclenché lors de la réception d'une alarme de contrôle d'accès
        /// </summary>
        public event EventHandler<AccessControlEventArgs> AccessControlEvent;

        /// <summary>
        /// Événement déclenché lors de la réception d'une alarme générale
        /// </summary>
        public event EventHandler<AlarmEventArgs> AlarmEvent;

        /// <summary>
        /// Événement déclenché lors d'une exception
        /// </summary>
        public event EventHandler<ExceptionEventArgs> ExceptionEvent;

        #endregion

        /// <summary>
        /// Constructeur
        /// </summary>
        public HikvisionPushAdapter() : base()
        {
            // Garder une référence aux delegates pour éviter le GC
            _messageCallback = OnMessageCallback;
            _exceptionCallback = OnExceptionCallback;
        }

        #region Connect/Disconnect avec Push

        /// <summary>
        /// Connexion avec activation automatique du mode Push
        /// </summary>
        public async Task<OperationResult> ConnectWithPushAsync(
            DeviceIdentity identity, 
            IDictionary<string, object> options = null, 
            CancellationToken ct = default)
        {
            // Connexion normale
            var connectResult = await base.ConnectAsync(identity, options, ct);
            if (!connectResult.Success)
            {
                return connectResult;
            }

            // Activer le Push
            var pushResult = EnablePush();
            if (!pushResult.Success)
            {
                // Échec du Push, mais la connexion est OK
                // On laisse l'adaptateur connecté en mode polling
                System.Diagnostics.Debug.WriteLine($"Warning: Push mode failed: {pushResult.ErrorMessage}");
            }

            return connectResult;
        }

        /// <summary>
        /// Connexion avec activation automatique du mode Push
        /// </summary>
        public async Task<OperationResult> ConnectWithPushAsync(
            string ipAddress, 
            int port, 
            IDictionary<string, object> options = null, 
            CancellationToken ct = default)
        {
            var identity = DeviceIdentity.CreateTcp(VendorName, ipAddress, port);
            return await ConnectWithPushAsync(identity, options, ct);
        }

        /// <summary>
        /// Déconnexion avec désactivation du Push
        /// </summary>
        public new async Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            // Désactiver le Push d'abord
            DisablePush();

            // Puis déconnexion normale
            return await base.DisconnectAsync(ct);
        }

        #endregion

        #region Push Management

        /// <summary>
        /// Active le mode Push pour recevoir les événements en temps réel
        /// </summary>
        public OperationResult EnablePush()
        {
            lock (_pushLock)
            {
                if (_pushEnabled)
                {
                    return OperationResult.Ok();
                }

                try
                {
                    // Vérifier qu'on est connecté
                    if (Handle == IntPtr.Zero || Handle.ToInt32() < 0)
                    {
                        return OperationResult.Fail("Cannot enable push: device not connected");
                    }

                    // Configurer le callback de message
                    bool callbackSet = HikvisionNativePush.NET_DVR_SetDVRMessageCallBack_V30(
                        _messageCallback,
                        IntPtr.Zero);

                    if (!callbackSet)
                    {
                        uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                        string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                        return OperationResult.Fail($"Failed to set message callback: {errorMsg}");
                    }

                    // Activer l'écoute des alarmes
                    _alarmHandle = HikvisionNativePush.NET_DVR_SetupAlarmChan_V30(Handle.ToInt32());
                    if (_alarmHandle < 0)
                    {
                        uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                        string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                        return OperationResult.Fail($"Failed to setup alarm channel: {errorMsg}");
                    }

                    _pushEnabled = true;
                    System.Diagnostics.Debug.WriteLine($"Push mode enabled. Alarm handle: {_alarmHandle}");
                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail($"Failed to enable push: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Désactive le mode Push
        /// </summary>
        public OperationResult DisablePush()
        {
            lock (_pushLock)
            {
                if (!_pushEnabled)
                {
                    return OperationResult.Ok();
                }

                try
                {
                    if (_alarmHandle >= 0)
                    {
                        bool success = HikvisionNativePush.NET_DVR_CloseAlarmChan_V30(_alarmHandle);
                        if (!success)
                        {
                            uint errorCode = HikvisionNative.NET_DVR_GetLastError();
                            string errorMsg = HikvisionNative.GetErrorDescription(errorCode);
                            System.Diagnostics.Debug.WriteLine($"Warning: Failed to close alarm channel: {errorMsg}");
                        }
                        _alarmHandle = -1;
                    }

                    _pushEnabled = false;
                    System.Diagnostics.Debug.WriteLine("Push mode disabled");
                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _pushEnabled = false;
                    return OperationResult.Fail($"Failed to disable push: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Indique si le mode Push est actif
        /// </summary>
        public bool IsPushEnabled => _pushEnabled;

        #endregion

        #region IRealTimeDevice Override

        /// <summary>
        /// Starts real-time events by enabling Push mode.
        /// </summary>
        public new async Task<OperationResult> StartRealTimeEventsAsync(CancellationToken ct = default)
        {
            var result = EnablePush();
            if (result.Success)
            {
                System.Diagnostics.Debug.WriteLine("[HikvisionPushAdapter] Real-time events started successfully");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[HikvisionPushAdapter] Failed to start real-time events: {result.ErrorMessage}");
            }
            return await Task.FromResult(result);
        }

        /// <summary>
        /// Stops real-time events by disabling Push mode.
        /// </summary>
        public new async Task<OperationResult> StopRealTimeEventsAsync(CancellationToken ct = default)
        {
            var result = DisablePush();
            return await Task.FromResult(result);
        }

        #endregion

        #region Callbacks

        /// <summary>
        /// Callback appelé lors de la réception d'un message d'alarme
        /// </summary>
        private bool OnMessageCallback(int lCommand, IntPtr pAlarmer, IntPtr pAlarmInfo, uint dwBufLen, IntPtr pUser)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Received alarm: {HikvisionNativePush.GetAlarmTypeDescription(lCommand)} (0x{lCommand:X})");

                switch (lCommand)
                {
                    case HikvisionNativePush.COMM_ALARM_ACS:
                        HandleAccessControlAlarm(pAlarmInfo, dwBufLen);
                        break;

                    case HikvisionNativePush.COMM_ALARM:
                    case HikvisionNativePush.COMM_ALARM_V30:
                        HandleGeneralAlarm(pAlarmInfo, dwBufLen);
                        break;

                    case HikvisionNativePush.COMM_ALARM_FACE:
                    case HikvisionNativePush.COMM_UPLOAD_FACESNAP_RESULT:
                        HandleFaceAlarm(pAlarmInfo, dwBufLen);
                        break;

                    default:
                        // Alarme non gérée, mais on log pour debug
                        System.Diagnostics.Debug.WriteLine($"Unhandled alarm type: 0x{lCommand:X}");
                        break;
                }

                return true; // Continue à recevoir les alarmes
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in message callback: {ex.Message}");
                return true; // Continue même en cas d'erreur
            }
        }

        /// <summary>
        /// Callback appelé lors d'une exception
        /// </summary>
        private void OnExceptionCallback(uint dwType, int lUserID, int lHandle, IntPtr pUser)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Exception callback: Type={dwType}, UserID={lUserID}, Handle={lHandle}");
                
                var args = new ExceptionEventArgs
                {
                    ExceptionType = dwType,
                    UserHandle = lUserID,
                    AlarmHandle = lHandle,
                    Timestamp = DateTime.Now
                };

                ExceptionEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in exception callback: {ex.Message}");
            }
        }

        #endregion

        #region Event Handlers

        /// <summary>
        /// Traite une alarme de contrôle d'accès
        /// </summary>
        private void HandleAccessControlAlarm(IntPtr pAlarmInfo, uint dwBufLen)
        {
            try
            {
                var alarmInfo = Marshal.PtrToStructure<HikvisionNativePush.NET_DVR_ACS_ALARM_INFO>(pAlarmInfo);

                var args = new AccessControlEventArgs
                {
                    MajorType = alarmInfo.dwMajor,
                    MinorType = alarmInfo.dwMinor,
                    EventDescription = HikvisionNativePush.GetAcsEventDescription(alarmInfo.dwMinor),
                    CardReaderNo = alarmInfo.dwCardReaderNo,
                    DoorNo = alarmInfo.dwDoorNo,
                    CardNo = HikvisionNativePush.BytesToString(alarmInfo.byCardNo),
                    CardType = alarmInfo.byCardType,
                    EmployeeNo = alarmInfo.dwEmployeeNo,
                    Timestamp = ConvertDeviceTime(alarmInfo.struTime)
                };

                System.Diagnostics.Debug.WriteLine(
                    $"ACS Event: {args.EventDescription} | Door: {args.DoorNo} | Card: {args.CardNo} | Employee: {args.EmployeeNo}");

                // Raise custom event
                AccessControlEvent?.Invoke(this, args);

                // Raise standard IRealTimeDevice events
                // Map ACS events to Attendance events (for access grants) or Access events
                if (alarmInfo.dwMinor == HikvisionNativePush.MINOR_CARD_COMPARE ||
                    alarmInfo.dwMinor == HikvisionNativePush.MINOR_FACE_COMPARE ||
                    alarmInfo.dwMinor == HikvisionNativePush.MINOR_FINGERPRINT_COMPARE)
                {
                    // Successful access - raise as Attendance event
                    RaiseAttendanceEvent(new AttendanceEvent
                    {
                        DeviceId = DeviceId,
                        UserId = args.EmployeeNo.ToString(),
                        Timestamp = args.Timestamp,
                        VerifyMode = HAL.Core.Enums.VerifyMode.Card
                    });
                }

                // Also raise as Access event for all ACS events
                RaiseAccessEvent(new AccessEvent
                {
                    DeviceId = DeviceId,
                    UserId = args.EmployeeNo.ToString(),
                    DoorId = (int)args.DoorNo,
                    Timestamp = args.Timestamp,
                    Granted = true // ACS events are typically successful access attempts
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling ACS alarm: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite une alarme générale
        /// </summary>
        private void HandleGeneralAlarm(IntPtr pAlarmInfo, uint dwBufLen)
        {
            try
            {
                var alarmInfo = Marshal.PtrToStructure<HikvisionNativePush.NET_DVR_ALARMINFO_V30>(pAlarmInfo);

                var args = new AlarmEventArgs
                {
                    AlarmType = alarmInfo.dwAlarmType,
                    AlarmInputNumber = alarmInfo.dwAlarmInputNumber,
                    DeviceIP = HikvisionNativePush.BytesToString(alarmInfo.sDeviceIP),
                    Timestamp = ConvertDeviceTime(alarmInfo.struAlarmTime)
                };

                System.Diagnostics.Debug.WriteLine(
                    $"General Alarm: Type={args.AlarmType} | Input={args.AlarmInputNumber} | Device={args.DeviceIP}");

                // Raise custom event
                AlarmEvent?.Invoke(this, args);

                // Raise standard IRealTimeDevice Alarm event
                RaiseAlarmEvent(new AlarmEvent
                {
                    DeviceId = DeviceId,
                    AlarmType = (HAL.Core.Enums.AlarmType)args.AlarmType,
                    Timestamp = args.Timestamp,
                    Description = $"Alarm input {args.AlarmInputNumber} from {args.DeviceIP}"
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling general alarm: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite une alarme de reconnaissance faciale
        /// </summary>
        private void HandleFaceAlarm(IntPtr pAlarmInfo, uint dwBufLen)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("Face alarm received (detailed parsing not implemented yet)");
                // TODO: Implémenter le parsing détaillé si nécessaire
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling face alarm: {ex.Message}");
            }
        }

        /// <summary>
        /// Convertit le temps du device en DateTime
        /// </summary>
        private DateTime ConvertDeviceTime(HikvisionNativePush.NET_DVR_TIME deviceTime)
        {
            try
            {
                return new DateTime(
                    (int)deviceTime.dwYear,
                    (int)deviceTime.dwMonth,
                    (int)deviceTime.dwDay,
                    (int)deviceTime.dwHour,
                    (int)deviceTime.dwMinute,
                    (int)deviceTime.dwSecond);
            }
            catch
            {
                return DateTime.Now;
            }
        }

        #endregion

        #region IRealTimeDevice Implementation

        // IRealTimeDevice.IsListening uses the base class implementation
        bool IRealTimeDevice.IsListening => _pushEnabled;

        // IRealTimeDevice events - using base class events
        event EventHandler<AttendanceEvent> IRealTimeDevice.OnAttendance
        {
            add => OnAttendance += value;
            remove => OnAttendance -= value;
        }

        event EventHandler<AccessEvent> IRealTimeDevice.OnAccess
        {
            add => OnAccess += value;
            remove => OnAccess -= value;
        }

        event EventHandler<AlarmEvent> IRealTimeDevice.OnAlarm
        {
            add => OnAlarm += value;
            remove => OnAlarm -= value;
        }

        event EventHandler<DoorEvent> IRealTimeDevice.OnDoor
        {
            add => OnDoor += value;
            remove => OnDoor -= value;
        }

        event EventHandler<ConnectionEvent> IRealTimeDevice.OnConnection
        {
            add => OnConnection += value;
            remove => OnConnection -= value;
        }

        // IRealTimeDevice.StartRealTimeEventsAsync using HAL.Core.Results
        Task<CoreOperationResult> IRealTimeDevice.StartRealTimeEventsAsync(CancellationToken ct)
        {
            var result = EnablePush();
            if (result.Success)
            {
                System.Diagnostics.Debug.WriteLine("[HikvisionPushAdapter] Real-time events started successfully");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[HikvisionPushAdapter] Failed to start real-time events: {result.ErrorMessage}");
            }
            return Task.FromResult(result.Success ? CoreOperationResult.Ok() : CoreOperationResult.Fail(result.ErrorMessage));
        }

        // IRealTimeDevice.StopRealTimeEventsAsync using HAL.Core.Results
        Task<CoreOperationResult> IRealTimeDevice.StopRealTimeEventsAsync(CancellationToken ct)
        {
            var result = DisablePush();
            return Task.FromResult(result.Success ? CoreOperationResult.Ok() : CoreOperationResult.Fail(result.ErrorMessage));
        }

        #endregion

        #region IDevice Implementation

        // IDevice properties - using base class implementations
        string IDevice.DeviceId => base.DeviceId;
        string IDevice.IpAddress => base.IpAddress;
        int IDevice.Port => base.Port;
        string IDevice.VendorName => base.VendorName;
        HAL.Core.Enums.DeviceStatus IDevice.Status => ((IDevice)this).Status;
        IDeviceCapabilities IDevice.Capabilities => new HikvisionPushCapabilities();

        // IDevice methods using HAL.Core.Results
        Task<CoreOperationResult> IDevice.ConnectAsync(CancellationToken ct)
        {
            return Task.FromResult(CoreOperationResult.Ok());
        }

        Task<CoreOperationResult> IDevice.DisconnectAsync(CancellationToken ct)
        {
            DisablePush();
            return Task.FromResult(CoreOperationResult.Ok());
        }

        Task<HAL.Core.Results.OperationResult<CoreDeviceInfo>> IDevice.GetInfoAsync(CancellationToken ct)
        {
            var info = new CoreDeviceInfo
            {
                IpAddress = base.IpAddress,
                Manufacturer = "Hikvision",
                VendorName = "Hikvision"
            };
            return Task.FromResult(HAL.Core.Results.OperationResult<CoreDeviceInfo>.Ok(info));
        }

        Task<CoreOperationResult> IDevice.SyncTimeAsync(CancellationToken ct)
        {
            return Task.FromResult(CoreOperationResult.Ok());
        }

        Task<CoreOperationResult> IDevice.RebootAsync(CancellationToken ct)
        {
            return Task.FromResult(CoreOperationResult.Fail("Reboot not implemented for HikvisionPushAdapter"));
        }

        /// <summary>
        /// Capabilities for HikvisionPushAdapter
        /// </summary>
        private class HikvisionPushCapabilities : IDeviceCapabilities
        {
            public HAL.Core.Enums.DeviceCapability Capabilities =>
                HAL.Core.Enums.DeviceCapability.AccessControl |
                HAL.Core.Enums.DeviceCapability.DoorControl |
                HAL.Core.Enums.DeviceCapability.Alarm |
                HAL.Core.Enums.DeviceCapability.RealTimeEvents;

            public bool SupportsFingerprint => false;
            public bool SupportsFace => false;
            public bool SupportsCard => true;
            public bool SupportsPassword => true;
            public bool SupportsPalm => false;
            public bool SupportsAttendance => false;
            public bool SupportsAccessControl => true;
            public bool SupportsDoorControl => true;
            public bool SupportsAlarm => true;
            public bool SupportsRealTimeEvents => true;
            public bool SupportsMultiDoor => true;
            public bool SupportsVideo => true;

            public int MaxDoors => 4;
            public int MaxUsers => 10000;
            public int MaxFingerprints => 0;
            public int MaxFaces => 0;
            public int MaxCards => 10000;
        }

        #endregion

        #region Dispose

        /// <summary>
        /// Libération des ressources
        /// </summary>
        public new void Dispose()
        {
            DisablePush();
            base.Dispose();
        }

        #endregion
    }

    #region Event Args

    /// <summary>
    /// Arguments d'événement de contrôle d'accès
    /// </summary>
    public class AccessControlEventArgs : EventArgs
    {
        public uint MajorType { get; set; }
        public uint MinorType { get; set; }
        public string EventDescription { get; set; }
        public uint CardReaderNo { get; set; }
        public uint DoorNo { get; set; }
        public string CardNo { get; set; }
        public byte CardType { get; set; }
        public uint EmployeeNo { get; set; }
        public DateTime Timestamp { get; set; }
    }

    /// <summary>
    /// Arguments d'événement d'alarme générale
    /// </summary>
    public class AlarmEventArgs : EventArgs
    {
        public uint AlarmType { get; set; }
        public uint AlarmInputNumber { get; set; }
        public string DeviceIP { get; set; }
        public DateTime Timestamp { get; set; }
    }

    /// <summary>
    /// Arguments d'événement d'exception
    /// </summary>
    public class ExceptionEventArgs : EventArgs
    {
        public uint ExceptionType { get; set; }
        public int UserHandle { get; set; }
        public int AlarmHandle { get; set; }
        public DateTime Timestamp { get; set; }
    }

    #endregion
}
