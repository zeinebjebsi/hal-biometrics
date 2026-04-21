using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HAL.Adapters.ZKTeco
{
    /// <summary>
    /// P/Invoke wrapper for ZKTeco Push SDK (zkemkeeper.dll)
    /// This is for standalone devices (fingerprint/face terminals).
    /// </summary>
    internal static class ZKTecoNativePush
    {
        private const string DLL_NAME = "zkemkeeper.dll";

        #region Connection Functions

        [DllImport(DLL_NAME)]
        public static extern bool Connect_Net(
            int dwMachineNumber,
            string IPAdd,
            int Port);

        [DllImport(DLL_NAME)]
        public static extern bool Connect_Com(
            int dwMachineNumber,
            int Port,
            int BaudRate);

        [DllImport(DLL_NAME)]
        public static extern void Disconnect();

        [DllImport(DLL_NAME)]
        public static extern bool SetCommPassword(int dwCommKey);

        [DllImport(DLL_NAME)]
        public static extern void GetLastError(ref int dwErrorCode);

        #endregion

        #region Device Info

        [DllImport(DLL_NAME)]
        public static extern bool GetSerialNumber(
            int dwMachineNumber,
            StringBuilder dwSerialNumber);

        [DllImport(DLL_NAME)]
        public static extern bool GetDeviceMAC(
            int dwMachineNumber,
            StringBuilder MAC);

        [DllImport(DLL_NAME)]
        public static extern bool GetFirmwareVersion(
            int dwMachineNumber,
            ref string strVersion);

        [DllImport(DLL_NAME)]
        public static extern bool GetProductCode(
            int dwMachineNumber,
            StringBuilder ProductCode);

        [DllImport(DLL_NAME)]
        public static extern bool GetDeviceIP(
            int dwMachineNumber,
            StringBuilder IPAddr);

        #endregion

        #region User Management

        [DllImport(DLL_NAME)]
        public static extern bool ReadAllUserID(int dwMachineNumber);

        [DllImport(DLL_NAME)]
        public static extern bool SSR_GetAllUserInfo(
            int dwMachineNumber,
            StringBuilder dwEnrollNumber,
            StringBuilder Name,
            StringBuilder Password,
            ref int Privilege,
            ref bool Enabled);

        [DllImport(DLL_NAME)]
        public static extern bool GetUserInfo(
            int dwMachineNumber,
            int dwEnrollNumber,
            StringBuilder Name,
            StringBuilder Password,
            ref int Privilege,
            ref bool Enabled);

        [DllImport(DLL_NAME)]
        public static extern bool SSR_SetUserInfo(
            int dwMachineNumber,
            string dwEnrollNumber,
            string Name,
            string Password,
            int Privilege,
            bool Enabled);

        [DllImport(DLL_NAME)]
        public static extern bool SSR_DeleteEnrollData(
            int dwMachineNumber,
            string dwEnrollNumber,
            int dwBackupNumber);

        [DllImport(DLL_NAME)]
        public static extern bool GetStrCardNumber(
            ref string ACardNumber);

        [DllImport(DLL_NAME)]
        public static extern bool SetStrCardNumber(
            string ACardNumber);

        #endregion

        #region Attendance Logs

        [DllImport(DLL_NAME)]
        public static extern bool ReadGeneralLogData(int dwMachineNumber);

        [DllImport(DLL_NAME)]
        public static extern bool SSR_GetGeneralLogData(
            int dwMachineNumber,
            StringBuilder dwEnrollNumber,
            ref int dwVerifyMode,
            ref int dwInOutMode,
            ref int dwYear,
            ref int dwMonth,
            ref int dwDay,
            ref int dwHour,
            ref int dwMinute,
            ref int dwSecond,
            ref int dwWorkCode);

        [DllImport(DLL_NAME)]
        public static extern bool ReadNewGLogData(int dwMachineNumber);

        [DllImport(DLL_NAME)]
        public static extern bool ClearGLog(int dwMachineNumber);

        #endregion

        #region Statistics

        [DllImport(DLL_NAME)]
        public static extern bool GetDeviceStatus(
            int dwMachineNumber,
            int dwStatus,
            ref int dwValue);

        // Status codes for GetDeviceStatus
        public static class StatusCodes
        {
            public const int UserCount = 1;
            public const int FPCount = 2;
            public const int AttLogCount = 6;
            public const int FaceCount = 21;
        }

        #endregion

        #region Device Control

        [DllImport(DLL_NAME)]
        public static extern bool RestartDevice(int dwMachineNumber);

        [DllImport(DLL_NAME)]
        public static extern bool PowerOffDevice(int dwMachineNumber);

        [DllImport(DLL_NAME)]
        public static extern bool SetDeviceTime(int dwMachineNumber);

        [DllImport(DLL_NAME)]
        public static extern bool SetDeviceTime2(
            int dwMachineNumber,
            int dwYear,
            int dwMonth,
            int dwDay,
            int dwHour,
            int dwMinute,
            int dwSecond);

        [DllImport(DLL_NAME)]
        public static extern bool GetDeviceTime(
            int dwMachineNumber,
            ref int dwYear,
            ref int dwMonth,
            ref int dwDay,
            ref int dwHour,
            ref int dwMinute,
            ref int dwSecond);

        #endregion

        #region Door Control

        [DllImport(DLL_NAME)]
        public static extern bool ACUnlock(
            int dwMachineNumber,
            int Delay);

        [DllImport(DLL_NAME)]
        public static extern bool EnableDevice(
            int dwMachineNumber,
            bool bFlag);

        #endregion

        #region Real-time Events

        [DllImport(DLL_NAME)]
        public static extern bool RegEvent(
            int dwMachineNumber,
            int EventMask);

        // Event mask flags
        public static class EventMasks
        {
            public const int OnFinger = 0x0001;
            public const int OnVerify = 0x0002;
            public const int OnAttTransaction = 0x0004;
            public const int OnKeyPress = 0x0008;
            public const int OnEnrollFinger = 0x0010;
            public const int OnHIDNum = 0x0020;
            public const int OnWriteCard = 0x0040;
            public const int OnEmptyCard = 0x0080;
            public const int OnDoor = 0x0100;
            public const int OnAlarm = 0x0200;
        }

        #endregion

        #region Error Codes

        public static class ErrorCodes
        {
            public const int Success = 0;
            public const int NotConnected = 1;
            public const int DataError = 4;
            public const int Timeout = 5;
            public const int InvalidParam = 6;
            public const int NoData = 7;
        }

        #endregion
    }
}
