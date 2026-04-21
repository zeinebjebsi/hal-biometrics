using System;
using System.Runtime.InteropServices;

namespace HAL.Adapters.Hikvision
{
    /// <summary>
    /// Wrapper natif pour les fonctions Push/Callback du SDK Hikvision.
    /// Gère la réception en temps réel des événements (alarmes, accès, etc.)
    /// </summary>
    public static class HikvisionNativePush
    {
        private const string SDK_DLL = "HCNetSDK.dll";

        #region Constantes Push

        // Types de messages de rappel
        public const int COMM_ALARM = 0x1100;              // Alarme générale
        public const int COMM_ALARM_RULE = 0x1102;         // Alarme de règle
        public const int COMM_ALARM_PDC = 0x1103;          // Alarme de comptage de personnes
        public const int COMM_ALARM_ALARMHOST = 0x1105;    // Alarme d'hôte
        public const int COMM_ALARM_FACE = 0x1106;         // Alarme de reconnaissance faciale
        public const int COMM_UPLOAD_FACESNAP_RESULT = 0x1112; // Résultat de capture faciale
        public const int COMM_ALARM_ACS = 0x5002;          // Alarme de contrôle d'accès
        public const int COMM_ALARM_FINGERPRINT_COMPARE_RESULT = 0x5003; // Résultat comparaison empreinte
        public const int COMM_ID_INFO_ALARM = 0x5004;      // Alarme d'info ID
        public const int COMM_ALARM_V30 = 0x4993;          // Alarme V30
        public const int COMM_ALARM_V40 = 0x1104;          // Alarme V40
        public const int COMM_ALARM_GATE_VEHICLE = 0x3004; // Alarme véhicule portail
        public const int COMM_ALARM_TPS = 0x1113;          // Alarme TPS

        // Événements de contrôle d'accès
        public const int MINOR_DOOR_STATUS = 0x4001;       // Statut porte
        public const int MINOR_CARD_READER = 0x4002;       // Lecteur de carte
        public const int MINOR_CARD_COMPARE = 0x4003;      // Comparaison de carte
        public const int MINOR_CARD_VALIDITY = 0x4004;     // Validité de carte
        public const int MINOR_FACE_COMPARE = 0x4005;      // Comparaison faciale
        public const int MINOR_FINGERPRINT_COMPARE = 0x4006; // Comparaison empreinte
        public const int MINOR_EMPLOYEE_NO_NOT_EXIST = 0x4007; // Numéro employé inexistant

        // Tailles de structures
        public const int MAX_CARD_READER_NUM = 4;
        public const int ACS_CARD_NO_LEN = 32;
        public const int NAME_LEN = 32;
        public const int NET_DVR_SERIALNO_LEN = 48;

        #endregion

        #region Structures de callback

        /// <summary>
        /// Structure d'alarme de contrôle d'accès
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_ACS_ALARM_INFO
        {
            public uint dwSize;
            public uint dwMajor;                // Type majeur d'alarme
            public uint dwMinor;                // Type mineur d'alarme
            public NET_DVR_TIME struTime;       // Temps de l'événement
            
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = NET_DVR_SERIALNO_LEN)]
            public byte[] sNetUser;             // Utilisateur réseau

