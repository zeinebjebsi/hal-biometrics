using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HAL.Adapters.ZKTeco
{
    /// <summary>
    /// P/Invoke wrapper for ZKTeco Pull SDK (plcommpro.dll)
    /// This provides direct access to the native SDK functions.
    /// </summary>
    internal static class ZKTecoNative
    {
        private const string DLL_NAME = "plcommpro.dll";

        #region Connection Functions

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi, SetLastError = true)]
        public static extern IntPtr Connect(string parameters);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall)]
        public static extern void Disconnect(IntPtr handle);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int PullLastError(IntPtr handle, StringBuilder buffer, int bufferSize);

        #endregion

        #region Data Operations

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int GetDeviceData(
            IntPtr handle,
            ref IntPtr buffer,
            int bufferSize,
            string tableName,
            string fieldNames,
            string filter,
            string options);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int SetDeviceData(
            IntPtr handle,
            string tableName,
            string data,
            string options);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int DeleteDeviceData(
            IntPtr handle,
            string tableName,
            string filter,
            string options);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int GetDeviceDataCount(
            IntPtr handle,
            string tableName,
            string filter,
            string options);

        #endregion

        #region Device Info

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int GetDeviceParam(
            IntPtr handle,
            ref IntPtr buffer,
            int bufferSize,
            string paramNames);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int SetDeviceParam(
            IntPtr handle,
            string paramValues);

        #endregion

        #region Door Control

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public static extern int ControlDevice(
            IntPtr handle,
            int operationId,
            int param1,
            int param2,
            int param3,
            int param4,
            string options);

        #endregion

        #region Real-Time Events

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public delegate void RealTimeEventCallback(
            IntPtr handle,
            int eventType,
            string data);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall)]
        public static extern int SetRTLogCallback(
            IntPtr handle,
            RealTimeEventCallback callback);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall)]
        public static extern int StartRTLog(IntPtr handle);

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall)]
        public static extern int StopRTLog(IntPtr handle);

        #endregion

        #region Data Tables

        public static class Tables
        {
            public const string User = "user";
            public const string Transaction = "transaction";
            public const string FirstCard = "firstcard";
            public const string MultiCard = "multicard";
            public const string InOutFun = "inoutfun";
            public const string TemplateV10 = "templatev10";
            public const string Holiday = "holiday";
            public const string Timezone = "timezone";
            public const string ACAuxIn = "ac_aux_in";
            public const string ACUnlockComb = "ac_unlock_comb";
        }

        #endregion

        #region Operation IDs

        public static class Operations
        {
            public const int Output = 1;        // Control auxiliary output
            public const int CancelAlarm = 2;   // Cancel alarm
            public const int Restart = 3;       // Restart device
            public const int PowerOff = 4;      // Power off
            public const int EnableNormal = 5;  // Enable normal state
            public const int EnablePassage = 6; // Enable passage
            public const int EnableOnlyCard = 7;
            public const int EnableOnlyFirstCard = 8;
            public const int DisableInOut = 9;
            public const int EnableInOut = 10;
            public const int EnableDevice = 11;  // Enable device for user interaction
            public const int DisableDevice = 12; // Disable device for user interaction
            public const int RefreshData = 13;   // Refresh data cache
            public const int ClearData = 14;     // Clear all data
        }

        #endregion

        #region Event Types

        public static class EventTypes
        {
            public const int Verify = 0;        // Verification event
            public const int DoorSensor = 1;    // Door sensor event
            public const int Exit = 2;          // Exit button event
            public const int Auxiliary = 3;     // Auxiliary input event
        }

        #endregion

        #region Memory Management

        [DllImport(DLL_NAME, CallingConvention = CallingConvention.StdCall)]
        public static extern void FreeData(IntPtr data);

        #endregion
    }
}
