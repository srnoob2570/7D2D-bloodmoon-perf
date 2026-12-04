#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="1.0.0"
DIST="$ROOT/dist"
ZIP="BloodMoonBags-$VERSION.zip"
SRC="$ROOT/BloodMoonBags"

command -v zip >/dev/null 2>&1 || { echo "ERROR: falta zip" >&2; exit 1; }

for f in "$SRC/ModInfo.xml" "$SRC/config.xml" "$SRC/BloodMoonBags.dll" \
  "$SRC/Config/items.xml" "$SRC/Config/blocks.xml" "$SRC/Config/recipes.xml" \
  "$SRC/Config/Localization.csv" "$ROOT/README-bolsas.md" "$ROOT/LICENSE"; do
  [ -f "$f" ] || { echo "ERROR: falta $f" >&2; exit 1; }
done

STAGE="$DIST/BloodMoonBags"
DOCS="$DIST/docs"
rm -rf "$STAGE" "$DOCS"
mkdir -p "$STAGE/Config" "$DOCS"

cp "$SRC/ModInfo.xml" "$STAGE/ModInfo.xml"
cp "$SRC/config.xml" "$STAGE/config.xml"
cp "$SRC/BloodMoonBags.dll" "$STAGE/BloodMoonBags.dll"
cp "$SRC"/Config/*.xml "$STAGE/Config/"
cp "$SRC/Config/Localization.csv" "$STAGE/Config/Localization.csv"
cp "$ROOT/README-bolsas.md" "$DIST/README.md"
cp "$ROOT/LICENSE" "$DIST/LICENSE"
cp "$ROOT/docs/bolsas.md" "$DOCS/bolsas.md"

rm -f "$DIST/$ZIP" "$DIST/SHA256SUMS.txt"
(
  cd "$DIST"
  zip -q -r "$ZIP" BloodMoonBags README.md LICENSE docs
  sha256sum "$ZIP" > SHA256SUMS.txt
)

echo "OK: $DIST/$ZIP"
cat "$DIST/SHA256SUMS.txt"
