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
env -u WAYLAND_DISPLAY XDG_SESSION_TYPE=x11 GDK_BACKEND=x11 NO_AT_BRIDGE=1 \
    dbus-run-session -- xvfb-run -a dotnet run --project "$project" -c Release --no-build --no-restore
bash scripts/package-linux.sh dev
