# Run HAL.Host from solution root (works from any current directory)
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $scriptDir
dotnet run --project HAL.Host\HAL.Host.csproj
