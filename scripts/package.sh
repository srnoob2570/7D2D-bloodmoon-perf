#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DIST="$ROOT/dist"
STAGE="$DIST/.stage"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

command -v zip >/dev/null 2>&1 || die "falta zip"

mod_version() {
  local version
  version=$(sed -n 's/.*<Version value="\([^"]*\)".*/\1/p' "$1/ModInfo.xml" | head -n1)
  [ -n "$version" ] || die "sin <Version> en $1/ModInfo.xml"
  printf '%s' "$version"
}

require() {
  local f
  for f in "$@"; do
    [ -f "$f" ] || die "falta $f"
  done
}

PERF_VERSION=$(mod_version "$ROOT/BloodMoonPerf")
BAGS_VERSION=$(mod_version "$ROOT/BloodMoonBags")
PERF_ZIP="BloodMoonPerf-$PERF_VERSION.zip"
BAGS_ZIP="BloodMoonBags-$BAGS_VERSION.zip"

require "$ROOT/BloodMoonPerf/ModInfo.xml" "$ROOT/BloodMoonPerf/config.xml" \
  "$ROOT/BloodMoonPerf/BloodMoonPerf.dll" "$ROOT/README.md" "$ROOT/LICENSE" \
  "$ROOT/docs/instalacion.md" "$ROOT/docs/configuracion.md"

require "$ROOT/BloodMoonBags/ModInfo.xml" "$ROOT/BloodMoonBags/config.xml" \
  "$ROOT/BloodMoonBags/BloodMoonBags.dll" \
  "$ROOT/BloodMoonBags/Config/items.xml" "$ROOT/BloodMoonBags/Config/blocks.xml" \
  "$ROOT/BloodMoonBags/Config/recipes.xml" "$ROOT/BloodMoonBags/Config/Localization.csv" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagYellow.png" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagBlue.png" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagRed.png" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagGold.png" \
  "$ROOT/README-bolsas.md" "$ROOT/docs/bolsas.md"

rm -rf "$STAGE"
mkdir -p "$STAGE/perf/BloodMoonPerf" "$STAGE/perf/docs" \
  "$STAGE/bags/BloodMoonBags/Config" "$STAGE/bags/BloodMoonBags/UIAtlases/ItemIconAtlas" \
  "$STAGE/bags/docs"

P="$STAGE/perf"
cp "$ROOT/BloodMoonPerf/ModInfo.xml" "$ROOT/BloodMoonPerf/config.xml" \
  "$ROOT/BloodMoonPerf/BloodMoonPerf.dll" "$P/BloodMoonPerf/"
cp "$ROOT/README.md" "$P/README.md"
cp "$ROOT/LICENSE" "$P/LICENSE"
cp "$ROOT/docs/instalacion.md" "$ROOT/docs/configuracion.md" "$P/docs/"

B="$STAGE/bags"
cp "$ROOT/BloodMoonBags/ModInfo.xml" "$ROOT/BloodMoonBags/config.xml" \
  "$ROOT/BloodMoonBags/BloodMoonBags.dll" "$B/BloodMoonBags/"
cp "$ROOT"/BloodMoonBags/Config/*.xml "$B/BloodMoonBags/Config/"
cp "$ROOT/BloodMoonBags/Config/Localization.csv" "$B/BloodMoonBags/Config/Localization.csv"
cp "$ROOT"/BloodMoonBags/UIAtlases/ItemIconAtlas/*.png "$B/BloodMoonBags/UIAtlases/ItemIconAtlas/"
cp "$ROOT/README-bolsas.md" "$B/README.md"
cp "$ROOT/LICENSE" "$B/LICENSE"
cp "$ROOT/docs/bolsas.md" "$B/docs/bolsas.md"

rm -rf "$DIST/BloodMoonBags" "$DIST/README.md" "$DIST/LICENSE" "$DIST/docs"
rm -f "$DIST/$PERF_ZIP" "$DIST/$BAGS_ZIP" "$DIST/SHA256SUMS.txt"

(cd "$P" && zip -q -r "$DIST/$PERF_ZIP" BloodMoonPerf README.md LICENSE docs)
(cd "$B" && zip -q -r "$DIST/$BAGS_ZIP" BloodMoonBags README.md LICENSE docs)
rm -rf "$STAGE"

(cd "$DIST" && sha256sum "$PERF_ZIP" "$BAGS_ZIP" > SHA256SUMS.txt)

printf 'OK: %s\n' "$DIST/$PERF_ZIP"
printf 'OK: %s\n' "$DIST/$BAGS_ZIP"
cat "$DIST/SHA256SUMS.txt"
