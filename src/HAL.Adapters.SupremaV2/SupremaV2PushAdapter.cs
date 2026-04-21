using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Kernel;
using HAL.Kernel.Results;

namespace HAL.Adapters.SupremaV2
{
    /// <summary>
    /// Adaptateur Suprema V2 avec support Push pour recevoir les événements en temps réel
    /// Hérite de SupremaV2Adapter et ajoute la gestion des callbacks
    /// </summary>
    public class SupremaV2PushAdapter : SupremaV2Adapter
    {
        private SupremaV2Native.BSRealTimeLogCallback _logCallback;
        private bool _pushEnabled = false;
        private readonly object _pushLock = new object();

        #region Events

        /// <summary>
        /// Événement déclenché lors d'un attendance temps réel
        /// </summary>
        public event EventHandler<SupremaAttendanceEventArgs> AttendanceEvent;

        /// <summary>
        /// Événement déclenché lors d'un événement de porte
        /// </summary>
        public event EventHandler<SupremaDoorEventArgs> DoorEvent;

        /// <summary>
        /// Événement déclenché lors d'une alarme
        /// </summary>
        public event EventHandler<SupremaAlarmEventArgs> AlarmEvent;

        /// <summary>
        /// Événement déclenché lors d'une gestion utilisateur
        /// </summary>
        public event EventHandler<SupremaUserEventArgs> UserEvent;

        #endregion

        /// <summary>
        /// Constructeur
        /// </summary>
        public SupremaV2PushAdapter() : base()
        {
            // Garder une référence au delegate pour éviter le GC
            _logCallback = OnRealTimeLogCallback;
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
                    int result = SupremaV2Native.BS_SetRealTimeLogCallback(
                        deviceHandle,
                        _logCallback,
                        IntPtr.Zero);

                    if (result != SupremaV2Native.BS_SUCCESS)
                    {
                        string errorMsg = SupremaV2Native.GetErrorDescription(result);
                        return OperationResult.Fail($"Failed to set realtime log callback: {errorMsg}");
                    }

                    // Activer les logs temps réel
                    result = SupremaV2Native.BS_EnableRealTimeLog(deviceHandle, 1);
                    if (result != SupremaV2Native.BS_SUCCESS)
                    {
                        string errorMsg = SupremaV2Native.GetErrorDescription(result);
                        return OperationResult.Fail($"Failed to enable realtime log: {errorMsg}");
                    }

                    _pushEnabled = true;
                    System.Diagnostics.Debug.WriteLine("Suprema V2 Push mode enabled");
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
                        // Désactiver les logs temps réel
                        int result = SupremaV2Native.BS_EnableRealTimeLog(Handle.ToInt32(), 0);
                        if (result != SupremaV2Native.BS_SUCCESS)
                        {
                            string errorMsg = SupremaV2Native.GetErrorDescription(result);
                            System.Diagnostics.Debug.WriteLine($"Warning: Failed to disable realtime log: {errorMsg}");
                        }
                    }

                    _pushEnabled = false;
                    System.Diagnostics.Debug.WriteLine("Suprema V2 Push mode disabled");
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
        /// Callback appelé lors de la réception d'un log temps réel
        /// </summary>
        private void OnRealTimeLogCallback(int handle, ref SupremaV2Native.BSLogRecord log, IntPtr userData)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Suprema Event: {SupremaV2NativePush.GetEventDescription(log.eventCode)} " +
                    $"(User: {log.userID}, Time: {SupremaV2Native.ConvertTimestamp(log.timestamp)})");

