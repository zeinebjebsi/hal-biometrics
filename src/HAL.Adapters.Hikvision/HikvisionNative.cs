using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HAL.Adapters.Hikvision
{
    /// <summary>
    /// Wrapper natif pour le SDK Hikvision HCNetSDK.dll
    /// (Minimum viable: Init/Login/Logout + GetDeviceCfg(Time) + SetTime + Reboot)
    /// </summary>
    public static class HikvisionNative
    {
        private const string SDK_DLL = "HCNetSDK.dll";

        #region Constantes (HCNetSDK classiques)

        // Device CFG / Time CFG (valeurs standard HCNetSDK)
        public const uint NET_DVR_GET_DEVICECFG = 100;
        public const uint NET_DVR_GET_TIMECFG = 118;
        public const uint NET_DVR_SET_TIMECFG = 119;

        // Card CFG commands
        public const uint NET_DVR_GET_CARD_CFG = 2118;
        public const uint NET_DVR_SET_CARD_CFG = 2119;

        // Erreurs (subset)
        public const int NET_DVR_NOERROR = 0;
        public const int NET_DVR_PASSWORD_ERROR = 1;
        public const int NET_DVR_NOINIT = 3;
        public const int NET_DVR_NETWORK_FAIL_CONNECT = 7;

        public const int SERIALNO_LEN = 48;
        public const int NAME_LEN = 32;
        public const int PASSWD_LEN = 16;

        #endregion

        #region Structures

        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_DEVICEINFO_V30
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = SERIALNO_LEN)]
            public byte[] sSerialNumber;

            public byte byAlarmInPortNum;
            public byte byAlarmOutPortNum;
            public byte byDiskNum;
            public byte byDVRType;
            public byte byChanNum;
            public byte byStartChan;
            public byte byAudioChanNum;
            public byte byIPChanNum;
            public byte byZeroChanNum;
            public byte byMainProto;
            public byte bySubProto;
            public byte bySupport;
            public byte bySupport1;
            public byte bySupport2;
            public ushort wDevType;

            public byte bySupport3;
            public byte byMultiStreamProto;
            public byte byStartDChan;
            public byte byStartDTalkChan;
            public byte byHighDChanNum;
            public byte bySupport4;
            public byte byLanguageType;
            public byte byVoiceInChanNum;

            public byte byStartVoiceInChanNo;
            public byte bySupport5;
            public byte bySupport6;
            public byte byMirrorChanNum;
            public ushort wStartMirrorChanNo;
            public byte bySupport7;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9)]
            public byte[] byRes2;
        }

        /// <summary>
        /// Configuration device basique (utilisée par NET_DVR_GET_DEVICECFG).
        /// NB: certains SDK ont V30/V40. Celle-ci suffit souvent pour modèle/nom.
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct NET_DVR_DEVICECFG
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 48)]
            public string sDVRName;

            public uint dwDVRID;
            public uint dwRecycleRecord;
            public byte byRecycleRecord;
            public byte byRecordOverWrite;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public byte[] byRes;

            public ushort wDevNo;
            public byte byRes1;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public byte[] byRes2;
        }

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
        /// Card configuration condition structure
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_DVR_CARD_CFG_COND
        {
            public uint dwSize;
            public uint dwCardNum;
            public byte byCheckCardNo;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
            public byte[] byRes1;
            public IntPtr dwHandle;
            public byte byCardType;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 119)]
            public byte[] byRes2;
        }

        /// <summary>
        /// Card configuration structure - simplified for compatibility
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct NET_DVR_CARD_CFG
        {
            public uint dwSize;
            public uint dwModifyCardNo;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string byCardNo;
            public byte byCardValid;
            public byte byCardType;
            public byte byLeaderCard;
            public byte byRes1;
            public uint dwDoorRight;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] byCardRightPlan;
            public uint dwEmployeeNo;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string byName;
            public ushort wDepartmentNo;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] byRes2;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public byte[] byCardPassword;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 255)]
            public byte[] byCardNoEx;
            public byte byCardModelType;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 42)]
            public byte[] byRes3;
        }

        #endregion

        #region Fonctions principales

        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_Init();

        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_Cleanup();

        [DllImport(SDK_DLL)]
        public static extern uint NET_DVR_GetLastError();

        [DllImport(SDK_DLL)]
        public static extern int NET_DVR_Login_V30(
            string sDVRIP,
            ushort wDVRPort,
            string sUserName,
            string sPassword,
            ref NET_DVR_DEVICEINFO_V30 lpDeviceInfo);

        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_Logout(int lUserID);

        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_SetConnectTime(uint nConnectTime, uint nReconnectTime);

        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_SetReconnect(uint dwInterval, bool bEnableRecon);

        /// <summary>
        /// Reboot device
        /// </summary>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_RebootDVR(int lUserID);

        /// <summary>
        /// Read config (device/time/etc)
        /// </summary>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_GetDVRConfig(
            int lUserID,
            uint dwCommand,
            int lChannel,
            IntPtr lpOutBuffer,
            uint dwOutBufferSize,
            ref uint lpBytesReturned);

        /// <summary>
        /// Write config (time etc)
        /// </summary>
        [DllImport(SDK_DLL)]
        public static extern bool NET_DVR_SetDVRConfig(
            int lUserID,
            uint dwCommand,
            int lChannel,
            IntPtr lpInBuffer,
            uint dwInBufferSize);

        /// <summary>
        /// Send card data to device (simplified wrapper)
        /// </summary>
        public static bool NET_DVR_SetCard(int lUserID, int employeeNo, string cardNumber)
        {
            // Prepare card configuration
            var cardCfg = new NET_DVR_CARD_CFG
            {
                dwSize = (uint)Marshal.SizeOf(typeof(NET_DVR_CARD_CFG)),
                dwModifyCardNo = 0,
                byCardNo = cardNumber,
                byCardValid = 1,
                byCardType = 0,
                byLeaderCard = 0,
                dwDoorRight = 1,
                dwEmployeeNo = (uint)employeeNo,
                byName = "",
                wDepartmentNo = 0,
                byCardPassword = new byte[2],
                byCardModelType = 0
            };

            // Initialize arrays
            cardCfg.byCardRightPlan = new byte[32];
            cardCfg.byCardNoEx = new byte[255];
            cardCfg.byRes2 = new byte[6];
            cardCfg.byRes3 = new byte[42];

            int size = Marshal.SizeOf(typeof(NET_DVR_CARD_CFG));
            IntPtr ptr = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(cardCfg, ptr, false);

                return NET_DVR_SetDVRConfig(
                    lUserID,
                    NET_DVR_SET_CARD_CFG,
                    0,
                    ptr,
                    (uint)size);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        #endregion

        #region Helpers (marshal)

        public static string BytesToAnsiString(byte[] bytes)
        {
            if (bytes == null) return null;
            var s = Encoding.ASCII.GetString(bytes);
            return s.TrimEnd('\0').Trim();
        }

        public static bool TryGetDeviceCfg(int userId, out NET_DVR_DEVICECFG cfg, out string error)
        {
            cfg = default;
            error = null;

            uint returned = 0;
            int size = Marshal.SizeOf(typeof(NET_DVR_DEVICECFG));
            IntPtr ptr = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(new NET_DVR_DEVICECFG(), ptr, false);

                bool ok = NET_DVR_GetDVRConfig(
                    userId,
                    NET_DVR_GET_DEVICECFG,
                    0,
                    ptr,
                    (uint)size,
                    ref returned);

                if (!ok)
                {
                    var code = NET_DVR_GetLastError();
                    error = GetErrorDescription(code);
                    return false;
                }

                cfg = (NET_DVR_DEVICECFG)Marshal.PtrToStructure(ptr, typeof(NET_DVR_DEVICECFG));
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public static bool TryGetTime(int userId, out NET_DVR_TIME time, out string error)
        {
            time = default;
            error = null;

            uint returned = 0;
            int size = Marshal.SizeOf(typeof(NET_DVR_TIME));
            IntPtr ptr = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(new NET_DVR_TIME(), ptr, false);

                bool ok = NET_DVR_GetDVRConfig(
                    userId,
                    NET_DVR_GET_TIMECFG,
                    0,
                    ptr,
                    (uint)size,
                    ref returned);

                if (!ok)
                {
                    var code = NET_DVR_GetLastError();
                    error = GetErrorDescription(code);
                    return false;
                }

                time = (NET_DVR_TIME)Marshal.PtrToStructure(ptr, typeof(NET_DVR_TIME));
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public static bool TrySetTime(int userId, DateTime dt, out string error)
        {
            error = null;

            var time = new NET_DVR_TIME
            {
                dwYear = (uint)dt.Year,
                dwMonth = (uint)dt.Month,
                dwDay = (uint)dt.Day,
                dwHour = (uint)dt.Hour,
                dwMinute = (uint)dt.Minute,
                dwSecond = (uint)dt.Second
            };

            int size = Marshal.SizeOf(typeof(NET_DVR_TIME));
            IntPtr ptr = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(time, ptr, false);

                bool ok = NET_DVR_SetDVRConfig(
                    userId,
                    NET_DVR_SET_TIMECFG,
                    0,
                    ptr,
                    (uint)size);

                if (!ok)
                {
                    var code = NET_DVR_GetLastError();
                    error = GetErrorDescription(code);
                    return false;
                }

                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        #endregion

        #region Error messages

        public static string GetErrorDescription(uint errorCode)
        {
            switch ((int)errorCode)
            {
                case NET_DVR_NOERROR: return "No error";
                case NET_DVR_PASSWORD_ERROR: return "Username or password error";
                case NET_DVR_NOINIT: return "SDK not initialized";
                case NET_DVR_NETWORK_FAIL_CONNECT: return "Connection failed";
                default: return $"HCNetSDK error (code: {errorCode})";
            }
        }

        public static string BytesToString(byte[] bytes)
        {
            if (bytes == null) return string.Empty;
            int nullIndex = Array.IndexOf(bytes, (byte)0);
            if (nullIndex >= 0)
            {
                return Encoding.ASCII.GetString(bytes, 0, nullIndex);
            }
            return Encoding.ASCII.GetString(bytes);
        }



        #endregion
    }
}
