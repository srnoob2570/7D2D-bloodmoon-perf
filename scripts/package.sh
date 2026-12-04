#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="0.9.0-beta.1"
DIST="$ROOT/dist"
STAGE="$DIST/BloodMoonPerf"
DOCS="$DIST/docs"
ZIP="BloodMoonPerf-$VERSION.zip"
SRC="$ROOT/BloodMoonPerf"

command -v zip >/dev/null 2>&1 || { echo "ERROR: falta zip" >&2; exit 1; }

for f in "$SRC/ModInfo.xml" "$SRC/config.xml" "$SRC/BloodMoonPerf.dll" "$ROOT/README.md" "$ROOT/LICENSE" "$ROOT/CHANGELOG.md" "$SRC/Config/items.xml" "$SRC/Config/blocks.xml" "$SRC/Config/recipes.xml" "$SRC/Config/Localization.csv"; do
  [ -f "$f" ] || { echo "ERROR: falta $f" >&2; exit 1; }
done

rm -rf "$STAGE" "$DOCS"
mkdir -p "$STAGE" "$DOCS"
cp "$SRC/ModInfo.xml" "$STAGE/ModInfo.xml"
cp "$SRC/config.xml" "$STAGE/config.xml"
cp "$SRC/BloodMoonPerf.dll" "$STAGE/BloodMoonPerf.dll"
mkdir -p "$STAGE/Config"
cp "$SRC"/Config/*.xml "$STAGE/Config/"
cp "$SRC/Config/Localization.csv" "$STAGE/Config/Localization.csv"
cp "$ROOT/README.md" "$DIST/README.md"
cp "$ROOT/LICENSE" "$DIST/LICENSE"
cp "$ROOT/CHANGELOG.md" "$DIST/CHANGELOG.md"
cp "$ROOT/docs/instalacion.md" "$DOCS/instalacion.md"
cp "$ROOT/docs/configuracion.md" "$DOCS/configuracion.md"

rm -f "$DIST/$ZIP" "$DIST/SHA256SUMS.txt"
(
  cd "$DIST"
  zip -q -r "$ZIP" BloodMoonPerf README.md LICENSE CHANGELOG.md docs
  sha256sum "$ZIP" > SHA256SUMS.txt
)

echo "OK: $DIST/$ZIP"
cat "$DIST/SHA256SUMS.txt"
