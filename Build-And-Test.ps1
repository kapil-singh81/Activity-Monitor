$ErrorActionPreference = "Stop"

$Root =
    Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK is required."
}

$Projects = @(
    "src\VictusActivityMonitor.Common\VictusActivityMonitor.Common.csproj",
    "src\VictusActivityMonitor.Service\VictusActivityMonitor.Service.csproj",
    "src\VictusActivityMonitor.Agent\VictusActivityMonitor.Agent.csproj",
    "src\VictusActivityMonitor.Authorizer\VictusActivityMonitor.Authorizer.csproj"
)

Write-Host "== RESTORE PROJECTS ==" -ForegroundColor Cyan
foreach ($relative in $Projects) {
    $project = Join-Path $Root $relative
    Write-Host "Restoring $relative"
    dotnet restore $project
}

Write-Host "== BUILD PROJECTS ==" -ForegroundColor Cyan
foreach ($relative in $Projects) {
    $project = Join-Path $Root $relative
    Write-Host "Building $relative"
    dotnet build $project -c Release --no-restore
}

Write-Host "== STATIC TESTS ==" -ForegroundColor Cyan
& (Join-Path $Root "tests\StaticValidation.ps1")

Write-Host "== PUBLISH CHECK ==" -ForegroundColor Cyan

$PublishProjects = @(
    "src\VictusActivityMonitor.Service\VictusActivityMonitor.Service.csproj",
    "src\VictusActivityMonitor.Agent\VictusActivityMonitor.Agent.csproj",
    "src\VictusActivityMonitor.Authorizer\VictusActivityMonitor.Authorizer.csproj"
)

$artifactRoot =
    Join-Path $Root "artifacts"

Remove-Item `
    $artifactRoot `
    -Recurse `
    -Force `
    -ErrorAction SilentlyContinue

New-Item `
    -ItemType Directory `
    -Force `
    -Path $artifactRoot |
    Out-Null

foreach ($relative in $PublishProjects) {
    $project =
        Join-Path $Root $relative

    $name =
        [IO.Path]::GetFileNameWithoutExtension($project)

    $out =
        Join-Path $artifactRoot $name

    dotnet publish `
        $project `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        --no-restore `
        -o $out

    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $relative" }

    $exe =
        Join-Path `
            $out `
            "$name.exe"

    if (-not (Test-Path $exe)) {
        throw "Publish output missing: $exe"
    }
}

Write-Host ""
Write-Host "ALL LOCAL BUILD/STATIC/PUBLISH TESTS PASSED." -ForegroundColor Green
