$ErrorActionPreference = "Stop"

$Root =
    Split-Path -Parent `
        (Split-Path -Parent $MyInvocation.MyCommand.Path)

$required = @(
    "VictusActivityMonitor.sln",
    "Directory.Build.props",
    "Setup.ps1",
    "Uninstall.ps1",
    "Build-And-Test.ps1",
    "src\VictusActivityMonitor.Common\VictusActivityMonitor.Common.csproj",
    "src\VictusActivityMonitor.Common\Models.cs",
    "src\VictusActivityMonitor.Common\Database.cs",
    "src\VictusActivityMonitor.Common\ReportBuilder.cs",
    "src\VictusActivityMonitor.Service\VictusActivityMonitor.Service.csproj",
    "src\VictusActivityMonitor.Service\Program.cs",
    "src\VictusActivityMonitor.Service\ProcessLifecycleMonitor.cs",
    "src\VictusActivityMonitor.Service\GmailMailer.cs",
    "src\VictusActivityMonitor.Service\Worker.cs",
    "src\VictusActivityMonitor.Agent\VictusActivityMonitor.Agent.csproj",
    "src\VictusActivityMonitor.Agent\Program.cs",
    "src\VictusActivityMonitor.Authorizer\VictusActivityMonitor.Authorizer.csproj",
    "src\VictusActivityMonitor.Authorizer\Program.cs"
)

foreach ($relative in $required) {
    $path = Join-Path $Root $relative
    if (-not (Test-Path $path)) {
        throw "Missing required file: $relative"
    }
}

# The service folder must not contain stale V2-only implementation files.
$stale = @(
    "src\VictusActivityMonitor.Service\DailyReportWorker.cs"
)

foreach ($relative in $stale) {
    if (Test-Path (Join-Path $Root $relative)) {
        throw "Stale V2 file present in V3: $relative"
    }
}

$serviceSource =
    Get-ChildItem `
        (Join-Path $Root "src\VictusActivityMonitor.Service") `
        -Filter "*.cs" |
        Select-Object -ExpandProperty FullName

foreach ($file in $serviceSource) {
    $text = Get-Content $file -Raw

    # Actual invasive APIs, not explanatory prose.
    foreach ($pattern in @(
        '\bSetWindowsHookEx\s*\(',
        '\bGetAsyncKeyState\s*\(',
        '\bSendInput\s*\(',
        '\bSendKeys\s*\(',
        '\bClipboard\.(GetText|SetText|GetData|SetData)\s*\('
    )) {
        if ($text -match $pattern) {
            throw "Invasive input API detected in $file"
        }
    }

    # Actual browser-private-data path/API indicators only.
    foreach ($pattern in @(
        '(?i)[\\/]Login Data',
        '(?i)[\\/]Cookies',
        '(?i)[\\/]Web Data',
        '(?i)[\\/]History[\\/]',
        '(?i)places\.sqlite'
    )) {
        if ($text -match $pattern) {
            throw "Browser private-data access pattern detected in $file"
        }
    }
}

$mailer =
    Get-Content `
        (Join-Path `
            $Root `
            "src\VictusActivityMonitor.Service\GmailMailer.cs") `
        -Raw

$authorizer =
    Get-Content `
        (Join-Path `
            $Root `
            "src\VictusActivityMonitor.Authorizer\Program.cs") `
        -Raw

if ($mailer -notmatch "GmailService\.Scope\.GmailSend") {
    throw "Service Gmail send scope is missing."
}

if ($authorizer -notmatch "GmailService\.Scope\.GmailSend") {
    throw "Authorizer Gmail send scope is missing."
}

foreach ($broad in @(
    "GmailReadonly",
    "gmail\.modify",
    "gmail\.metadata",
    "mail\.google\.com"
)) {
    if ($mailer -match $broad -or $authorizer -match $broad) {
        throw "Broad Gmail scope detected: $broad"
    }
}

$program =
    Get-Content `
        (Join-Path `
            $Root `
            "src\VictusActivityMonitor.Service\Program.cs") `
        -Raw

foreach ($requiredService in @(
    "GmailMailer",
    "ProcessLifecycleMonitor",
    "Worker"
)) {
    if ($program -notmatch $requiredService) {
        throw "Service registration missing: $requiredService"
    }
}

$database =
    Get-Content `
        (Join-Path `
            $Root `
            "src\VictusActivityMonitor.Common\Database.cs") `
        -Raw

foreach ($requiredMethod in @(
    "IsReportSent",
    "MarkGenerated",
    "MarkSent",
    "BuildDailySummary"
)) {
    if ($database -notmatch "public .* $requiredMethod\(") {
        throw "Database API missing: $requiredMethod"
    }
}

$setup =
    Get-Content `
        (Join-Path $Root "Setup.ps1") `
        -Raw

foreach ($needed in @(
    "SkipGmailAuthorization",
    "icacls",
    "SYSTEM:",
    "Administrators:",
    "sc.exe create",
    "schtasks.exe /Create"
)) {
    if ($setup -notmatch [regex]::Escape($needed)) {
        throw "Setup control missing: $needed"
    }
}

$readme =
    Get-Content `
        (Join-Path $Root "README.md") `
        -Raw

if ($readme -notmatch "gmail.send") {
    throw "README Gmail scope documentation missing."
}

Write-Host "STATIC VALIDATION: PASS" -ForegroundColor Green
Write-Host "Required files: $($required.Count)"
Write-Host "Stale V2 source check: PASS"
Write-Host "Invasive API check: PASS"
Write-Host "Browser private-data check: PASS"
Write-Host "Gmail scope check: PASS"
Write-Host "Service wiring check: PASS"
Write-Host "Database API check: PASS"
Write-Host "Installer security check: PASS"
