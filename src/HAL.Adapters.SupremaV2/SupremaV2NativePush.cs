using System;
using System.Runtime.InteropServices;

namespace HAL.Adapters.SupremaV2
{
    /// <summary>
    /// Wrapper natif pour les fonctions Push/Callback du SDK Suprema V2
    /// Gère la réception en temps réel des événements (attendance, alarmes, etc.)
    /// </summary>
    public static class SupremaV2NativePush
    {
        #region Constantes d'événements

        // Codes d'événement (eventCode dans BSLogRecord)
        public const ushort BE_EVENT_VERIFY_SUCCESS = 0x1000;
        public const ushort BE_EVENT_VERIFY_FAIL = 0x1001;
        public const ushort BE_EVENT_IDENTIFY_SUCCESS = 0x1002;
        public const ushort BE_EVENT_IDENTIFY_FAIL = 0x1003;
        public const ushort BE_EVENT_ENROLL_USER = 0x1004;
        public const ushort BE_EVENT_DELETE_USER = 0x1005;
        public const ushort BE_EVENT_DELETE_ALL_USER = 0x1006;
        public const ushort BE_EVENT_ENROLL_SUCCESS = 0x1007;
        public const ushort BE_EVENT_ENROLL_FAIL = 0x1008;
        public const ushort BE_EVENT_DELETE_SUCCESS = 0x1009;
        public const ushort BE_EVENT_DELETE_FAIL = 0x100A;

        // Événements de porte
        public const ushort BE_EVENT_DOOR_OPEN = 0x2000;
        public const ushort BE_EVENT_DOOR_CLOSE = 0x2001;
        public const ushort BE_EVENT_DOOR_FORCE_OPEN = 0x2002;
        public const ushort BE_EVENT_DOOR_FORCE_CLOSE = 0x2003;
        public const ushort BE_EVENT_DOOR_HELD_OPEN = 0x2004;
        public const ushort BE_EVENT_DOOR_HELD_CLOSE = 0x2005;
        public const ushort BE_EVENT_DOOR_APB_FAIL = 0x2006;
        public const ushort BE_EVENT_DOOR_SENSOR_OPEN = 0x2007;
        public const ushort BE_EVENT_DOOR_SENSOR_CLOSE = 0x2008;

        // Événements d'alarme
        public const ushort BE_EVENT_ALARM_ZONE = 0x3000;
        public const ushort BE_EVENT_ALARM_TAMPER = 0x3001;
        public const ushort BE_EVENT_ALARM_FIRE = 0x3002;

        // Modes de vérification
        public const byte BE_AUTH_MODE_PROHIBITED = 0;
        public const byte BE_AUTH_MODE_BIOMETRIC_ONLY = 1;
        public const byte BE_AUTH_MODE_BIOMETRIC_PIN = 2;
        public const byte BE_AUTH_MODE_CARD_ONLY = 3;
        public const byte BE_AUTH_MODE_CARD_BIOMETRIC = 4;
        public const byte BE_AUTH_MODE_CARD_PIN = 5;
        public const byte BE_AUTH_MODE_CARD_BIOMETRIC_OR_PIN = 6;
        public const byte BE_AUTH_MODE_CARD_BIOMETRIC_PIN = 7;
        public const byte BE_AUTH_MODE_ID_BIOMETRIC = 8;
        public const byte BE_AUTH_MODE_ID_PIN = 9;
        public const byte BE_AUTH_MODE_ID_BIOMETRIC_OR_PIN = 10;
        public const byte BE_AUTH_MODE_ID_BIOMETRIC_PIN = 11;

        // Sub-codes
        public const byte BE_SUB_EVENT_NORMAL = 0;
        public const byte BE_SUB_EVENT_FINGERPRINT = 1;
        public const byte BE_SUB_EVENT_CARD = 2;
        public const byte BE_SUB_EVENT_FACE = 3;
        public const byte BE_SUB_EVENT_PIN = 4;
        public const byte BE_SUB_EVENT_BIOMETRIC = 5;

        #endregion

        #region Structures d'événements

        /// <summary>
        /// Structure d'événement temps réel étendue
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct BSRealTimeEvent
        {
            public uint timestamp;
            public ushort eventCode;
            public byte subCode;
            public byte reserved;
            public uint userID;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string userIDString;

            public uint deviceID;
            public ushort doorID;
            public byte authMode;
            public byte imageSlot;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] reserved2;
        }

        #endregion

        #region Fonctions utilitaires

