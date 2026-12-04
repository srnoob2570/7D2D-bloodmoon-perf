#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
MANAGED="$GAME/7DaysToDie_Data/Managed"
HARMONY="${HARMONY:-$GAME/Mods/0_TFP_Harmony}"
MCS="${MCS:-mcs}"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

command -v "$MCS" >/dev/null 2>&1 || die "no se encontro mcs (Mono C# compiler)"
[ -d "$MANAGED" ] || die "no existe el directorio Managed: $MANAGED (define GAME)"
[ -f "$HARMONY/0Harmony.dll" ] || die "no existe 0Harmony.dll en: $HARMONY (define HARMONY)"

for f in Assembly-CSharp.dll LogLibrary.dll netstandard.dll UnityEngine.CoreModule.dll UnityEngine.AnimationModule.dll System.Xml.Linq.dll; do
  [ -f "$MANAGED/$f" ] || die "falta $f en $MANAGED"
done

build() {
  local name="$1" out="$ROOT/$1" src="$ROOT/src/$1"
  [ -d "$src" ] || die "no existe $src"
  mkdir -p "$out"
  [ -f "$out/ModInfo.xml" ] || die "falta $out/ModInfo.xml"
  [ -f "$out/config.xml" ] || die "falta $out/config.xml"
  rm -f "$out/$name.dll"
  "$MCS" -target:library -langversion:latest -optimize+ -warn:4 \
    -out:"$out/$name.dll" \
    -lib:"$MANAGED" -lib:"$HARMONY" \
    -r:Assembly-CSharp.dll -r:LogLibrary.dll -r:0Harmony.dll \
    -r:UnityEngine.CoreModule.dll -r:UnityEngine.AnimationModule.dll \
    -r:netstandard.dll -r:System.Xml.Linq.dll \
    "$src"/*.cs
  printf 'OK: %s\n' "$out/$name.dll"
}

if [ "$#" -gt 0 ]; then
  for mod in "$@"; do
    build "$mod"
  done
else
  build BloodMoonPerf
  build BloodMoonBags
fi
