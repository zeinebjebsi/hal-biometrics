using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using HAL.Configuration.Models;

namespace HAL.Runtime.Adapters
{
    public class NativeInvoker : IDisposable
    {
        private readonly SdkDefinition _config;
        private readonly Dictionary<string, Delegate> _delegateCache;
        private readonly Dictionary<string, IntPtr> _functionPointers;
        private IntPtr _libraryHandle;
        private bool _disposed;

        public NativeInvoker(SdkDefinition config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _delegateCache = new Dictionary<string, Delegate>();
            _functionPointers = new Dictionary<string, IntPtr>();
        }

        public void LoadLibrary(string libraryPath = null)
        {
            var path = libraryPath ?? _config.Sdk.NativeLibraryPath ?? _config.Sdk.NativeLibrary;

            _libraryHandle = NativeMethods.LoadLibrary(path);
            if (_libraryHandle == IntPtr.Zero)
            {
                var errorCode = Marshal.GetLastWin32Error();
                throw new DllNotFoundException(
                    $"Failed to load library '{path}'. Error code: {errorCode}",
                    new Win32Exception(errorCode));
            }
        }

        public IntPtr GetFunctionPointer(string functionName)
        {
            if (_functionPointers.TryGetValue(functionName, out var ptr))
                return ptr;

            if (_libraryHandle == IntPtr.Zero)
                throw new InvalidOperationException("Library not loaded");

            ptr = NativeMethods.GetProcAddress(_libraryHandle, functionName);
            if (ptr == IntPtr.Zero)
            {
                var errorCode = Marshal.GetLastWin32Error();
                throw new EntryPointNotFoundException(
                    $"Function '{functionName}' not found. Error code: {errorCode}");
            }

            _functionPointers[functionName] = ptr;
            return ptr;
        }

        public TDelegate GetDelegate<TDelegate>(string functionName) where TDelegate : Delegate
        {
            var key = $"{functionName}_{typeof(TDelegate).Name}";

            if (_delegateCache.TryGetValue(key, out var cached))
                return (TDelegate)cached;

            var ptr = GetFunctionPointer(functionName);
            var del = Marshal.GetDelegateForFunctionPointer<TDelegate>(ptr);
            _delegateCache[key] = del;

            return del;
        }

        public object Invoke(string functionName, Type delegateType, params object[] args)
        {
            var ptr = GetFunctionPointer(functionName);
            var del = Marshal.GetDelegateForFunctionPointer(ptr, delegateType);
            return del.DynamicInvoke(args);
        }

        public void Dispose()
        {
            if (_disposed) return;

            _delegateCache.Clear();
            _functionPointers.Clear();

            if (_libraryHandle != IntPtr.Zero)
            {
                NativeMethods.FreeLibrary(_libraryHandle);
                _libraryHandle = IntPtr.Zero;
            }

            _disposed = true;
        }

        private static class NativeMethods
        {
            [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
            public static extern IntPtr LoadLibrary(string lpFileName);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool FreeLibrary(IntPtr hModule);

            [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
            public static extern IntPtr GetProcAddress(IntPtr hModule, string procName);
        }
    }
}