        /// <summary>
        /// Obtient la description d'un code d'événement
        /// </summary>
        public static string GetEventDescription(ushort eventCode)
        {
            switch (eventCode)
            {
                // Vérification
                case BE_EVENT_VERIFY_SUCCESS:
                    return "Verify Success";
                case BE_EVENT_VERIFY_FAIL:
                    return "Verify Fail";
                case BE_EVENT_IDENTIFY_SUCCESS:
                    return "Identify Success";
                case BE_EVENT_IDENTIFY_FAIL:
                    return "Identify Fail";

                // Gestion utilisateurs
                case BE_EVENT_ENROLL_USER:
                    return "Enroll User";
                case BE_EVENT_DELETE_USER:
                    return "Delete User";
                case BE_EVENT_DELETE_ALL_USER:
                    return "Delete All Users";
                case BE_EVENT_ENROLL_SUCCESS:
                    return "Enroll Success";
                case BE_EVENT_ENROLL_FAIL:
                    return "Enroll Fail";
                case BE_EVENT_DELETE_SUCCESS:
                    return "Delete Success";
                case BE_EVENT_DELETE_FAIL:
                    return "Delete Fail";

                // Porte
                case BE_EVENT_DOOR_OPEN:
                    return "Door Open";
                case BE_EVENT_DOOR_CLOSE:
                    return "Door Close";
                case BE_EVENT_DOOR_FORCE_OPEN:
                    return "Door Force Open";
                case BE_EVENT_DOOR_FORCE_CLOSE:
                    return "Door Force Close";
                case BE_EVENT_DOOR_HELD_OPEN:
                    return "Door Held Open";
                case BE_EVENT_DOOR_HELD_CLOSE:
                    return "Door Held Close";
                case BE_EVENT_DOOR_APB_FAIL:
                    return "Door APB Fail";
                case BE_EVENT_DOOR_SENSOR_OPEN:
                    return "Door Sensor Open";
                case BE_EVENT_DOOR_SENSOR_CLOSE:
                    return "Door Sensor Close";

                // Alarme
                case BE_EVENT_ALARM_ZONE:
                    return "Alarm Zone";
                case BE_EVENT_ALARM_TAMPER:
                    return "Alarm Tamper";
                case BE_EVENT_ALARM_FIRE:
                    return "Alarm Fire";

                default:
                    return $"Unknown Event (0x{eventCode:X4})";
            }
        }

        /// <summary>
        /// Obtient la description d'un mode d'authentification
        /// </summary>
        public static string GetAuthModeDescription(byte authMode)
        {
            switch (authMode)
            {
                case BE_AUTH_MODE_PROHIBITED:
                    return "Prohibited";
                case BE_AUTH_MODE_BIOMETRIC_ONLY:
                    return "Biometric Only";
                case BE_AUTH_MODE_BIOMETRIC_PIN:
                    return "Biometric + PIN";
                case BE_AUTH_MODE_CARD_ONLY:
                    return "Card Only";
                case BE_AUTH_MODE_CARD_BIOMETRIC:
                    return "Card + Biometric";
                case BE_AUTH_MODE_CARD_PIN:
                    return "Card + PIN";
                case BE_AUTH_MODE_CARD_BIOMETRIC_OR_PIN:
                    return "Card + Biometric or PIN";
                case BE_AUTH_MODE_CARD_BIOMETRIC_PIN:
                    return "Card + Biometric + PIN";
                case BE_AUTH_MODE_ID_BIOMETRIC:
                    return "ID + Biometric";
                case BE_AUTH_MODE_ID_PIN:
                    return "ID + PIN";
                case BE_AUTH_MODE_ID_BIOMETRIC_OR_PIN:
                    return "ID + Biometric or PIN";
                case BE_AUTH_MODE_ID_BIOMETRIC_PIN:
                    return "ID + Biometric + PIN";
                default:
                    return $"Unknown Mode ({authMode})";
            }
        }

        /// <summary>
        /// Obtient la description d'un sub-code
        /// </summary>
        public static string GetSubCodeDescription(byte subCode)
        {
            switch (subCode)
            {
                case BE_SUB_EVENT_NORMAL:
                    return "Normal";
                case BE_SUB_EVENT_FINGERPRINT:
                    return "Fingerprint";
                case BE_SUB_EVENT_CARD:
                    return "Card";
                case BE_SUB_EVENT_FACE:
                    return "Face";
                case BE_SUB_EVENT_PIN:
                    return "PIN";
                case BE_SUB_EVENT_BIOMETRIC:
                    return "Biometric";
                default:
                    return $"Unknown ({subCode})";
            }
        }

        /// <summary>
        /// Détermine si l'événement est un événement de porte
        /// </summary>
        public static bool IsDoorEvent(ushort eventCode)
        {
            return eventCode >= BE_EVENT_DOOR_OPEN && eventCode <= BE_EVENT_DOOR_SENSOR_CLOSE;
        }

        /// <summary>
        /// Détermine si l'événement est un événement d'alarme
        /// </summary>
        public static bool IsAlarmEvent(ushort eventCode)
        {
            return eventCode >= BE_EVENT_ALARM_ZONE && eventCode <= BE_EVENT_ALARM_FIRE;
        }

        /// <summary>
        /// Détermine si l'événement est un événement de vérification
        /// </summary>
        public static bool IsVerifyEvent(ushort eventCode)
        {
            return eventCode >= BE_EVENT_VERIFY_SUCCESS && eventCode <= BE_EVENT_IDENTIFY_FAIL;
        }

        /// <summary>
        /// Détermine si l'événement est un succès
        /// </summary>
        public static bool IsSuccessEvent(ushort eventCode)
        {
            return eventCode == BE_EVENT_VERIFY_SUCCESS ||
                   eventCode == BE_EVENT_IDENTIFY_SUCCESS ||
                   eventCode == BE_EVENT_ENROLL_SUCCESS ||
                   eventCode == BE_EVENT_DELETE_SUCCESS;
        }

        #endregion
    }
}
