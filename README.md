# Activity Monitor

## 1. What this application does

Activity Monitor is a Windows activity-monitoring and daily-reporting system built with .NET 10.

It runs as a background Windows Service plus a per-user collector.

### It records

- Process start/stop runtime.
- The foreground application currently in use.
- The foreground window title.
- Browser site/page titles when they are exposed in the browser window title.
- Idle periods.

### It does not record

- Exact browser URLs.
- Browser history databases.
- Cookies.
- Passwords.
- Keystrokes.
- Clipboard contents.
- Page contents.
- Email contents.
- Private/incognito browsing data by bypassing browser privacy boundaries.

The browser information is derived from the visible foreground window title supplied by Windows.

---

## 2. Architecture

The application has four projects:

```text
VictusActivityMonitor.Common
    SQLite database + data models + report generation

VictusActivityMonitor.Service
    Windows Service
    Process lifecycle monitoring
    Daily report generation
    Gmail delivery

VictusActivityMonitor.Agent
    Per-user foreground-window collector
    Runs in the interactive user session

VictusActivityMonitor.Authorizer
    One-time Google OAuth authorization
```

Runtime storage is created under:

```text
C:\ProgramData\VictusActivityMonitor
```

Installed executables are placed under:

```text
C:\Program Files\VictusActivityMonitor
```

Sensitive Google credential/token data is stored under:

```text
C:\ProgramData\VictusActivityMonitor\Secure
```

The Secure directory is protected so that only `SYSTEM` and `Administrators` receive full access.

---

# 3. Requirements

## Target machine

- Windows 10/11 64-bit.
- Administrator access for installation.
- Internet access for Google OAuth and Gmail delivery.
- .NET 10 SDK for the current source-based build/install workflow.

The project is configured for `win-x64` and self-contained publishing.

## Google

You need:

1. A Google Cloud project.
2. A Google OAuth Desktop App client.
3. The downloaded `credentials.json` file.
4. The Gmail account that will authorize the application.
5. The Gmail address that should receive the daily reports.

The application requests only:

```text
https://www.googleapis.com/auth/gmail.send
```

Do not use a service-account password, Gmail password, or an application password.

---

# 4. Configure the report recipient

This V3 source currently stores the recipient directly in the source code.

Before installing, configure the recipient address in **two places**.

## File 1: `src\VictusActivityMonitor.Service\GmailMailer.cs`

Current location:

```text
Line 13-14
```

Current code:

```csharp
private const string Recipient =
    "YOUR_EMAIL_HERE";
```

Replace `YOUR_EMAIL_HERE` with the Gmail address that should receive reports.

Example:

```csharp
private const string Recipient =
    "owner@example.com";
```

## File 2: `src\VictusActivityMonitor.Authorizer\Program.cs`

Current location:

```text
Line 9-10
```

Current code:

```csharp
private const string Recipient =
    "YOUR_EMAIL_HERE";
```

Use the **same recipient address** here.

The Authorizer only displays the address after successful authorization; the Service's `GmailMailer` is what actually sends the report.

### Important

Do not leave the repository owner's personal address hard-coded in a public/base version of the project.

For a public release, convert this value to installer configuration instead of editing source code manually.

---

# 5. Prepare Google OAuth

Use the Google Cloud project that owns the OAuth Desktop App credential.

Create/download the Desktop App OAuth credential and obtain:

```text
credentials.json
```

Place that file temporarily in the project root beside:

```text
Setup.ps1
```

The layout should look like:

```text
VictusActivityMonitorV3\
    credentials.json
    Setup.ps1
    Build-And-Test.ps1
    VictusActivityMonitor.sln
    ...
```

### OAuth test-mode users

If the Google OAuth app is in Testing status, the Gmail account that will authorize the application must be configured as an allowed test user in the Google Cloud project before authorization.

Use the account that should actually send the reports on that laptop when the browser authorization window appears.

---

# 6. Source-tree preparation

Before building, remove generated build folders if this is a fresh source checkout that previously contained build output.

Delete:

```text
artifacts\

src\VictusActivityMonitor.Agent\bin\
src\VictusActivityMonitor.Agent\obj\

src\VictusActivityMonitor.Authorizer\bin\
src\VictusActivityMonitor.Authorizer\obj\

src\VictusActivityMonitor.Common\bin\
src\VictusActivityMonitor.Common\obj\

src\VictusActivityMonitor.Service\bin\
src\VictusActivityMonitor.Service\obj\
```

These are generated files and are not required in source control.

Do not delete:

```text
src\
tests\
docs\
Build-And-Test.ps1
Setup.ps1
Uninstall.ps1
Directory.Build.props
VictusActivityMonitor.sln
```

---

# 7. Build and test before installation

