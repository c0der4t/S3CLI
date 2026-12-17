#!/usr/bin/env bash
# Build self-contained, single-file S3CLI executables for Windows, Linux and macOS.
#
# Requires the .NET 10 SDK. Run from the repository root:
#     ./publish.sh                 # all platforms below
#     ./publish.sh win-x64         # one or more specific RIDs
#
# Output (one native, dependency-free executable per platform, no .NET
# runtime install required on the target machine):
#     dist/win-x64/S3CLI.exe
#     dist/linux-x64/S3CLI
#     dist/osx-x64/S3CLI
#     dist/osx-arm64/S3CLI
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OUT="$ROOT/dist"

ALL_RIDS=(win-x64 linux-x64 osx-x64 osx-arm64)
RIDS=("${@:-${ALL_RIDS[@]}}")

# Allow "publish.sh a b" as well as the default when no args are given.
if [ "$#" -eq 0 ]; then
  RIDS=("${ALL_RIDS[@]}")
fi

PUBLISH_ARGS=(
  -c Release
  --self-contained true
  -p:PublishSingleFile=true
  -p:IncludeNativeLibrariesForSelfExtract=true
  -p:EnableCompressionInSingleFile=true
)

echo "Cleaning $OUT"
rm -rf "$OUT"

ARTIFACTS=()
for rid in "${RIDS[@]}"; do
  echo "==> Publishing $rid"
  dotnet publish "$ROOT/S3CLI.csproj" \
    -r "$rid" \
    "${PUBLISH_ARGS[@]}" \
    -o "$OUT/$rid"

  # Windows ships S3CLI.exe, everything else ships S3CLI.
  if [ -f "$OUT/$rid/S3CLI.exe" ]; then
    ARTIFACTS+=("$OUT/$rid/S3CLI.exe")
  else
    ARTIFACTS+=("$OUT/$rid/S3CLI")
  fi
done

echo
echo "Done. Artifacts:"
ls -lh "${ARTIFACTS[@]}"
