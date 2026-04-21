# HAL Service API Test Script
# This script tests all major API endpoints

$baseUrl = "http://localhost:8080/api"
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "HAL Service API Test Suite" -ForegroundColor Cyan
Write-Host "Base URL: $baseUrl" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Helper function to make API calls
function Invoke-ApiCall {
    param(
        [string]$Method,
        [string]$Endpoint,
        [object]$Body = $null,
        [string]$Description
    )
    
    Write-Host "Testing: $Description" -ForegroundColor Yellow
    Write-Host "  $Method $Endpoint" -ForegroundColor Gray
    
    try {
        $url = "$baseUrl$Endpoint"
        $headers = @{ "Content-Type" = "application/json" }
        
        if ($Method -eq "GET") {
            $response = Invoke-RestMethod -Uri $url -Method Get -Headers $headers
        }
        elseif ($Method -eq "POST") {
            $jsonBody = $Body | ConvertTo-Json -Depth 10
            Write-Host "  Body: $jsonBody" -ForegroundColor DarkGray
            $response = Invoke-RestMethod -Uri $url -Method Post -Headers $headers -Body $jsonBody
        }
        elseif ($Method -eq "DELETE") {
            $response = Invoke-RestMethod -Uri $url -Method Delete -Headers $headers
        }
        
        if ($response.success) {
            Write-Host "  ✓ SUCCESS" -ForegroundColor Green
            if ($response.data) {
                Write-Host "  Data: $($response.data | ConvertTo-Json -Depth 5 -Compress)" -ForegroundColor DarkGray
            }
            return $true
        } else {
            Write-Host "  ✗ FAILED: $($response.message)" -ForegroundColor Red
            return $false
        }
    }
    catch {
        Write-Host "  ✗ ERROR: $($_.Exception.Message)" -ForegroundColor Red
        return $false
    }
    Write-Host ""
}

# Test 1: Health Check
Write-Host "`n=== Health & System Tests ===" -ForegroundColor Cyan
Invoke-ApiCall -Method "GET" -Endpoint "/health" -Description "System Health Check"

# Test 2: Get Vendors
Write-Host "`n=== Device Management Tests ===" -ForegroundColor Cyan
Invoke-ApiCall -Method "GET" -Endpoint "/devices/vendors" -Description "Get Available Vendors"

# Test 3: Get All Devices (before connection)
Invoke-ApiCall -Method "GET" -Endpoint "/devices" -Description "Get Connected Devices (Initial)"

# Test 4: Connect ZKTeco Device
Write-Host "`n=== ZKTeco Connection Test ===" -ForegroundColor Cyan
$zktecoConnect = @{
    IpAddress = "192.168.1.193"
    Port = 4371
    VendorName = "ZKTeco"
    Options = @{
        commPassword = "123456"
    }
}

$connectResult = Invoke-ApiCall -Method "POST" -Endpoint "/devices/connect" -Body $zktecoConnect -Description "Connect ZKTeco Device (192.168.1.193:4371)"

if ($connectResult) {
    # Get devices list to find the device ID
    $devicesResponse = Invoke-RestMethod -Uri "$baseUrl/devices" -Method Get
    $zktecoDevice = $devicesResponse.data | Where-Object { $_.deviceId -like "ZKTeco_*" } | Select-Object -First 1
    
    if ($zktecoDevice) {
        $deviceId = $zktecoDevice.deviceId
        Write-Host "`n  Using device ID: $deviceId" -ForegroundColor Cyan
        
        # Test 5: Get Device Info
        Invoke-ApiCall -Method "GET" -Endpoint "/devices/$deviceId" -Description "Get Device Details"
        
        # Test 6: Get Users
        Invoke-ApiCall -Method "GET" -Endpoint "/devices/$deviceId/users" -Description "Get All Users"
        
        # Test 7: Get User Count
        Invoke-ApiCall -Method "GET" -Endpoint "/devices/$deviceId/users/count" -Description "Get User Count"
        
        # Test 8: Get Attendance
        Invoke-ApiCall -Method "GET" -Endpoint "/devices/$deviceId/attendance" -Description "Get Attendance Records"
        
        # Test 9: Get Attendance Count
        Invoke-ApiCall -Method "GET" -Endpoint "/devices/$deviceId/attendance/count" -Description "Get Attendance Count"
        
        # Test 10: Sync Time
        Invoke-ApiCall -Method "POST" -Endpoint "/devices/$deviceId/sync-time" -Description "Sync Device Time"
        
        # Optional: Disconnect device
        # Invoke-ApiCall -Method "POST" -Endpoint "/devices/$deviceId/disconnect" -Description "Disconnect Device"
    }
}

# Test 11: Connect Hikvision Device (if available)
Write-Host "`n=== Hikvision Connection Test (Optional) ===" -ForegroundColor Cyan
$hikvisionConnect = @{
    IpAddress = "192.168.1.25"
    Port = 80
    VendorName = "Hikvision"
    Options = @{
        username = "admin"
        password = "your_password"
        useNativeSdk = $false
    }
}

Invoke-ApiCall -Method "POST" -Endpoint "/devices/connect" -Body $hikvisionConnect -Description "Connect Hikvision Device (192.168.1.25:80)"

# Final Summary
Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "Test Suite Complete!" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
