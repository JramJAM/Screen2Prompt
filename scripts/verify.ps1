#requires -Version 7.4
param([switch]$StageOnly)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet restore tests/Tests.csproj --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:TreatWarningsAsErrors=true
    foreach ($project in @('src/ScreenshotToChat.csproj', 'tests/Tests.csproj')) {
        dotnet format $project --verify-no-changes --no-restore
    }
    dotnet build tests/Tests.csproj -c Release --no-restore -warnaserror
    dotnet run --project tests/Tests.csproj -c Release --no-build --no-restore
    & ./scripts/package.ps1 -Label dev -StageOnly:$StageOnly
} finally {
    Pop-Location
}
