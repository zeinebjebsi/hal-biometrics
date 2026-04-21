using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Owin.Hosting;
using HAL.Api;

namespace HAL.Host
{
    class Program
    {
        static async Task Main(string[] args)
        {
            string baseAddress = "http://localhost:8080/";

            try
            {
                Console.WriteLine("Starting HAL Service...");
                using (WebApp.Start<Startup>(url: baseAddress))
                {
                    Console.WriteLine($"HAL Service is running at {baseAddress}");
                    Console.WriteLine("Press Ctrl+C to stop the service...");

                    var cts = new CancellationTokenSource();
                    Console.CancelKeyPress += (s, e) =>
                    {
                        e.Cancel = true;
                        cts.Cancel();
                    };

                    try
                    {
                        await Task.Delay(Timeout.Infinite, cts.Token);
                    }
                    catch (TaskCanceledException) { }
                }
                Console.WriteLine("HAL Service stopped.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }
    }
}
