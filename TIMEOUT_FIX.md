# HAL Device Connection - Timeout Issue Fix

## Problem
Devices work fine after restart, but stop working after some time (10+ minutes).

## Root Cause
1. **HealthMonitorService** marks devices as "Offline" after 10 minutes of inactivity
2. **ZKTeco Bridge** may timeout or lose connection
3. **Frontend keeps cached data** (now fixed), but backend needs reconnection

## Solutions Applied

### ✅ Frontend Resilience (COMPLETED)
- DeviceDetail.jsx - Keeps cached data on timeout
- Users.jsx - Auto-retry after 3 seconds on timeout  
- Attendance.jsx - Auto-retry after 3 seconds on timeout
- All pages now show data even when backend fails

### 🔧 Backend Improvements Needed

#### Option 1: Increase Offline Threshold (Quick Fix)
Edit `HealthMonitorService.cs` line 28:
```csharp
// Change from 10 minutes to 30 minutes
private TimeSpan _offlineThreshold = TimeSpan.FromMinutes(30);
```

#### Option 2: Add Keep-Alive Ping (Recommended)
Add periodic ping to keep connections alive:

**File**: `src/HAL.Runtime/Services/DeviceKeepAliveService.cs`

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Runtime.Connection;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Periodically pings connected devices to prevent timeout.
    /// </summary>
    public class DeviceKeepAliveService : IDisposable
    {
        private readonly ConnectionManager _connectionManager;
        private readonly ILogger _logger;
        private Timer _pingTimer;
        private bool _disposed;
        
        // Ping every 5 minutes to keep connections alive
        private TimeSpan _pingInterval = TimeSpan.FromMinutes(5);
        
        public DeviceKeepAliveService(
            ConnectionManager connectionManager, 
            ILogger<DeviceKeepAliveService> logger = null)
        {
            _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
            _logger = logger;
        }
        
        public void Start()
        {
            if (_pingTimer != null)
                return;
                
            _logger?.LogInformation("Starting device keep-alive with {Interval}s interval", 
                _pingInterval.TotalSeconds);
            
            _pingTimer = new Timer(PingAllDevices, null, _pingInterval, _pingInterval);
        }
        
        public void Stop()
        {
            _pingTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            _pingTimer?.Dispose();
            _pingTimer = null;
            _logger?.LogInformation("Device keep-alive stopped");
        }
        
        private async void PingAllDevices(object state)
        {
            try
            {
                var deviceIds = _connectionManager.GetConnectedDeviceIds();
                int successCount = 0;
                int failCount = 0;
                
                foreach (var deviceId in deviceIds)
                {
                    try
                    {
                        var adapter = _connectionManager.GetAdapter(deviceId);
                        if (adapter != null)
                        {
                            var result = await adapter.GetDeviceInfoAsync(CancellationToken.None);
                            if (result.Success)
                            {
                                successCount++;
                                _logger?.LogDebug("Keep-alive ping successful for {DeviceId}", deviceId);
                            }
                            else
                            {
                                failCount++;
                                _logger?.LogWarning("Keep-alive ping failed for {DeviceId}: {Error}", 
                                    deviceId, result.ErrorMessage);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        failCount++;
                        _logger?.LogError(ex, "Keep-alive ping exception for {DeviceId}", deviceId);
                    }
                }
                
                if (deviceIds.Any())
                {
                    _logger?.LogInformation("Keep-alive ping complete: {Success}/{Total} devices OK, {Fail} failed", 
                        successCount, deviceIds.Count(), failCount);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error in keep-alive ping loop");
            }
        }
        
        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
        }
    }
}
```

Then register it in your DI container to start automatically.

#### Option 3: Improve ZKTeco Auto-Reconnect (Best Solution)
The auto-reconnect already exists but might not be triggered properly. 

**Check these in ZKTecoAdapter.cs:**

1. **Line 917** - `EnsureConnectedAsync()` should be called before EVERY operation
2. **Line 940** - Check logs for "attempting auto-reconnect" messages
3. **Line 692** - Bridge version has its own reconnect logic

**To improve reconnect, add logging to see what's happening:**

In your backend console/logs, watch for:
- `[ZKTecoAdapter] Connection lost for device...` 
- `[ZKTecoAdapter] attempting auto-reconnect (attempt X/3)`
- `[ZKTecoAdapter] Auto-reconnect successful` OR `Auto-reconnect failed`

## Testing Steps

### Test If Fix Works:
1. **Connect device** → Verify users/attendance show
2. **Wait 15 minutes** without using the device
3. **Try to access device** → Should still work (or auto-reconnect)
4. **Check backend logs** for auto-reconnect attempts

### Monitor Logs:
Watch for these patterns:
```
✅ GOOD: "Keep-alive ping successful for ZKTeco_..."
⚠️ WARNING: "Connection lost for device..., attempting auto-reconnect"
❌ BAD: "Max reconnection attempts (3) exceeded"
```

## Quick Workaround (Until Code Fix)

If you need immediate relief while debugging:

### PowerShell Script to Keep Connection Alive
Save as `keep-device-alive.ps1`:
```powershell
$deviceId = "ZKTeco_192.168.1.201_4370"
$baseUrl = "http://localhost:8080/api"

while ($true) {
    Write-Host "Pinging device $deviceId..." -ForegroundColor Cyan
    try {
        $response = Invoke-RestMethod -Uri "$baseUrl/devices/$deviceId" -Method Get
        if ($response.success) {
            Write-Host "✓ Device OK" -ForegroundColor Green
        } else {
            Write-Host "✗ Device error: $($response.message)" -ForegroundColor Red
        }
    } catch {
        Write-Host "✗ Ping failed: $_" -ForegroundColor Red
    }
    Start-Sleep -Seconds 300  # Wait 5 minutes
}
```

Run this in a separate terminal to keep the device connection active!

## Recommended Next Steps

1. **Check backend logs** when device stops working
   - Look for timeout or disconnection messages
   - Note exact error messages

2. **Add the Keep-Alive Service** (Option 2 above)
   - Prevents timeout by design
   - Minimal overhead (ping every 5 min)

3. **OR increase offline threshold** to 30 minutes
   - Quick test to confirm timeout is the issue
   - Edit HealthMonitorService.cs line 28

4. **Verify bridge stability**
   - Check if HAL.ZKTecoBridge.exe is still running
   - Look for bridge crashes in Windows Event Log

The frontend resilience fixes ensure that even if the backend has issues, **users will still see their data** from cache! 🎉
