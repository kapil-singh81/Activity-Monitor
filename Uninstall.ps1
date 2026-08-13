#requires -RunAsAdministrator

$ErrorActionPreference = "Continue"

$task =
    "Victus Activity Monitor - User Collector"

schtasks.exe /Delete /TN "$task" /F | Out-Null
Stop-Service "Victus Activity Monitor" -Force -ErrorAction SilentlyContinue
sc.exe delete "Victus Activity Monitor" | Out-Null

Write-Host "Service and user collector removed."
Write-Host "ProgramData was intentionally preserved."
