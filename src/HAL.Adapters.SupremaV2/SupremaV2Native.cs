using System;
using System.Runtime.InteropServices;

namespace HAL.Adapters.SupremaV2
{
    /// <summary>
    /// Wrapper natif pour le SDK Suprema V2 BS_SDK_V2.dll
    /// Gère les appels P/Invoke pour la communication avec les devices Suprema
    /// </summary>
    public static class SupremaV2Native
    {
        private const string SDK_DLL = "BS_SDK_V2.dll";

        #region Constantes

        // Codes de retour
        public const int BS_SUCCESS = 0;
        public const int BS_ERR_INVALID_HANDLE = -1;
        public const int BS_ERR_ALREADY_CONNECTED = -2;
        public const int BS_ERR_NO_MORE_SOCKET = -3;
        public const int BS_ERR_INVALID_ADDR = -4;
        public const int BS_ERR_CANNOT_CONNECT = -5;
        public const int BS_ERR_SOCKET = -6;
        public const int BS_ERR_NOT_CONNECTED = -7;
        public const int BS_ERR_INVALID_PARAM = -8;
        public const int BS_ERR_TIMEOUT = -9;
        public const int BS_ERR_INVALID_DATA = -10;
        public const int BS_ERR_NOT_SUPPORTED = -11;
        public const int BS_ERR_BUSY = -12;
        public const int BS_ERR_FAIL = -13;
        public const int BS_ERR_AUTH = -14;
        public const int BS_ERR_NO_USER = -15;
        public const int BS_ERR_FULL = -16;

        // Types de connexion
        public const int BS_TCP_SERVER_PORT_DEFAULT = 51211;
        public const int BS_TCP_SLAVE_PORT_DEFAULT = 51212;
        public const int BS_TCP_SSL_PORT_DEFAULT = 51213;

        // Types de device
        public const int BS_DEVICE_BIOSTATION = 0;
        public const int BS_DEVICE_BIOSTATION2 = 1;
        public const int BS_DEVICE_BIOLITE = 2;
        public const int BS_DEVICE_XSTATION = 3;
        public const int BS_DEVICE_BIOSTATION_T2 = 4;
        public const int BS_DEVICE_FACESTATION = 5;
        public const int BS_DEVICE_BIOSTATION_A2 = 6;
        public const int BS_DEVICE_FACESTATION2 = 7;

        // Modes de vérification
        public const int BS_AUTH_MODE_PROHIBITED = 0;
        public const int BS_AUTH_MODE_BIOMETRIC_ONLY = 1;
        public const int BS_AUTH_MODE_BIOMETRIC_PIN = 2;
        public const int BS_AUTH_MODE_CARD_ONLY = 3;
        public const int BS_AUTH_MODE_CARD_BIOMETRIC = 4;
        public const int BS_AUTH_MODE_CARD_PIN = 5;
        public const int BS_AUTH_MODE_CARD_BIOMETRIC_OR_PIN = 6;
        public const int BS_AUTH_MODE_CARD_BIOMETRIC_PIN = 7;
        public const int BS_AUTH_MODE_ID_BIOMETRIC = 8;
        public const int BS_AUTH_MODE_ID_PIN = 9;
        public const int BS_AUTH_MODE_ID_BIOMETRIC_OR_PIN = 10;
        public const int BS_AUTH_MODE_ID_BIOMETRIC_PIN = 11;

        // Tailles
        public const int BS_USER_NAME_LEN = 48;
        public const int BS_USER_ID_LEN = 32;
        public const int BS_CARD_LEN = 32;
        public const int BS_PIN_LEN = 16;
        public const int BS_MAX_USER = 500000;

        #endregion

        #region Structures

        /// <summary>
        /// Structure d'information du device
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct BSDeviceInfo
        {
            public uint id;
            public uint deviceType;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string deviceName;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string macAddr;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string ipAddr;

            public int port;
            public uint connected;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string firmwareVersion;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string kernelVersion;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string bsVersion;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string productName;

            public uint productID;
            public uint platform;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
            public byte[] reserved;
        }

