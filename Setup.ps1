#requires -RunAsAdministrator
param(
    [switch]$SkipGmailAuthorization
)

$ErrorActionPreference = "Stop"

$Root =
    Split-Path -Parent $MyInvocation.MyCommand.Path

$InstallRoot =
    Join-Path $env:ProgramFiles "VictusActivityMonitor"

$DataRoot =
    Join-Path $env:ProgramData "VictusActivityMonitor"

$SecureRoot =
    Join-Path $DataRoot "Secure"

$ReportsRoot =
    Join-Path $DataRoot "Reports"

$CredentialsSource =
    Join-Path $Root "credentials.json"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK is required."
}

if (-not $SkipGmailAuthorization -and
    -not (Test-Path $CredentialsSource)) {
    throw "credentials.json is missing."
}

New-Item -ItemType Directory -Force -Path $InstallRoot | Out-Null
New-Item -ItemType Directory -Force -Path $DataRoot | Out-Null
New-Item -ItemType Directory -Force -Path $SecureRoot | Out-Null
New-Item -ItemType Directory -Force -Path $ReportsRoot | Out-Null

$currentUser =
    [System.Security.Principal.WindowsIdentity]::GetCurrent().Name

icacls $DataRoot /inheritance:r | Out-Null
icacls $DataRoot /grant:r `
    "SYSTEM:(OI)(CI)(F)" `
    "Administrators:(OI)(CI)(F)" `
    "${currentUser}:(OI)(CI)(M)"| Out-Null

icacls $SecureRoot /inheritance:r | Out-Null
icacls $SecureRoot /grant:r `
    "SYSTEM:(OI)(CI)(F)" `
    "Administrators:(OI)(CI)(F)" | Out-Null

icacls $ReportsRoot /inheritance:e | Out-Null

if (-not $SkipGmailAuthorization) {
    Copy-Item `
        $CredentialsSource `
        (Join-Path $SecureRoot "credentials.json") `
        -Force
}

# Install config before starting the service.
$config = @{
    EmailEnabled = (-not $SkipGmailAuthorization)
} | ConvertTo-Json

$config |
    Set-Content `
        (Join-Path $DataRoot "config.json") `
        -Encoding UTF8

Write-Host "Publishing service..." -ForegroundColor Cyan

dotnet publish `
    (Join-Path $Root "src\VictusActivityMonitor.Service\VictusActivityMonitor.Service.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -o (Join-Path $InstallRoot "Service")

Write-Host "Publishing agent..." -ForegroundColor Cyan

dotnet publish `
    (Join-Path $Root "src\VictusActivityMonitor.Agent\VictusActivityMonitor.Agent.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -o (Join-Path $InstallRoot "Agent")

Write-Host "Publishing authorizer..." -ForegroundColor Cyan

dotnet publish `
    (Join-Path $Root "src\VictusActivityMonitor.Authorizer\VictusActivityMonitor.Authorizer.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -o (Join-Path $InstallRoot "Authorizer")

$ServiceExe =
    Join-Path `
        $InstallRoot `
        "Service\VictusActivityMonitor.Service.exe"

$AgentExe =
    Join-Path `
        $InstallRoot `
        "Agent\VictusActivityMonitor.Agent.exe"

$AuthorizerExe =
    Join-Path `
        $InstallRoot `
        "Authorizer\VictusActivityMonitor.Authorizer.exe"

try {
    sc.exe stop "Victus Activity Monitor" 2>$null | Out-Null
}
catch {
}

try {
    sc.exe delete "Victus Activity Monitor" 2>$null | Out-Null
}
catch {
}
Start-Sleep -Seconds 1

sc.exe create `
    "Victus Activity Monitor" `
    binPath= "`"$ServiceExe`"" `
    start= auto `
    DisplayName= "Victus Activity Monitor" | Out-Null

sc.exe description `
    "Victus Activity Monitor" `
    "Consent-based local activity reporting service." | Out-Null

sc.exe failure `
    "Victus Activity Monitor" `
    reset= 86400 `
    actions= restart/5000/restart/15000/restart/60000 | Out-Null

$TaskName =
    "Victus Activity Monitor - User Collector"

try {
    schtasks.exe /Delete `
        /TN "$TaskName" `
        /F 2>$null | Out-Null
}
catch {
    # The task may not exist on first installation.
}

schtasks.exe /Create `
    /TN "$TaskName" `
    /TR "`"$AgentExe`"" `
    /SC ONLOGON `
    /RL LIMITED `
    /F | Out-Null

if (-not $SkipGmailAuthorization) {
    Write-Host ""
    Write-Host "Starting one-time Gmail authorization..." -ForegroundColor Cyan

    Start-Process `
        -FilePath $AuthorizerExe `
        -Wait

    $localTokenRoot =
        Join-Path `
            $env:LOCALAPPDATA `
            "VictusActivityMonitor\oauth-token"

    if (-not (Test-Path $localTokenRoot)) {
        throw "OAuth authorization did not create a token store."
    }

    $secureTokenRoot =
        Join-Path `
            $SecureRoot `
            "oauth-token"

    Remove-Item `
        $secureTokenRoot `
        -Recurse `
        -Force `
        -ErrorAction SilentlyContinue

    Copy-Item `
        $localTokenRoot `
        $secureTokenRoot `
        -Recurse `
        -Force

    icacls $secureTokenRoot /inheritance:r | Out-Null
    icacls $secureTokenRoot /grant:r `
        "SYSTEM:(OI)(CI)(F)" `
        "Administrators:(OI)(CI)(F)" | Out-Null

    Remove-Item `
        $localTokenRoot `
        -Recurse `
        -Force `
        -ErrorAction SilentlyContinue

    Write-Host "OAuth token moved to protected service storage." -ForegroundColor Green
}

Start-Service "Victus Activity Monitor"

Write-Host ""
Write-Host "Victus Activity Monitor installed." -ForegroundColor Green
Write-Host "Service: $InstallRoot\Service"
Write-Host "Data: $DataRoot"
Write-Host "Email recipient: georgiankapilsingh4981@gmail.com"
