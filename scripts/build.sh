#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
MANAGED="$GAME/7DaysToDie_Data/Managed"
HARMONY="${HARMONY:-$GAME/Mods/0_TFP_Harmony}"
OUT="$ROOT/BloodMoonPerf"
MCS="${MCS:-mcs}"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

command -v "$MCS" >/dev/null 2>&1 || die "no se encontro mcs (Mono C# compiler)"
[ -d "$MANAGED" ] || die "no existe el directorio Managed: $MANAGED (define GAME)"
[ -f "$HARMONY/0Harmony.dll" ] || die "no existe 0Harmony.dll en: $HARMONY (define HARMONY)"

for f in Assembly-CSharp.dll LogLibrary.dll netstandard.dll UnityEngine.CoreModule.dll UnityEngine.AnimationModule.dll System.Xml.Linq.dll; do
  [ -f "$MANAGED/$f" ] || die "falta $f en $MANAGED"
done

mkdir -p "$OUT"
if [ ! -f "$OUT/ModInfo.xml" ] && [ -f "$ROOT/ModInfo.xml" ]; then cp "$ROOT/ModInfo.xml" "$OUT/ModInfo.xml"; fi
if [ ! -f "$OUT/config.xml" ] && [ -f "$ROOT/config.xml" ]; then cp "$ROOT/config.xml" "$OUT/config.xml"; fi
[ -f "$OUT/ModInfo.xml" ] || die "falta BloodMoonPerf/ModInfo.xml"
[ -f "$OUT/config.xml" ] || die "falta BloodMoonPerf/config.xml"

rm -f "$OUT/BloodMoonPerf.dll"
"$MCS" -target:library -langversion:latest -optimize+ -warn:4 \
  -out:"$OUT/BloodMoonPerf.dll" \
  -lib:"$MANAGED" -lib:"$HARMONY" \
  -r:Assembly-CSharp.dll -r:LogLibrary.dll -r:0Harmony.dll \
  -r:UnityEngine.CoreModule.dll -r:UnityEngine.AnimationModule.dll \
  -r:netstandard.dll -r:System.Xml.Linq.dll \
  "$ROOT"/src/*.cs

printf 'OK: %s\n' "$OUT/BloodMoonPerf.dll"
