using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HAL.Adapters.Anviz
{
    /// <summary>
    /// Wrapper natif pour le SDK Anviz tc-b_new_sdk.dll
    /// Gère les appels P/Invoke pour la communication avec les devices Anviz
    /// </summary>
    public static class AnvizNative
    {
        private const string SDK_DLL = "tc-b_new_sdk.dll";

        #region Constantes

        // Codes de retour
        public const int CKT_SUCCESS = 0;
        public const int CKT_ERROR = -1;
        public const int CKT_ERROR_NO_DEVICE = -2;
        public const int CKT_ERROR_INVALID_PARAM = -3;
        public const int CKT_ERROR_NO_DATA = -4;
        public const int CKT_ERROR_TIMEOUT = -5;
        public const int CKT_ERROR_COMM = -6;
        public const int CKT_ERROR_NOT_SUPPORT = -7;

        // Tailles de buffer
        public const int MAX_NAME_LEN = 32;
        public const int MAX_CARD_LEN = 20;
        public const int MAX_PASSWORD_LEN = 8;
        public const int MAX_DEVICE_SN = 32;

        // Types de vérification
        public const int VERIFY_TYPE_FP = 0;        // Empreinte digitale
        public const int VERIFY_TYPE_CARD = 1;      // Carte
        public const int VERIFY_TYPE_PASSWORD = 2;  // Mot de passe
        public const int VERIFY_TYPE_FACE = 3;      // Reconnaissance faciale

        #endregion

        #region Structures

        /// <summary>
        /// Structure d'information du device
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct DEVICE_INFO
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAX_DEVICE_SN)]
            public string SerialNumber;         // Numéro de série

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string FirmwareVersion;      // Version firmware

            public uint UserCount;              // Nombre d'utilisateurs
            public uint LogCount;               // Nombre de logs
            public uint FPCount;                // Nombre d'empreintes
            public uint CardCount;              // Nombre de cartes
            public uint FaceCount;              // Nombre de visages

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
            public byte[] Reserved;             // Réservé
        }

        /// <summary>
        /// Structure d'information utilisateur
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct USER_INFO
        {
            public uint UserId;                 // ID utilisateur

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAX_NAME_LEN)]
            public string Name;                 // Nom

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAX_CARD_LEN)]
            public string CardNo;               // Numéro de carte

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAX_PASSWORD_LEN)]
            public string Password;             // Mot de passe

            public byte Privilege;              // Privilège (0=User, 1=Admin)
            public byte Enabled;                // Activé (0=Non, 1=Oui)

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] Reserved;             // Réservé
        }

        /// <summary>
        /// Structure de log d'attendance
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct ATTENDANCE_LOG
        {
            public uint UserId;                 // ID utilisateur
            public uint Year;                   // Année
            public uint Month;                  // Mois
            public uint Day;                    // Jour
            public uint Hour;                   // Heure
            public uint Minute;                 // Minute
            public uint Second;                 // Seconde
            public byte VerifyType;             // Type de vérification
            public byte InOut;                  // Entrée/Sortie (0=In, 1=Out)

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Reserved;             // Réservé
        }

        #endregion

        #region Callbacks

        /// <summary>
        /// Callback pour les événements temps réel
        /// </summary>
        /// <param name="deviceId">ID du device</param>
        /// <param name="eventType">Type d'événement</param>
        /// <param name="pData">Pointeur vers les données</param>
        /// <param name="dataLen">Longueur des données</param>
        /// <param name="pUser">Données utilisateur</param>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate void EventCallback(
            int deviceId,
            int eventType,
            IntPtr pData,
            int dataLen,
            IntPtr pUser);

        #endregion

        #region Fonctions de base

        /// <summary>
        /// Initialise le SDK
        /// </summary>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_Init();

        /// <summary>
        /// Nettoie le SDK
        /// </summary>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_Uninit();

        /// <summary>
        /// Connexion au device via TCP/IP
        /// </summary>
        /// <param name="ipAddress">Adresse IP</param>
        /// <param name="port">Port (généralement 5010)</param>
        /// <param name="timeout">Timeout en secondes</param>
        /// <returns>Handle du device (>= 0) si succès, code d'erreur sinon</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int CKT_ConnectTCP(
            string ipAddress,
            int port,
            int timeout);

        /// <summary>
        /// Déconnexion du device
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_Disconnect(int deviceHandle);

        /// <summary>
        /// Obtient les informations du device
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="pDeviceInfo">Pointeur vers structure DEVICE_INFO</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_GetDeviceInfo(
            int deviceHandle,
            ref DEVICE_INFO pDeviceInfo);

        #endregion

        #region Gestion des utilisateurs

        /// <summary>
        /// Obtient le nombre d'utilisateurs
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="pCount">Pointeur vers le compteur</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_GetUserCount(
            int deviceHandle,
            ref int pCount);

        /// <summary>
        /// Obtient les informations d'un utilisateur
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="userId">ID utilisateur</param>
        /// <param name="pUserInfo">Pointeur vers structure USER_INFO</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_GetUserInfo(
            int deviceHandle,
            uint userId,
            ref USER_INFO pUserInfo);

        /// <summary>
        /// Ajoute un utilisateur
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="pUserInfo">Pointeur vers structure USER_INFO</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_SetUserInfo(
            int deviceHandle,
            ref USER_INFO pUserInfo);

        /// <summary>
        /// Supprime un utilisateur
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="userId">ID utilisateur</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_DeleteUser(
            int deviceHandle,
            uint userId);

        /// <summary>
        /// Supprime tous les utilisateurs
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_DeleteAllUsers(int deviceHandle);

        #endregion

        #region Logs d'attendance

        /// <summary>
        /// Obtient le nombre de logs
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="pCount">Pointeur vers le compteur</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_GetLogCount(
            int deviceHandle,
            ref int pCount);

        /// <summary>
        /// Lit les logs d'attendance
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="pLogs">Buffer pour recevoir les logs</param>
        /// <param name="bufferSize">Taille du buffer</param>
        /// <param name="pReadCount">Nombre de logs lus</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_ReadAttendanceLogs(
            int deviceHandle,
            [Out] ATTENDANCE_LOG[] pLogs,
            int bufferSize,
            ref int pReadCount);

        /// <summary>
        /// Efface tous les logs
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_ClearAttendanceLogs(int deviceHandle);

        #endregion

        #region Opérations device

        /// <summary>
        /// Redémarre le device
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_Reboot(int deviceHandle);

        /// <summary>
        /// Synchronise l'heure du device
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="year">Année</param>
        /// <param name="month">Mois</param>
        /// <param name="day">Jour</param>
        /// <param name="hour">Heure</param>
        /// <param name="minute">Minute</param>
        /// <param name="second">Seconde</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_SetDeviceTime(
            int deviceHandle,
            int year,
            int month,
            int day,
            int hour,
            int minute,
            int second);

        #endregion

        #region Fonctions Push/Callback

        /// <summary>
        /// Configure le callback d'événements
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <param name="callback">Fonction de callback</param>
        /// <param name="pUser">Données utilisateur</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_RegisterEventCallback(
            int deviceHandle,
            EventCallback callback,
            IntPtr pUser);

        /// <summary>
        /// Démarre l'écoute des événements temps réel
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_StartListenEvents(int deviceHandle);

        /// <summary>
        /// Arrête l'écoute des événements
        /// </summary>
        /// <param name="deviceHandle">Handle du device</param>
        /// <returns>CKT_SUCCESS si succès</returns>
        [DllImport(SDK_DLL, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CKT_StopListenEvents(int deviceHandle);

        #endregion

        #region Fonctions utilitaires

        /// <summary>
        /// Obtient la description d'un code d'erreur
        /// </summary>
        public static string GetErrorDescription(int errorCode)
        {
            switch (errorCode)
            {
                case CKT_SUCCESS:
                    return "Success";
                case CKT_ERROR:
                    return "General error";
                case CKT_ERROR_NO_DEVICE:
                    return "Device not found or not connected";
                case CKT_ERROR_INVALID_PARAM:
                    return "Invalid parameter";
                case CKT_ERROR_NO_DATA:
                    return "No data available";
                case CKT_ERROR_TIMEOUT:
                    return "Operation timeout";
                case CKT_ERROR_COMM:
                    return "Communication error";
                case CKT_ERROR_NOT_SUPPORT:
                    return "Operation not supported";
                default:
                    return $"Unknown error (code: {errorCode})";
            }
        }

        /// <summary>
        /// Vérifie si le code de retour indique un succès
        /// </summary>
        public static bool IsSuccess(int returnCode)
        {
            return returnCode == CKT_SUCCESS || returnCode >= 0;
        }

        #endregion
    }
}