        /// <summary>
        /// Structure d'information utilisateur
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct BSUser
        {
            public uint headerVersion;
            public uint userID;
            public byte authMode;
            public byte securityLevel;
            public byte status;
            public byte reserved1;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = BS_USER_NAME_LEN)]
            public string name;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = BS_USER_ID_LEN)]
            public string userIDString;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = BS_CARD_LEN)]
            public byte[] card;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = BS_PIN_LEN)]
            public byte[] pin;

            public uint startTime;
            public uint expiryTime;
            public uint fingerChecksum;
            public uint faceChecksum;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] reserved;
        }

        /// <summary>
        /// Structure de log d'attendance
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct BSLogRecord
        {
            public uint headerVersion;
            public uint timestamp;
            public ushort eventCode;
            public byte subCode;
            public byte reserved1;
            public uint userID;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = BS_USER_ID_LEN)]
            public string userIDString;

            public uint tnaKey;
            public uint imageSlot;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] reserved;
        }

        /// <summary>
        /// Structure de date/heure
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct BSDateTime
        {
            public ushort year;
            public byte month;
            public byte day;
            public byte hour;
            public byte minute;
            public byte second;
            public byte reserved;
        }

        #endregion

        #region Callbacks

        /// <summary>
        /// Callback pour les événements temps réel
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void BSRealTimeLogCallback(int handle, ref BSLogRecord log, IntPtr userData);

        /// <summary>
        /// Callback pour les événements de connexion
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void BSConnectCallback(int handle, int status, IntPtr userData);

        #endregion

        #region Fonctions de base

        /// <summary>
        /// Initialise le SDK
        /// </summary>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_Init();

        /// <summary>
        /// Nettoie le SDK
        /// </summary>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_Exit();

        /// <summary>
        /// Crée un handle de connexion
        /// </summary>
        /// <returns>Handle (>= 0) si succès, code d'erreur sinon</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_OpenDevice();

        /// <summary>
        /// Ferme un handle de connexion
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_CloseDevice(int handle);

        /// <summary>
        /// Connexion au device via TCP/IP
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="ipAddress">Adresse IP</param>
        /// <param name="port">Port</param>
        /// <param name="timeout">Timeout en millisecondes</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int BS_ConnectTCP(int handle, string ipAddress, int port, int timeout);

        /// <summary>
        /// Déconnexion du device
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_Disconnect(int handle);

        /// <summary>
        /// Obtient les informations du device
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="deviceInfo">Pointeur vers structure BSDeviceInfo</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_GetDeviceInfo(int handle, ref BSDeviceInfo deviceInfo);

        #endregion

        #region Authentification

        /// <summary>
        /// Authentification avec mot de passe
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="password">Mot de passe admin</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int BS_Auth(int handle, string password);

        #endregion

        #region Gestion des utilisateurs

        /// <summary>
        /// Obtient le nombre d'utilisateurs
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="count">Pointeur vers le compteur</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_GetUserCount(int handle, ref int count);

        /// <summary>
        /// Obtient les informations d'un utilisateur
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="userID">ID utilisateur</param>
        /// <param name="user">Pointeur vers structure BSUser</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_GetUser(int handle, uint userID, ref BSUser user);

        /// <summary>
        /// Enregistre un utilisateur
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="user">Pointeur vers structure BSUser</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_SetUser(int handle, ref BSUser user);

        /// <summary>
        /// Supprime un utilisateur
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="userID">ID utilisateur</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_DeleteUser(int handle, uint userID);

        /// <summary>
        /// Supprime tous les utilisateurs
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_DeleteAllUser(int handle);

        #endregion

        #region Logs d'attendance

        /// <summary>
        /// Obtient le nombre de logs
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="count">Pointeur vers le compteur</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_GetLogCount(int handle, ref int count);

        /// <summary>
        /// Lit les logs d'attendance
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="startIndex">Index de départ</param>
        /// <param name="count">Nombre de logs à lire</param>
        /// <param name="logs">Buffer pour recevoir les logs</param>
        /// <param name="readCount">Nombre de logs lus</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_GetLog(int handle, int startIndex, int count, [Out] BSLogRecord[] logs, ref int readCount);

        /// <summary>
        /// Efface tous les logs
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_DeleteAllLog(int handle);

        #endregion

        #region Opérations device

        /// <summary>
        /// Redémarre le device
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_Reboot(int handle);

        /// <summary>
        /// Obtient l'heure du device
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="dateTime">Pointeur vers structure BSDateTime</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_GetTime(int handle, ref BSDateTime dateTime);

        /// <summary>
        /// Définit l'heure du device
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="dateTime">Pointeur vers structure BSDateTime</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_SetTime(int handle, ref BSDateTime dateTime);

        #endregion

        #region Fonctions Push/Callback

        /// <summary>
        /// Configure le callback pour les logs temps réel
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="callback">Fonction de callback</param>
        /// <param name="userData">Données utilisateur</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_SetRealTimeLogCallback(int handle, BSRealTimeLogCallback callback, IntPtr userData);

        /// <summary>
        /// Active le mode temps réel
        /// </summary>
        /// <param name="handle">Handle du device</param>
        /// <param name="enable">1 = activer, 0 = désactiver</param>
        /// <returns>BS_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int BS_EnableRealTimeLog(int handle, int enable);

        #endregion

        #region Fonctions utilitaires

        /// <summary>
        /// Obtient la description d'un code d'erreur
        /// </summary>
        public static string GetErrorDescription(int errorCode)
        {
            switch (errorCode)
            {
                case BS_SUCCESS:
                    return "Success";
                case BS_ERR_INVALID_HANDLE:
                    return "Invalid handle";
                case BS_ERR_ALREADY_CONNECTED:
                    return "Already connected";
                case BS_ERR_NO_MORE_SOCKET:
                    return "No more socket available";
                case BS_ERR_INVALID_ADDR:
                    return "Invalid address";
                case BS_ERR_CANNOT_CONNECT:
                    return "Cannot connect to device";
                case BS_ERR_SOCKET:
                    return "Socket error";
                case BS_ERR_NOT_CONNECTED:
                    return "Not connected";
                case BS_ERR_INVALID_PARAM:
                    return "Invalid parameter";
                case BS_ERR_TIMEOUT:
                    return "Operation timeout";
                case BS_ERR_INVALID_DATA:
                    return "Invalid data";
                case BS_ERR_NOT_SUPPORTED:
                    return "Operation not supported";
                case BS_ERR_BUSY:
                    return "Device busy";
                case BS_ERR_FAIL:
                    return "Operation failed";
                case BS_ERR_AUTH:
                    return "Authentication failed";
                case BS_ERR_NO_USER:
                    return "User not found";
                case BS_ERR_FULL:
                    return "Device full";
                default:
                    return $"Unknown error (code: {errorCode})";
            }
        }

        /// <summary>
        /// Vérifie si le code de retour indique un succès
        /// </summary>
        public static bool IsSuccess(int returnCode)
        {
            return returnCode == BS_SUCCESS;
        }

        /// <summary>
        /// Convertit un timestamp Suprema en DateTime
        /// </summary>
        public static DateTime ConvertTimestamp(uint timestamp)
        {
            // Suprema utilise un timestamp Unix
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(timestamp).ToLocalTime();
        }

        /// <summary>
        /// Convertit un BSDateTime en DateTime
        /// </summary>
        public static DateTime ConvertDateTime(BSDateTime dt)
        {
            return new DateTime(dt.year, dt.month, dt.day, dt.hour, dt.minute, dt.second);
        }

        /// <summary>
        /// Crée un BSDateTime depuis DateTime
        /// </summary>
        public static BSDateTime CreateDateTime(DateTime dt)
        {
            return new BSDateTime
            {
                year = (ushort)dt.Year,
                month = (byte)dt.Month,
                day = (byte)dt.Day,
                hour = (byte)dt.Hour,
                minute = (byte)dt.Minute,
                second = (byte)dt.Second
            };
        }

        #endregion
    }
}
