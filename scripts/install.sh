#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
MODS_DIR="${MODS_DIR:-$HOME/.local/share/7DaysToDie/Mods}"
TARGET="$MODS_DIR/BloodMoonPerf"
SRC="$ROOT/BloodMoonPerf"

[ -f "$SRC/ModInfo.xml" ] || { echo "ERROR: falta $SRC/ModInfo.xml" >&2; exit 1; }
[ -f "$SRC/config.xml" ] || { echo "ERROR: falta $SRC/config.xml" >&2; exit 1; }
[ -f "$SRC/BloodMoonPerf.dll" ] || { echo "ERROR: falta $SRC/BloodMoonPerf.dll; ejecuta scripts/build.sh" >&2; exit 1; }

mkdir -p "$TARGET"
cp -f "$SRC/ModInfo.xml" "$TARGET/ModInfo.xml"
cp -f "$SRC/config.xml" "$TARGET/config.xml"
cp -f "$SRC/BloodMoonPerf.dll" "$TARGET/BloodMoonPerf.dll"

echo "OK: instalado en $TARGET"
echo "Reinicia el juego. No se toco ningun otro mod."
