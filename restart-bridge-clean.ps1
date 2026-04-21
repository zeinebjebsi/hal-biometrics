# Kill all running .NET processes and restart ZKTeco Bridge
# Use this when you get "port conflict" errors

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "CLEANUP & RESTART ZKTECO BRIDGE" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan

# Step 1: Find all dotnet processes
Write-Host "[1/3] Finding running .NET processes..." -ForegroundColor Yellow
$dotnetProcesses = Get-Process | Where-Object {$_.ProcessName -eq "dotnet"}

if ($dotnetProcesses) {
    Write-Host "Found $($dotnetProcesses.Count) .NET process(es):" -ForegroundColor Yellow
    $dotnetProcesses | Format-Table Id, ProcessName, StartTime -AutoSize
    
    # Kill them all
    Write-Host "`n[2/3] Stopping all .NET processes..." -ForegroundColor Yellow
    $dotnetProcesses | Stop-Process -Force
    
    Write-Host "✓ All processes stopped" -ForegroundColor Green
} else {
    Write-Host "No .NET processes running" -ForegroundColor Gray
}

# Step 2: Wait for cleanup
Write-Host "`n[3/3] Waiting for ports to be released (5 seconds)..." -ForegroundColor Yellow
Start-Sleep -Seconds 5

# Step 3: Start bridge
Write-Host "`nStarting ZKTeco Bridge..." -ForegroundColor Green
Set-Location "C:\Users\LENOVO\Desktop\halservice\hal-service\HAL.ZKTecoBridge"
dotnet run
