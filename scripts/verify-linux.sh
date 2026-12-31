#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1
project=tests/linux/LinuxTests.csproj
dotnet restore "$project" --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:TreatWarningsAsErrors=true
for file in src/linux/ScreenToBotCheck.Linux.csproj "$project"; do
    dotnet format "$file" --no-restore --verify-no-changes
done
dotnet build "$project" -c Release --no-restore -warnaserror
bash scripts/test-linux-displays.sh tests/linux/bin/Release/net10.0/linux-x64/LinuxTests
bash scripts/package-linux.sh dev
