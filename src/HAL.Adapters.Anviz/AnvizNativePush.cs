using System;
using System.Runtime.InteropServices;

namespace HAL.Adapters.Anviz
{
    /// <summary>
    /// Wrapper natif pour les fonctions Push/Callback du SDK Anviz
    /// Gère la réception en temps réel des événements (attendance, alarmes, etc.)
    /// </summary>
    public static class AnvizNativePush
    {
        #region Constantes d'événements

        // Types d'événements
        public const int EVENT_ATTENDANCE = 1;      // Événement d'attendance
        public const int EVENT_ALARM = 2;           // Événement d'alarme
        public const int EVENT_DOOR = 3;            // Événement de porte
        public const int EVENT_TAMPER = 4;          // Événement de sabotage
        public const int EVENT_DURESS = 5;          // Événement de contrainte

        // États de porte
        public const int DOOR_CLOSED = 0;
        public const int DOOR_OPENED = 1;
        public const int DOOR_FORCED = 2;
        public const int DOOR_TIMEOUT = 3;

        #endregion

        #region Structures d'événements

        /// <summary>
        /// Structure d'événement d'attendance temps réel
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct REALTIME_ATTENDANCE
        {
            public uint UserId;                 // ID utilisateur
            public uint Year;                   // Année
            public uint Month;                  // Mois
            public uint Day;                    // Jour
            public uint Hour;                   // Heure
            public uint Minute;                 // Minute
            public uint Second;                 // Seconde
            public byte VerifyType;             // Type de vérification
            public byte InOut;                  // Entrée/Sortie
            public byte DoorId;                 // ID de la porte
            public byte Reserved;               // Réservé

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] UserData;             // Données utilisateur supplémentaires
        }

        /// <summary>
        /// Structure d'événement d'alarme
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct ALARM_EVENT
        {
            public uint AlarmType;              // Type d'alarme
            public uint Year;                   // Année
            public uint Month;                  // Mois
            public uint Day;                    // Jour
            public uint Hour;                   // Heure
            public uint Minute;                 // Minute
            public uint Second;                 // Seconde
            public byte DoorId;                 // ID de la porte
            public byte ZoneId;                 // ID de la zone

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] Reserved;             // Réservé
        }

        /// <summary>
        /// Structure d'événement de porte
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct DOOR_EVENT
        {
            public byte DoorId;                 // ID de la porte
            public byte DoorState;              // État de la porte
            public uint Year;                   // Année
            public uint Month;                  // Mois
            public uint Day;                    // Jour
            public uint Hour;                   // Heure
            public uint Minute;                 // Minute
            public uint Second;                 // Seconde

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] Reserved;             // Réservé
        }

        #endregion

        #region Fonctions utilitaires

        /// <summary>
        /// Obtient la description d'un type d'événement
        /// </summary>
        public static string GetEventTypeDescription(int eventType)
        {
            switch (eventType)
            {
                case EVENT_ATTENDANCE:
                    return "Attendance event";
                case EVENT_ALARM:
                    return "Alarm event";
                case EVENT_DOOR:
                    return "Door event";
                case EVENT_TAMPER:
                    return "Tamper event";
                case EVENT_DURESS:
                    return "Duress event";
                default:
                    return $"Unknown event (type: {eventType})";
            }
        }

        /// <summary>
        /// Obtient la description du type de vérification
        /// </summary>
        public static string GetVerifyTypeDescription(byte verifyType)
        {
            switch (verifyType)
            {
                case AnvizNative.VERIFY_TYPE_FP:
                    return "Fingerprint";
                case AnvizNative.VERIFY_TYPE_CARD:
                    return "Card";
                case AnvizNative.VERIFY_TYPE_PASSWORD:
                    return "Password";
                case AnvizNative.VERIFY_TYPE_FACE:
                    return "Face";
                default:
                    return $"Unknown (type: {verifyType})";
            }
        }

        /// <summary>
        /// Obtient la description de l'état de porte
        /// </summary>
        public static string GetDoorStateDescription(byte doorState)
        {
            switch (doorState)
            {
                case DOOR_CLOSED:
                    return "Closed";
                case DOOR_OPENED:
                    return "Opened";
                case DOOR_FORCED:
                    return "Forced open";
                case DOOR_TIMEOUT:
                    return "Open timeout";
                default:
                    return $"Unknown (state: {doorState})";
            }
        }

        #endregion
    }
}
