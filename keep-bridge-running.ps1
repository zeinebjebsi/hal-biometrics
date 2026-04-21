# HAL ZKTeco Bridge - Auto-Restart Service
# This script keeps the ZKTeco Bridge always running in the background
# Run this once and it will auto-restart the bridge if it crashes/stops

$ErrorActionPreference = "Stop"
$bridgePath = Join-Path $PSScriptRoot "HAL.ZKTecoBridge"
$processName = "dotnet"
$checkInterval = 30 # Check every 30 seconds

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "ZKTECO BRIDGE AUTO-RESTART SERVICE" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan
Write-Host "Bridge Path: $bridgePath" -ForegroundColor Yellow
Write-Host "Check Interval: ${checkInterval}s`n" -ForegroundColor Yellow

try {
    while ($true) {
        # Check if bridge is running
        $bridgeProcess = Get-Process | Where-Object { 
            $_.ProcessName -eq $processName -and 
            $_.Path -like "*HAL.ZKTecoBridge*" 
        }
        
        if ($bridgeProcess) {
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] ✓ Bridge running (PID: $($bridgeProcess.Id))" -ForegroundColor Green
        } else {
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] ✗ Bridge NOT running - Starting..." -ForegroundColor Red
            
            try {
                # Start bridge in new window
                Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$bridgePath'; dotnet run" -WindowStyle Normal
                
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] → Bridge started successfully!" -ForegroundColor Green
                Start-Sleep -Seconds 5 # Wait for startup
            } catch {
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] ERROR: Failed to start bridge: $_" -ForegroundColor Red
            }
        }
        
        # Wait before next check
        Start-Sleep -Seconds $checkInterval
    }
}
catch {
    Write-Host "`n[ERROR] Service stopped unexpectedly: $_" -ForegroundColor Red
    Write-Host "Press any key to exit..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
}
