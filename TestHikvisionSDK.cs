using System;
using System.Runtime.InteropServices;

class TestHikvisionSDK
{
    private const string SDK_DLL = "HCNetSDK.dll";
    
    [DllImport(SDK_DLL)]
    public static extern bool NET_DVR_Init();
    
    [DllImport(SDK_DLL)]
    public static extern uint NET_DVR_GetLastError();
    
    static void Main()
    {
        Console.WriteLine("Testing Hikvision SDK initialization...");
        
        try
        {
            Console.WriteLine("Calling NET_DVR_Init...");
            bool success = NET_DVR_Init();
            
            if (success)
            {
                Console.WriteLine("SDK initialized successfully!");
            }
            else
            {
                uint errorCode = NET_DVR_GetLastError();
                Console.WriteLine($"SDK initialization failed. Error code: {errorCode}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Exception during SDK initialization: {ex}");
            Console.WriteLine($"Exception type: {ex.GetType()}");
            Console.WriteLine($"Exception message: {ex.Message}");
            if (ex.InnerException != null)
            {
                Console.WriteLine($"Inner exception: {ex.InnerException}");
            }
        }
        
        Console.WriteLine("Press any key to exit...");
        Console.ReadKey();
    }
}