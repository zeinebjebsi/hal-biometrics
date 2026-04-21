# HAL Device Timeout - Quick Diagnostic Script
# Run this in PowerShell when device data stops loading

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "HAL DEVICE DIAGNOSTIC TOOL" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan

$deviceId = "ZKTeco_192.168.1.201_4370"
$baseUrl = "http://localhost:8080/api"

# Test 1: Backend Health
Write-Host "[1/6] Testing backend health..." -ForegroundColor Yellow
try {
    $health = Invoke-RestMethod -Uri "$baseUrl/health" -Method Get -TimeoutSec 5
    Write-Host "✓ Backend OK - Status: $($health.data.status)" -ForegroundColor Green
} catch {
    Write-Host "✗ Backend health check failed: $_" -ForegroundColor Red
    Write-Host "`nSOLUTION: Restart the backend (dotnet run in HAL.Host)" -ForegroundColor Yellow
    return
}

# Test 2: Device Connection Status
Write-Host "`n[2/6] Checking device connection status..." -ForegroundColor Yellow
try {
    $device = Invoke-RestMethod -Uri "$baseUrl/devices/$deviceId" -Method Get -TimeoutSec 5
    $status = $device.data.status
    $color = if ($status -eq "Connected") {"Green"} else {"Red"}
    Write-Host "Device Status: $status" -ForegroundColor $color
    
    if ($status -ne "Connected") {
        Write-Host "⚠ Device is NOT connected!" -ForegroundColor Red
        Write-Host "`nSOLUTION: Reconnect device via API or restart bridge" -ForegroundColor Yellow
    }
} catch {
    Write-Host "✗ Failed to get device status: $_" -ForegroundColor Red
}

# Test 3: Bridge Process
Write-Host "`n[3/6] Checking ZKTeco Bridge process..." -ForegroundColor Yellow
$bridge = Get-Process | Where-Object {$_.ProcessName -like "*ZKTeco*"}
if ($bridge) {
    Write-Host "✓ Bridge running:" -ForegroundColor Green
    $bridge | Format-Table ProcessName, Id, CPU -AutoSize
} else {
    Write-Host "✗ Bridge NOT running!" -ForegroundColor Red
    Write-Host "`nSOLUTION: Start the bridge" -ForegroundColor Yellow
    Write-Host "  cd HAL.ZKTecoBridge" -ForegroundColor White
    Write-Host "  dotnet run" -ForegroundColor White
}

# Test 4: Users Endpoint (with detailed timing)
Write-Host "`n[4/6] Testing users endpoint (timeout=10s)..." -ForegroundColor Yellow
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
try {
    $users = Invoke-RestMethod -Uri "$baseUrl/devices/$deviceId/users" -Method Get -TimeoutSec 10
    $stopwatch.Stop()
    
    if ($users.success) {
        Write-Host "✓ Users OK - $($users.data.Count) users loaded in $($stopwatch.ElapsedMilliseconds)ms" -ForegroundColor Green
    } else {
        Write-Host "⚠ Users returned but success=false: $($users.message)" -ForegroundColor Yellow
    }
} catch {
    $stopwatch.Stop()
    if ($_.Exception.InnerException -is [System.Net.WebException]) {
        Write-Host "✗ Users endpoint TIMEOUT after $($stopwatch.ElapsedMilliseconds)ms" -ForegroundColor Red
        Write-Host "`nROOT CAUSE: Backend API is hanging/timing out" -ForegroundColor Red
        Write-Host "POSSIBLE FIXES:" -ForegroundColor Yellow
        Write-Host "  1. Check if device is actually connected (ping 192.168.1.201)" -ForegroundColor White
        Write-Host "  2. Restart ZKTeco Bridge" -ForegroundColor White
        Write-Host "  3. Check backend console for 'Connection lost' or 'auto-reconnect' messages" -ForegroundColor White
        Write-Host "  4. Device may have disconnected - try reconnecting via API" -ForegroundColor White
    } else {
        Write-Host "✗ Users endpoint error: $_" -ForegroundColor Red
    }
}

# Test 5: Attendance Endpoint (with detailed timing)
Write-Host "`n[5/6] Testing attendance endpoint (timeout=10s)..." -ForegroundColor Yellow
$stopwatch2 = [System.Diagnostics.Stopwatch]::StartNew()
try {
    $attendance = Invoke-RestMethod -Uri "$baseUrl/devices/$deviceId/attendance" -Method Get -TimeoutSec 10
    $stopwatch2.Stop()
    
    if ($attendance.success) {
        Write-Host "✓ Attendance OK - $($attendance.data.Count) records loaded in $($stopwatch2.ElapsedMilliseconds)ms" -ForegroundColor Green
    } else {
        Write-Host "⚠ Attendance returned but success=false: $($attendance.message)" -ForegroundColor Yellow
    }
} catch {
    $stopwatch2.Stop()
    if ($_.Exception.InnerException -is [System.Net.WebException]) {
        Write-Host "✗ Attendance endpoint TIMEOUT after $($stopwatch2.ElapsedMilliseconds)ms" -ForegroundColor Red
        Write-Host "`nROOT CAUSE: Backend API is hanging/timing out" -ForegroundColor Red
        Write-Host "See troubleshooting steps above ↑" -ForegroundColor Yellow
    } else {
        Write-Host "✗ Attendance endpoint error: $_" -ForegroundColor Red
    }
}

# Test 6: Network Connectivity
Write-Host "`n[6/6] Testing network connectivity to device..." -ForegroundColor Yellow
$deviceIp = "192.168.1.201"
try {
    $pingResult = Test-Connection -ComputerName $deviceIp -Count 1 -Quiet -ErrorAction Stop
    if ($pingResult) {
        Write-Host "✓ Device is reachable on network ($deviceIp)" -ForegroundColor Green
    } else {
        Write-Host "✗ Device NOT reachable via ping ($deviceIp)" -ForegroundColor Red
        Write-Host "`nROOT CAUSE: Device is offline or network issue" -ForegroundColor Red
        Write-Host "FIX: Check device power, network cable, and IP configuration" -ForegroundColor Yellow
    }
} catch {
    Write-Host "✗ Ping test failed: $_" -ForegroundColor Red
}

# Summary
Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "DIAGNOSIS COMPLETE" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan

Write-Host "QUICK FIX STEPS:" -ForegroundColor Yellow
Write-Host "1. If bridge not running: cd HAL.ZKTecoBridge; dotnet run" -ForegroundColor White
Write-Host "2. If device disconnected: Reconnect via dashboard or API" -ForegroundColor White
Write-Host "3. If endpoints timeout: Check backend console logs" -ForegroundColor White
Write-Host "4. If all else fails: Restart everything (backend + bridge)" -ForegroundColor White

Write-Host "`nFor more help, check TIMEOUT_FIX.md" -ForegroundColor Cyan
