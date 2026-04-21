# HAL ZKTeco Bridge - Background Service (No Window)
# This runs the bridge in a hidden window and auto-restarts if it crashes
# Perfect for keeping the bridge always available without seeing the console

$bridgePath = Join-Path $PSScriptRoot "HAL.ZKTecoBridge"
$logFile = Join-Path $PSScriptRoot "bridge-service.log"

function Write-Log {
    param([string]$Message, [string]$Level = "INFO")
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    $logEntry = "[$timestamp] [$Level] $Message"
    Add-Content -Path $logFile -Value $logEntry
}

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "ZKTECO BRIDGE BACKGROUND SERVICE" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan
Write-Host "Starting bridge in background..." -ForegroundColor Yellow
Write-Host "Logs: $logFile`n" -ForegroundColor Gray

try {
    # Check if already running
    $existingBridge = Get-Process | Where-Object { 
        $_.ProcessName -eq "dotnet" -and 
        $_.Path -like "*HAL.ZKTecoBridge*" 
    }
    
    if ($existingBridge) {
        Write-Host "⚠ Bridge already running (PID: $($existingBridge.Id))" -ForegroundColor Yellow
        Write-Host "Stopping existing process..." -ForegroundColor Yellow
        Stop-Process -Id $existingBridge.Id -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
    }
    
    # Start bridge in hidden window
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = "powershell.exe"
    $psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -Command `"cd '$bridgePath'; dotnet run`""
    $psi.WorkingDirectory = $bridgePath
    $psi.CreateNoWindow = $true
    $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    $psi.UseShellExecute = $true
    
    $process = [System.Diagnostics.Process]::Start($psi)
    
    Write-Log "Bridge started in background (PID: $($process.Id))"
    Write-Host "✓ Bridge running in background (PID: $($process.Id))" -ForegroundColor Green
    Write-Host "`nMonitoring started. Press Ctrl+C to stop." -ForegroundColor Green
    Write-Host "Checking status every 30 seconds...`n" -ForegroundColor Gray
    
    # Monitor the process
    while (-not $process.HasExited) {
        Start-Sleep -Seconds 30
        
        # Refresh process info
        $process.Refresh()
        
        if ($process.HasExited) {
            Write-Log "Bridge process exited unexpectedly. Restarting..." "ERROR"
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] ✗ Bridge stopped - Restarting..." -ForegroundColor Red
            
            # Restart
            $process = [System.Diagnostics.Process]::Start($psi)
            Write-Log "Bridge restarted (PID: $($process.Id))"
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] → Bridge restarted (PID: $($process.Id))" -ForegroundColor Green
        } else {
            Write-Log "Bridge healthy (PID: $($process.Id), Memory: $([math]::Round($process.WorkingSet / 1MB, 2)) MB)"
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] ✓ Bridge OK" -ForegroundColor Green
        }
    }
}
catch {
    Write-Log "Service error: $_" "ERROR"
    Write-Host "`n[ERROR] $_" -ForegroundColor Red
    Write-Host "Check log file: $logFile" -ForegroundColor Yellow
    Write-Host "`nPress any key to exit..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
}
finally {
    Write-Log "Service stopped"
    Write-Host "`nService stopped." -ForegroundColor Yellow
}