                // Dispatcher selon le type d'événement
                if (SupremaV2NativePush.IsVerifyEvent(log.eventCode))
                {
                    HandleVerifyEvent(log);
                }
                else if (SupremaV2NativePush.IsDoorEvent(log.eventCode))
                {
                    HandleDoorEvent(log);
                }
                else if (SupremaV2NativePush.IsAlarmEvent(log.eventCode))
                {
                    HandleAlarmEvent(log);
                }
                else if (IsUserEvent(log.eventCode))
                {
                    HandleUserEvent(log);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in realtime log callback: {ex.Message}");
            }
        }

        #endregion

        #region Event Handlers

        /// <summary>
        /// Traite un événement de vérification
        /// </summary>
        private void HandleVerifyEvent(SupremaV2Native.BSLogRecord log)
        {
            try
            {
                var args = new SupremaAttendanceEventArgs
                {
                    UserId = log.userID,
                    UserIdString = log.userIDString,
                    Timestamp = SupremaV2Native.ConvertTimestamp(log.timestamp),
                    EventCode = log.eventCode,
                    EventDescription = SupremaV2NativePush.GetEventDescription(log.eventCode),
                    SubCode = log.subCode,
                    SubCodeDescription = SupremaV2NativePush.GetSubCodeDescription(log.subCode),
                    AuthMode = log.tnaKey, // TNA key utilisé comme auth mode
                    IsSuccess = SupremaV2NativePush.IsSuccessEvent(log.eventCode),
                    DoorId = 0 // Suprema V2 ne fournit pas doorId dans BSLogRecord
                };

                System.Diagnostics.Debug.WriteLine(
                    $"Attendance: User={args.UserIdString}, Success={args.IsSuccess}, " +
                    $"Verify={args.SubCodeDescription}, Time={args.Timestamp}");

                AttendanceEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling verify event: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite un événement de porte
        /// </summary>
        private void HandleDoorEvent(SupremaV2Native.BSLogRecord log)
        {
            try
            {
                var args = new SupremaDoorEventArgs
                {
                    EventCode = log.eventCode,
                    EventDescription = SupremaV2NativePush.GetEventDescription(log.eventCode),
                    Timestamp = SupremaV2Native.ConvertTimestamp(log.timestamp),
                    UserId = log.userID,
                    UserIdString = log.userIDString,
                    DoorId = 0 // Suprema V2 ne fournit pas doorId directement
                };

                System.Diagnostics.Debug.WriteLine(
                    $"Door: {args.EventDescription}, User={args.UserIdString}, Time={args.Timestamp}");

                DoorEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling door event: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite un événement d'alarme
        /// </summary>
        private void HandleAlarmEvent(SupremaV2Native.BSLogRecord log)
        {
            try
            {
                var args = new SupremaAlarmEventArgs
                {
                    EventCode = log.eventCode,
                    EventDescription = SupremaV2NativePush.GetEventDescription(log.eventCode),
                    Timestamp = SupremaV2Native.ConvertTimestamp(log.timestamp),
                    UserId = log.userID,
                    UserIdString = log.userIDString
                };

                System.Diagnostics.Debug.WriteLine(
                    $"Alarm: {args.EventDescription}, User={args.UserIdString}, Time={args.Timestamp}");

                AlarmEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling alarm event: {ex.Message}");
            }
        }

        /// <summary>
        /// Traite un événement de gestion utilisateur
        /// </summary>
        private void HandleUserEvent(SupremaV2Native.BSLogRecord log)
        {
            try
            {
                var args = new SupremaUserEventArgs
                {
                    EventCode = log.eventCode,
                    EventDescription = SupremaV2NativePush.GetEventDescription(log.eventCode),
                    Timestamp = SupremaV2Native.ConvertTimestamp(log.timestamp),
                    UserId = log.userID,
                    UserIdString = log.userIDString,
                    IsSuccess = SupremaV2NativePush.IsSuccessEvent(log.eventCode)
                };

                System.Diagnostics.Debug.WriteLine(
                    $"User: {args.EventDescription}, User={args.UserIdString}, Success={args.IsSuccess}");

                UserEvent?.Invoke(this, args);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling user event: {ex.Message}");
            }
        }

        /// <summary>
        /// Détermine si l'événement est un événement utilisateur
        /// </summary>
        private bool IsUserEvent(ushort eventCode)
        {
            return eventCode >= SupremaV2NativePush.BE_EVENT_ENROLL_USER && 
                   eventCode <= SupremaV2NativePush.BE_EVENT_DELETE_FAIL;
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
    /// Arguments d'événement d'attendance Suprema
    /// </summary>
    public class SupremaAttendanceEventArgs : EventArgs
    {
        public uint UserId { get; set; }
        public string UserIdString { get; set; }
        public DateTime Timestamp { get; set; }
        public ushort EventCode { get; set; }
        public string EventDescription { get; set; }
        public byte SubCode { get; set; }
        public string SubCodeDescription { get; set; }
        public uint AuthMode { get; set; }
        public bool IsSuccess { get; set; }
        public ushort DoorId { get; set; }
    }

    /// <summary>
    /// Arguments d'événement de porte Suprema
    /// </summary>
    public class SupremaDoorEventArgs : EventArgs
    {
        public ushort EventCode { get; set; }
        public string EventDescription { get; set; }
        public DateTime Timestamp { get; set; }
        public uint UserId { get; set; }
        public string UserIdString { get; set; }
        public ushort DoorId { get; set; }
    }

    /// <summary>
    /// Arguments d'événement d'alarme Suprema
    /// </summary>
    public class SupremaAlarmEventArgs : EventArgs
    {
        public ushort EventCode { get; set; }
        public string EventDescription { get; set; }
        public DateTime Timestamp { get; set; }
        public uint UserId { get; set; }
        public string UserIdString { get; set; }
    }

    /// <summary>
    /// Arguments d'événement utilisateur Suprema
    /// </summary>
    public class SupremaUserEventArgs : EventArgs
    {
        public ushort EventCode { get; set; }
        public string EventDescription { get; set; }
        public DateTime Timestamp { get; set; }
        public uint UserId { get; set; }
        public string UserIdString { get; set; }
        public bool IsSuccess { get; set; }
    }

    #endregion
}
