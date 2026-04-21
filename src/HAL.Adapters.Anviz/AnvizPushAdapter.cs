using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Kernel;
using HAL.Kernel.Results;

namespace HAL.Adapters.Anviz
{
    /// <summary>
    /// Adaptateur Anviz avec support Push pour recevoir les événements en temps réel
    /// Hérite de AnvizAdapter et ajoute la gestion des callbacks
    /// </summary>
    public class AnvizPushAdapter : AnvizAdapter
    {
        private AnvizNative.EventCallback _eventCallback;
        private bool _pushEnabled = false;
        private readonly object _pushLock = new object();

        #region Events

        /// <summary>
        /// Événement déclenché lors d'un attendance temps réel
        /// </summary>
        public event EventHandler<AttendanceEventArgs> AttendanceEvent;

        /// <summary>
        /// Événement déclenché lors d'une alarme
        /// </summary>
        public event EventHandler<AlarmEventArgs> AlarmEvent;

        /// <summary>
        /// Événement déclenché lors d'un changement d'état de porte
        /// </summary>
        public event EventHandler<DoorEventArgs> DoorEvent;

        #endregion

        /// <summary>
        /// Constructeur
        /// </summary>
        public AnvizPushAdapter() : base()
        {
            // Garder une référence au delegate pour éviter le GC
            _eventCallback = OnEventCallback;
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

                    int deviceHandle = Handle.ToInt32();

                    // Configurer le callback
                    int result = AnvizNative.CKT_RegisterEventCallback(
                        deviceHandle,
                        _eventCallback,
                        IntPtr.Zero);

                    if (result != AnvizNative.CKT_SUCCESS)
                    {
                        string errorMsg = AnvizNative.GetErrorDescription(result);
                        return OperationResult.Fail($"Failed to register event callback: {errorMsg}");
                    }

                    // Démarrer l'écoute des événements
                    result = AnvizNative.CKT_StartListenEvents(deviceHandle);
                    if (result != AnvizNative.CKT_SUCCESS)
                    {
                        string errorMsg = AnvizNative.GetErrorDescription(result);
                        return OperationResult.Fail($"Failed to start listening events: {errorMsg}");
                    }

                    _pushEnabled = true;
                    System.Diagnostics.Debug.WriteLine("Anviz Push mode enabled");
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
                    if (Handle != IntPtr.Zero && Handle.ToInt32() >= 0)
                    {
                        int result = AnvizNative.CKT_StopListenEvents(Handle.ToInt32());
                        if (result != AnvizNative.CKT_SUCCESS)
                        {
                            string errorMsg = AnvizNative.GetErrorDescription(result);
                            System.Diagnostics.Debug.WriteLine($"Warning: Failed to stop listening events: {errorMsg}");
                        }
                    }

                    _pushEnabled = false;
                    System.Diagnostics.Debug.WriteLine("Anviz Push mode disabled");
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

        #region Callbacks

        /// <summary>
        /// Callback appelé lors de la réception d'un événement
        /// </summary>
        private void OnEventCallback(int deviceId, int eventType, IntPtr pData, int dataLen, IntPtr pUser)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Received event: {AnvizNativePush.GetEventTypeDescription(eventType)} (type: {eventType})");

                switch (eventType)
                {
                    case AnvizNativePush.EVENT_ATTENDANCE:
                        HandleAttendanceEvent(pData, dataLen);
                        break;

                    case AnvizNativePush.EVENT_ALARM:
                        HandleAlarmEvent(pData, dataLen);
                        break;

                    case AnvizNativePush.EVENT_DOOR:
                        HandleDoorEvent(pData, dataLen);
                        break;

                    default:
                        System.Diagnostics.Debug.WriteLine($"Unhandled event type: {eventType}");
                        break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in event callback: {ex.Message}");
            }
        }

        #endregion

        #region Event Handlers