Open **Windows PowerShell as Administrator**.

Go to the project root:

```powershell
cd C:\VictusActivityMonitorV3
```

Allow the current PowerShell process to run the scripts:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
```

Run the full build/test pipeline:

```powershell
.\Build-And-Test.ps1
```

The script performs:

```text
Restore all projects
    ↓
Build all projects
    ↓
Static validation
    ↓
Self-contained win-x64 publish
    ↓
Verify published executables
```

The final successful line must be:

```text
ALL LOCAL BUILD/STATIC/PUBLISH TESTS PASSED.
```

Do not install the service if the build/test pipeline fails.

---

# 8. Install the application

`Setup.ps1` requires Administrator privileges because it creates a Windows Service, creates a scheduled task, writes to Program Files/ProgramData and configures protected ACLs.

Open an **Administrator PowerShell** window.

Run:

```powershell
cd C:\VictusActivityMonitorV3
Set-ExecutionPolicy -Scope Process Bypass
.\Setup.ps1
```

The current installer performs these operations:

```text
Create Program Files installation directories
        ↓
Create ProgramData directories
        ↓
Protect Secure storage
        ↓
Copy credentials.json to protected storage
        ↓
Create config.json
        ↓
Publish Service
        ↓
Publish Agent
        ↓
Publish Authorizer
        ↓
Create Windows Service
        ↓
Create logon scheduled task for Agent
        ↓
Run one-time Google OAuth authorization
        ↓
Move OAuth token into protected storage
        ↓
Start Windows Service
```

---

# 9. Google authorization during installation

When the installer says:

```text
Starting one-time Gmail authorization...
```

a browser authorization flow is opened.

Sign into the **Gmail account that should send reports from this laptop**.

Approve the requested Gmail send permission.

After successful authorization, the installer moves the OAuth token into:

```text
C:\ProgramData\VictusActivityMonitor\Secure\oauth-token
```

The Google credential is copied to:

```text
C:\ProgramData\VictusActivityMonitor\Secure\credentials.json
```

Once installation and authorization have been verified, the original project-root `credentials.json` may be removed from that working directory.

Never publish a real `credentials.json` in a public repository.

---

# 10. Verify the installation

## Windows Service

```powershell
Get-Service "Victus Activity Monitor"
```

Expected:

```text
Running
```

Check the service process:

```powershell
Get-Process -Name "VictusActivityMonitor.Service" |
    Select-Object Name, Id, StartTime, CPU, WorkingSet64
```

## User collector task

```powershell
Get-ScheduledTask |
    Where-Object TaskName -eq "Victus Activity Monitor - User Collector" |
    Select-Object TaskName, State
```

The task is registered for the interactive user session.

## Installed files

```powershell
Get-ChildItem "C:\Program Files\VictusActivityMonitor" -Recurse |
    Select-Object FullName, Length
```

Expected directories:

```text
Service\
Agent\
Authorizer\
```

## Protected storage

```powershell
Get-ChildItem "C:\ProgramData\VictusActivityMonitor\Secure" -Recurse |
    Select-Object FullName, Length
```

Verify permissions:

```powershell
icacls "C:\ProgramData\VictusActivityMonitor\Secure"
```

---

# 11. Functional test

Use the computer normally for several minutes.

Switch between applications such as:

```text
Chrome
File Explorer
PowerShell
VS Code
```

The Agent records foreground application/window-title intervals.

Process runtime is recorded by the Service's process polling component.

You can verify the SQLite files:

```powershell
Get-ChildItem "C:\ProgramData\VictusActivityMonitor" |
    Select-Object Name, Length, LastWriteTime
```

The database is:

```text
C:\ProgramData\VictusActivityMonitor\activity.db
```

SQLite WAL files may also be present:

```text
activity.db-wal
activity.db-shm
```

Their presence is normal.

---

# 12. Daily reports

The Service checks for an unprocessed report for the previous local calendar day.

Reports are written to:

```text
C:\ProgramData\VictusActivityMonitor\Reports
```

Files follow this pattern:

```text
Activity_YYYY-MM-DD.html
```

The HTML report contains:

- Active foreground time.
- Non-active time.
- First/last activity.
- Most-used applications.
- Browser activity based on visible window titles.
- Process runtime.

The report is then sent by Gmail when email is enabled.

The Service records report state in the SQLite `reports` table using:

```text
generated_utc
sent_utc
```

A populated `sent_utc` indicates that the Gmail send operation completed successfully.

---

# 13. Test without Gmail

For a local-only installation test, use:

```powershell
.\Setup.ps1 -SkipGmailAuthorization
```

This sets:

```json
{
  "EmailEnabled": false
}
```

and allows you to test the Service, Agent, SQLite storage and local report generation without performing Google authorization.

Do not use this mode when you want automatic email delivery.

---

# 14. Troubleshooting workflow for an AI agent

An automated coding/installation agent should follow this sequence and should not skip ahead after a failed stage.

## Step A — verify environment

```powershell
dotnet --version
```

Require .NET 10 SDK.

## Step B — verify credentials

```powershell
Test-Path .\credentials.json
```

Required unless `-SkipGmailAuthorization` is being used.

## Step C — build

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Build-And-Test.ps1
```

