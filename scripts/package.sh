#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export PATH="/opt/homebrew/opt/dotnet@10/bin:${PATH}"
export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet@10/libexec}"

VERSION="1.0.8.0"
NAME="ChapterImageOffset"
OUT_DIR="${ROOT}/dist/${NAME}_${VERSION}"
ZIP_PATH="${ROOT}/dist/${NAME}_${VERSION}.zip"

dotnet build "${ROOT}/src/Jellyfin.Plugin.ChapterOffset/Jellyfin.Plugin.ChapterOffset.csproj" -c Release

rm -rf "${OUT_DIR}" "${ZIP_PATH}"
mkdir -p "${OUT_DIR}"

cp "${ROOT}/src/Jellyfin.Plugin.ChapterOffset/bin/Release/net10.0/Jellyfin.Plugin.ChapterOffset.dll" "${OUT_DIR}/"
cp "${ROOT}/meta.json" "${OUT_DIR}/meta.json"

(
  cd "${ROOT}/dist"
  zip -r "${NAME}_${VERSION}.zip" "${NAME}_${VERSION}"
)

echo "Created ${OUT_DIR}"
echo "Created ${ZIP_PATH}"