        /// <summary>
        /// Traite un événement d'attendance
        /// </summary>
        private void HandleAttendanceEvent(IntPtr pData, int dataLen)
        {
            try
            {
                if (dataLen < Marshal.SizeOf<AnvizNativePush.REALTIME_ATTENDANCE>())
                    return;

                var attendance = Marshal.PtrToStructure<AnvizNativePush.REALTIME_ATTENDANCE>(pData);

                var args = new AttendanceEventArgs
                {
                    UserId = attendance.UserId,
                    Timestamp = new DateTime(
                        (int)attendance.Year,
                        (int)attendance.Month,
                        (int)attendance.Day,
                        (int)attendance.Hour,
                        (int)attendance.Minute,
                        (int)attendance.Second),
                    VerifyType = attendance.VerifyType,
                    VerifyTypeDescription = AnvizNativePush.GetVerifyTypeDescription(attendance.VerifyType),
                    InOut = attendance.InOut,
                    DoorId = attendance.DoorId
                };

                System.Diagnostics.Debug.WriteLine(
                    $"Attendance: User={args.UserId}, Time={args.Timestamp}, Verify={args.VerifyTypeDescription}, Door={args.DoorId}");

                AttendanceEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling attendance event: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite un événement d'alarme
        /// </summary>
        private void HandleAlarmEvent(IntPtr pData, int dataLen)
        {
            try
            {
                if (dataLen < Marshal.SizeOf<AnvizNativePush.ALARM_EVENT>())
                    return;

                var alarm = Marshal.PtrToStructure<AnvizNativePush.ALARM_EVENT>(pData);

                var args = new AlarmEventArgs
                {
                    AlarmType = alarm.AlarmType,
                    Timestamp = new DateTime(
                        (int)alarm.Year,
                        (int)alarm.Month,
                        (int)alarm.Day,
                        (int)alarm.Hour,
                        (int)alarm.Minute,
                        (int)alarm.Second),
                    DoorId = alarm.DoorId,
                    ZoneId = alarm.ZoneId
                };

                System.Diagnostics.Debug.WriteLine(
                    $"Alarm: Type={args.AlarmType}, Time={args.Timestamp}, Door={args.DoorId}, Zone={args.ZoneId}");

                AlarmEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling alarm event: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite un événement de porte
        /// </summary>
        private void HandleDoorEvent(IntPtr pData, int dataLen)
        {
            try
            {
                if (dataLen < Marshal.SizeOf<AnvizNativePush.DOOR_EVENT>())
                    return;

                var door = Marshal.PtrToStructure<AnvizNativePush.DOOR_EVENT>(pData);

                var args = new DoorEventArgs
                {
                    DoorId = door.DoorId,
                    DoorState = door.DoorState,
                    DoorStateDescription = AnvizNativePush.GetDoorStateDescription(door.DoorState),
                    Timestamp = new DateTime(
                        (int)door.Year,
                        (int)door.Month,
                        (int)door.Day,
                        (int)door.Hour,
                        (int)door.Minute,
                        (int)door.Second)
                };

                System.Diagnostics.Debug.WriteLine(
                    $"Door: ID={args.DoorId}, State={args.DoorStateDescription}, Time={args.Timestamp}");

                DoorEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling door event: {ex.Message}");
            }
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
    /// Arguments d'événement d'attendance
    /// </summary>
    public class AttendanceEventArgs : EventArgs
    {
        public uint UserId { get; set; }
        public DateTime Timestamp { get; set; }
        public byte VerifyType { get; set; }
        public string VerifyTypeDescription { get; set; }
        public byte InOut { get; set; }
        public byte DoorId { get; set; }
    }

    /// <summary>
    /// Arguments d'événement d'alarme
    /// </summary>
    public class AlarmEventArgs : EventArgs
    {
        public uint AlarmType { get; set; }
        public DateTime Timestamp { get; set; }
        public byte DoorId { get; set; }
        public byte ZoneId { get; set; }
    }

    /// <summary>
    /// Arguments d'événement de porte
    /// </summary>
    public class DoorEventArgs : EventArgs
    {
        public byte DoorId { get; set; }
        public byte DoorState { get; set; }
        public string DoorStateDescription { get; set; }
        public DateTime Timestamp { get; set; }
    }

    #endregion
}