Stop on any failure.

## Step D — install

Run Administrator PowerShell:

```powershell
.\Setup.ps1
```

## Step E — verify service

```powershell
Get-Service "Victus Activity Monitor"
```

If not `Running`, inspect:

```powershell
Get-WinEvent -FilterHashtable @{
    LogName='Application'
    StartTime=(Get-Date).AddMinutes(-10)
} |
Select-Object -First 30 TimeCreated, ProviderName, Id, LevelDisplayName, Message |
Format-List
```

Also inspect Service Control Manager events:

```powershell
Get-WinEvent -FilterHashtable @{
    LogName='System'
    ProviderName='Service Control Manager'
    StartTime=(Get-Date).AddMinutes(-10)
} |
Select-Object -First 20 TimeCreated, Id, LevelDisplayName, Message |
Format-List
```

## Step F — verify Agent

```powershell
Get-ScheduledTask |
    Where-Object TaskName -eq "Victus Activity Monitor - User Collector" |
    Select-Object TaskName, State
```

Then, if required:

```powershell
Start-ScheduledTask -TaskName "Victus Activity Monitor - User Collector"
```

## Step G — verify activity data

Check:

```text
C:\ProgramData\VictusActivityMonitor\activity.db
```

New activity should produce new database rows while the collector is running.

## Step H — verify reports

```powershell
Get-ChildItem "C:\ProgramData\VictusActivityMonitor\Reports"
```

## Step I — verify email state

Check the `reports` table for:

```text
generated_utc
sent_utc
```

If `sent_utc` is populated, the send operation completed.

---

# 15. Clean uninstall

Run Administrator PowerShell:

```powershell
cd C:\VictusActivityMonitorV3
Set-ExecutionPolicy -Scope Process Bypass
.\Uninstall.ps1
```

The uninstall removes:

- The Windows Service.
- The scheduled user collector task.

The current `Uninstall.ps1` intentionally leaves:

```text
C:\ProgramData\VictusActivityMonitor
```

untouched so activity data and sensitive credentials are not deleted accidentally.

If a complete data wipe is required, delete that directory separately only after confirming that the service and scheduled task are removed.

---

# 16. Repository rules

For a private deployment repository, `credentials.json` may be kept temporarily if the repository is private and tightly controlled.

For a public/base repository:

**Never commit:**

```text
credentials.json
OAuth tokens
activity.db
activity.db-wal
activity.db-shm
Reports/
Secure/
Runtime build output
```

The recipient email should also be configurable rather than tied to one person's address.

Recommended future public configuration:

```text
recipient email → installer/configuration
Google OAuth credential → user-provided credentials.json
OAuth token → local protected storage
```

---

# 17. Current deployment model

The current source-based installer publishes the Service, Agent and Authorizer during `Setup.ps1` execution.

The build pipeline publishes validated artifacts under:

```text
artifacts\
```

The long-term distribution goal should be a pre-published, self-contained package so that a target machine does not need the source tree or SDK just to install the already-tested application.

Until that distribution packaging is changed, use the source project plus `Setup.ps1` as the supported installation path.

---

# 18. Quick installation checklist

An AI agent or human installer can use this checklist:

```text
[ ] Windows 64-bit confirmed
[ ] .NET 10 SDK installed
[ ] Google OAuth Desktop App exists
[ ] Gmail account added as OAuth test user if required
[ ] credentials.json placed beside Setup.ps1
[ ] Recipient configured in GmailMailer.cs
[ ] Recipient configured in Authorizer Program.cs
[ ] Build-And-Test.ps1 passes completely
[ ] Administrator PowerShell opened
[ ] Setup.ps1 completed
[ ] Google authorization completed
[ ] Service = Running
[ ] User Collector task = registered
[ ] Secure credentials/token storage exists
[ ] Foreground data is being recorded
[ ] Process data is being recorded
[ ] Daily HTML report exists
[ ] sent_utc is populated after successful email delivery
[ ] Original project-root credentials.json removed after verification
```

---

# 19. Important operational note

This is an observation-only activity monitoring application. It is designed to collect the limited activity signals documented above and send daily reports. Do not modify it to bypass browser privacy protections, capture passwords/keystrokes/clipboard data, or collect private browser storage.
