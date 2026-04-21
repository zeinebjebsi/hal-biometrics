using System;
using System.Threading;
using Microsoft.Owin.Hosting;

namespace HAL.HikvisionBridge
{
    /// <summary>
    /// Entry point for Hikvision Bridge (32-bit process).
    /// </summary>
    class Program
    {
        static void Main(string[] args)
        {
            string url = args.Length > 0 ? args[0] : "http://localhost:8082/";
            
            Console.WriteLine("========================================");
            Console.WriteLine("Hikvision Bridge (32-bit)");
            Console.WriteLine("========================================");
            Console.WriteLine($"Architecture: {(IntPtr.Size == 4 ? "x86" : "x64")}");
            Console.WriteLine($"URL: {url}");
            Console.WriteLine();
            
            IDisposable webApp = null;
            
            try
            {
                webApp = WebApp.Start<Startup>(url);

                Console.WriteLine("Bridge started successfully.");
                Console.WriteLine("Health endpoint: GET {0}api/device/health", url);
                Console.WriteLine();

                Thread.Sleep(Timeout.Infinite);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"FATAL ERROR: {ex.Message}");
                Console.WriteLine();
                if (ex.InnerException != null)
                {
                    Console.WriteLine("INNER EXCEPTION:");
                    Console.WriteLine($"  Type: {ex.InnerException.GetType().FullName}");
                    Console.WriteLine($"  Message: {ex.InnerException.Message}");
                    Console.WriteLine($"  StackTrace: {ex.InnerException.StackTrace}");
                    Console.WriteLine();
                }
                Console.WriteLine("StackTrace:");
                Console.WriteLine(ex.StackTrace);
                Thread.Sleep(5000);
                Environment.Exit(1);
            }
            finally
            {
                webApp?.Dispose();
            }
        }
    }
}
