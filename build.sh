#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if [ -z "${X_RAY_FFMPEG:-}" ] && [ -x /usr/lib/jellyfin-ffmpeg/ffmpeg ]; then
  export X_RAY_FFMPEG=/usr/lib/jellyfin-ffmpeg/ffmpeg
fi
dotnet restore SmartXRay.slnx -m:1 --configfile NuGet.Config --locked-mode
dotnet build SmartXRay.slnx -c Release --no-restore -m:1
dotnet test tests --no-build -c Release -m:1
out=$(mktemp -d "$PWD/artifacts-XXXXXXXX")
dotnet tools/package/bin/Release/net10.0/Package.dll "$out" | tee "$out/SHA256SUMS"
printf 'Pakete in %s\n' "$out"
