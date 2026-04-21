using System;
using System.IO;
using System.Runtime.InteropServices;

namespace HAL.Adapters.ZKTeco
{
    /// <summary>
    /// Handles architecture detection and SDK loading for ZKTeco devices.
    /// </summary>
    public static class SdkArchitecture
    {
        /// <summary>
        /// Gets whether the current process is running as 32-bit.
        /// </summary>
        public static bool Is32BitProcess => IntPtr.Size == 4;

        /// <summary>
        /// Gets whether the current process is running as 64-bit.
        /// </summary>
        public static bool Is64BitProcess => IntPtr.Size == 8;

        /// <summary>
        /// Gets the current process architecture as a string.
        /// </summary>
        public static string ProcessArchitecture => Is32BitProcess ? "x86" : "x64";

        /// <summary>
        /// Validates that the current process architecture is compatible with the ZKTeco SDK.
        /// ZKTeco SDKs (plcommpro.dll, zkemkeeper.dll) are typically 32-bit only.
        /// </summary>
        /// <returns>True if compatible, false otherwise.</returns>
        public static bool ValidateArchitecture()
        {
            // ZKTeco SDKs are 32-bit only
            return Is32BitProcess;
        }

        /// <summary>
        /// Gets an error message explaining the architecture incompatibility.
        /// </summary>
        public static string GetArchitectureErrorMessage()
        {
            if (Is64BitProcess)
            {
                return "ZKTeco SDK requires a 32-bit (x86) process. " +
                       "The current process is running as 64-bit. " +
                       "Please compile your application with PlatformTarget=x86 or use AnyCPU with Prefer32Bit=true.";
            }
            return null;
        }

        /// <summary>
        /// Attempts to find the SDK DLL in common locations.
        /// </summary>
        /// <param name="dllName">The DLL name (e.g., "plcommpro.dll")</param>
        /// <returns>The full path to the DLL if found, null otherwise.</returns>
        public static string FindSdkDll(string dllName)
        {
            // Check current directory
            var currentDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dllName);
            if (File.Exists(currentDir))
                return currentDir;

            // Check x86 subdirectory
            var x86Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "x86", dllName);
            if (File.Exists(x86Dir))
                return x86Dir;

            // Check SDK subdirectory
            var sdkDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sdk", dllName);
            if (File.Exists(sdkDir))
                return sdkDir;

            return null;
        }

        /// <summary>
        /// Checks if the Pull SDK (plcommpro.dll) is available.
        /// </summary>
        public static bool IsPullSdkAvailable()
        {
            return FindSdkDll("plcommpro.dll") != null || CanLoadDll("plcommpro.dll");
        }

        /// <summary>
        /// Checks if the Push SDK (zkemkeeper.dll) is available.
        /// </summary>
        public static bool IsPushSdkAvailable()
        {
            // For Push SDK, check if COM object is registered
            var zkemType = Type.GetTypeFromProgID("zkemkeeper.ZKEM");
            return zkemType != null;
        }

        /// <summary>
        /// Attempts to load a DLL to verify it's accessible.
        /// </summary>
        private static bool CanLoadDll(string dllName)
        {
            try
            {
                var handle = LoadLibrary(dllName);
                if (handle != IntPtr.Zero)
                {
                    FreeLibrary(handle);
                    return true;
                }
            }
            catch { }
            return false;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr hModule);

        /// <summary>
        /// Gets a diagnostic string with SDK availability information.
        /// </summary>
        public static string GetDiagnostics()
        {
            return $"Process Architecture: {ProcessArchitecture}\n" +
                   $"Pull SDK (plcommpro.dll): {(IsPullSdkAvailable() ? "Available" : "Not found")}\n" +
                   $"Push SDK (zkemkeeper.dll): {(IsPushSdkAvailable() ? "Registered" : "Not registered")}\n" +
                   $"Architecture Compatible: {(ValidateArchitecture() ? "Yes" : "No - requires x86 process")}";
        }
    }
}
