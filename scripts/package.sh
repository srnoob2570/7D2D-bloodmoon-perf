#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DIST="$ROOT/dist"
STAGE="$DIST/.stage"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

command -v zip >/dev/null 2>&1 || die "falta zip"
command -v sha256sum >/dev/null 2>&1 || die "falta sha256sum"

mod_version() {
  local version
  version=$(sed -n 's/.*<Version value="\([^"]*\)".*/\1/p' "$1/ModInfo.xml" | head -n1)
  [ -n "$version" ] || die "sin <Version> en $1/ModInfo.xml"
  printf '%s' "$version"
}

code_version() {
  local version
  version=$(sed -n 's/.*public const string Version = "\([^"]*\)";.*/\1/p' "$1" | head -n1)
  [ -n "$version" ] || die "sin Version en $1"
  printf '%s' "$version"
}

require() {
  local f
  for f in "$@"; do
    [ -f "$f" ] || die "falta $f"
  done
}

BAGS_VERSION=$(mod_version "$ROOT/BloodMoonBags")
CODE_VERSION=$(code_version "$ROOT/src/BloodMoonBags/BloodMoonBagsMod.cs")
[ "$BAGS_VERSION" = "$CODE_VERSION" ] || die "versión desalineada: ModInfo.xml=$BAGS_VERSION BloodMoonBagsMod.cs=$CODE_VERSION"

BAGS_ZIP="BloodMoonBags-$BAGS_VERSION.zip"

require "$ROOT/BloodMoonBags/ModInfo.xml" "$ROOT/BloodMoonBags/config.xml" \
  "$ROOT/BloodMoonBags/BloodMoonBags.dll" \
  "$ROOT/BloodMoonBags/Config/items.xml" "$ROOT/BloodMoonBags/Config/blocks.xml" \
  "$ROOT/BloodMoonBags/Config/recipes.xml" "$ROOT/BloodMoonBags/Config/Localization.csv" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagYellow.png" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagBlue.png" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagRed.png" \
  "$ROOT/BloodMoonBags/UIAtlases/ItemIconAtlas/bmpBagGold.png" \
  "$ROOT/README-bolsas.md" "$ROOT/LICENSE" "$ROOT/docs/bolsas.md"

rm -rf "$STAGE"
mkdir -p "$STAGE/bags/BloodMoonBags/Config" "$STAGE/bags/BloodMoonBags/UIAtlases/ItemIconAtlas" \
  "$STAGE/bags/docs"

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
rm -f "$DIST"/BloodMoonPerf-*.zip "$DIST"/BloodMoonBags-*.zip "$DIST/SHA256SUMS.txt"

(cd "$B" && zip -q -r "$DIST/$BAGS_ZIP" BloodMoonBags README.md LICENSE docs)
rm -rf "$STAGE"

(cd "$DIST" && sha256sum "$BAGS_ZIP" > SHA256SUMS.txt)

printf 'OK: %s\n' "$DIST/$BAGS_ZIP"
cat "$DIST/SHA256SUMS.txt"