            public IntPtr pAcsEventInfo;        // Pointeur vers info événement ACS
            public uint dwAcsEventInfoLen;      // Longueur info événement
            public uint dwCardReaderNo;         // Numéro du lecteur de carte
            public uint dwDoorNo;               // Numéro de porte

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = ACS_CARD_NO_LEN)]
            public byte[] byCardNo;             // Numéro de carte

            public byte byCardType;             // Type de carte
            public byte byWhiteListNo;          // Numéro liste blanche
            public byte byReportChannel;        // Canal de rapport
            public byte byCardReaderKind;       // Type de lecteur de carte

            public uint dwEmployeeNo;           // Numéro d'employé

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
            public byte[] byRes;                // Réservé
        }

        /// <summary>
        /// Structure de temps
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_TIME
        {
            public uint dwYear;
            public uint dwMonth;
            public uint dwDay;
            public uint dwHour;
            public uint dwMinute;
            public uint dwSecond;
        }

        /// <summary>
        /// Structure d'information d'événement de carte
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_ACS_EVENT_INFO
        {
            public uint dwSize;
            
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = ACS_CARD_NO_LEN)]
            public byte[] byCardNo;             // Numéro de carte

            public byte byCardType;             // Type de carte
            public byte byWhiteListNo;          // Numéro liste blanche
            public byte byReportChannel;        // Canal de rapport
            public byte byCardReaderKind;       // Type de lecteur de carte

            public uint dwCardReaderNo;         // Numéro du lecteur
            public uint dwDoorNo;               // Numéro de porte
            public uint dwVerifyNo;             // Numéro de vérification
            public uint dwAlarmInNo;            // Numéro d'entrée d'alarme
            public uint dwAlarmOutNo;           // Numéro de sortie d'alarme
            public uint dwCaseSensorNo;         // Numéro de capteur de boîtier
            public uint dwRs485No;              // Numéro RS485
            public uint dwMultiCardGroupNo;     // Numéro de groupe multi-carte

            public ushort wAccessChannel;       // Canal d'accès
            public byte byDeviceNo;             // Numéro de device
            public byte byDistractControlNo;    // Numéro de contrôle de distraction

            public uint dwEmployeeNo;           // Numéro d'employé

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 96)]
            public byte[] byRes;                // Réservé
        }

        /// <summary>
        /// Structure d'alarme générale
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_ALARMINFO_V30
        {
            public uint dwAlarmType;            // Type d'alarme
            public uint dwAlarmInputNumber;     // Numéro d'entrée d'alarme
            
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = MAX_CARD_READER_NUM)]
            public byte[] byAlarmOutputNumber;  // Numéros de sortie d'alarme

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = NET_DVR_SERIALNO_LEN)]
            public byte[] sDeviceIP;            // IP du device

            public NET_DVR_TIME struAlarmTime;  // Temps de l'alarme

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
            public byte[] byRes;                // Réservé
        }

        #endregion

        #region Callbacks

        /// <summary>
        /// Callback pour le message d'alarme
        /// </summary>
        /// <param name="lCommand">Commande (type d'alarme)</param>
        /// <param name="pAlarmer">Pointeur vers la structure d'alarme</param>
        /// <param name="pAlarmInfo">Pointeur vers les données d'alarme</param>
        /// <param name="dwBufLen">Longueur du buffer</param>
        /// <param name="pUser">Données utilisateur</param>
        /// <returns>true pour continuer à recevoir, false pour arrêter</returns>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate bool MSGCallBack(
            int lCommand,
            IntPtr pAlarmer,
            IntPtr pAlarmInfo,
            uint dwBufLen,
            IntPtr pUser);

        /// <summary>
        /// Callback pour les exceptions
        /// </summary>
        /// <param name="dwType">Type d'exception</param>
        /// <param name="lUserID">ID utilisateur</param>
        /// <param name="lHandle">Handle</param>
        /// <param name="pUser">Données utilisateur</param>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate void ExceptionCallBack(
            uint dwType,
            int lUserID,
            int lHandle,
            IntPtr pUser);

        #endregion

        #region Fonctions Push/Callback

        /// <summary>
        /// Configure le callback de message d'alarme
        /// </summary>
        /// <param name="fMessageCallBack">Fonction de callback</param>
        /// <param name="pUser">Données utilisateur à passer au callback</param>
        /// <returns>true si succès, false sinon</returns>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_SetDVRMessageCallBack_V30(
            MSGCallBack fMessageCallBack,
            IntPtr pUser);

        /// <summary>
        /// Configure le callback de message d'alarme (version V50)
        /// </summary>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_SetDVRMessageCallBack_V50(
            int iIndex,
            MSGCallBack fMessageCallBack,
            IntPtr pUser);

        /// <summary>
        /// Active l'écoute des événements
        /// </summary>
        /// <param name="lUserID">Handle utilisateur retourné par Login</param>
        /// <returns>Handle d'écoute (>= 0 si succès, -1 si échec)</returns>
        [DllImport(SDK_DLL)]
        public static extern int NET_DVR_SetupAlarmChan_V30(int lUserID);

        /// <summary>
        /// Active l'écoute des événements (version V41)
        /// </summary>
        [DllImport(SDK_DLL)]
        public static extern int NET_DVR_SetupAlarmChan_V41(
            int lUserID,
            ref NET_DVR_SETUPALARM_PARAM lpSetupParam);

        /// <summary>
        /// Désactive l'écoute des événements
        /// </summary>
        /// <param name="lAlarmHandle">Handle d'écoute retourné par SetupAlarmChan</param>
        /// <returns>true si succès, false sinon</returns>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_CloseAlarmChan_V30(int lAlarmHandle);

        /// <summary>
        /// Configure le callback d'exception
        /// </summary>
        /// <param name="fExceptionCallBack">Fonction de callback</param>
        /// <param name="pUser">Données utilisateur</param>
        /// <returns>true si succès, false sinon</returns>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_SetExceptionCallBack_V30(
            uint nMessage,
            int lUserID,
            ExceptionCallBack fExceptionCallBack,
            IntPtr pUser);

        /// <summary>
        /// Structure pour SetupAlarmChan_V41
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_SETUPALARM_PARAM
        {
            public uint dwSize;
            public byte byLevel;                // Niveau de priorité
            public byte byAlarmInfoType;        // Type d'info d'alarme
            public byte byRetAlarmTypeUrl;      // Retourner URL de type d'alarme
            public byte byRetDevInfoVersion;    // Version d'info device
            public byte byRetVQDAlarmType;      // Type d'alarme VQD

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
            public byte[] byRes1;               // Réservé

            public ushort wTaskNo;              // Numéro de tâche
            
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] byRes2;               // Réservé
        }

        #endregion

        #region Fonctions utilitaires

        /// <summary>
        /// Convertit un tableau de bytes en string UTF-8
        /// </summary>
        public static string BytesToString(byte[] bytes)
        {
            if (bytes == null) return string.Empty;
            
            int nullIndex = Array.IndexOf(bytes, (byte)0);
            if (nullIndex >= 0)
            {
                return System.Text.Encoding.UTF8.GetString(bytes, 0, nullIndex);
            }
            return System.Text.Encoding.UTF8.GetString(bytes);
        }

        /// <summary>
        /// Obtient la description d'un type d'événement de contrôle d'accès
        /// </summary>
        public static string GetAcsEventDescription(uint dwMinor)
        {
            switch (dwMinor)
            {
                case MINOR_DOOR_STATUS:
                    return "Door status change";
                case MINOR_CARD_READER:
                    return "Card reader event";
                case MINOR_CARD_COMPARE:
                    return "Card comparison";
                case MINOR_CARD_VALIDITY:
                    return "Card validity check";
                case MINOR_FACE_COMPARE:
                    return "Face comparison";
                case MINOR_FINGERPRINT_COMPARE:
                    return "Fingerprint comparison";
                case MINOR_EMPLOYEE_NO_NOT_EXIST:
                    return "Employee number not exist";
                default:
                    return $"Unknown event (0x{dwMinor:X})";
            }
        }

        /// <summary>
        /// Obtient la description d'un type d'alarme
        /// </summary>
        public static string GetAlarmTypeDescription(int lCommand)
        {
            switch (lCommand)
            {
                case COMM_ALARM:
                    return "General alarm";
                case COMM_ALARM_ACS:
                    return "Access control alarm";
                case COMM_ALARM_RULE:
                    return "Rule alarm";
                case COMM_ALARM_PDC:
                    return "People counting alarm";
                case COMM_ALARM_ALARMHOST:
                    return "Alarm host";
                case COMM_ALARM_FACE:
                    return "Face recognition alarm";
                case COMM_UPLOAD_FACESNAP_RESULT:
                    return "Face snap result";
                case COMM_ALARM_FINGERPRINT_COMPARE_RESULT:
                    return "Fingerprint comparison result";
                case COMM_ID_INFO_ALARM:
                    return "ID info alarm";
                case COMM_ALARM_V30:
                    return "Alarm V30";
                case COMM_ALARM_V40:
                    return "Alarm V40";
                case COMM_ALARM_GATE_VEHICLE:
                    return "Gate vehicle alarm";
                case COMM_ALARM_TPS:
                    return "TPS alarm";
                default:
                    return $"Unknown alarm (0x{lCommand:X})";
            }
        }

        #endregion
    }
}
