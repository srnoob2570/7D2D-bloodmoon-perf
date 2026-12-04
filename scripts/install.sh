#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
MODS_DIR="${MODS_DIR:-$HOME/.local/share/7DaysToDie/Mods}"

install_mod() {
  local name="$1" src="$ROOT/$1" target="$MODS_DIR/$1"
  [ -f "$src/ModInfo.xml" ] || { echo "ERROR: falta $src/ModInfo.xml" >&2; exit 1; }
  [ -f "$src/config.xml" ] || { echo "ERROR: falta $src/config.xml" >&2; exit 1; }
  [ -f "$src/$name.dll" ] || { echo "ERROR: falta $src/$name.dll; ejecuta scripts/build.sh" >&2; exit 1; }
  mkdir -p "$target"
  cp -f "$src/ModInfo.xml" "$target/ModInfo.xml"
  cp -f "$src/config.xml" "$target/config.xml"
  cp -f "$src/$name.dll" "$target/$name.dll"
  if [ -f "$src/ModSettings.xml" ]; then
    cp -f "$src/ModSettings.xml" "$target/ModSettings.xml"
  fi
  if [ -d "$src/Config" ]; then
    mkdir -p "$target/Config"
    if compgen -G "$src/Config/*.xml" >/dev/null; then
      cp -f "$src"/Config/*.xml "$target/Config/"
    fi
    if [ -f "$src/Config/Localization.csv" ]; then
      cp -f "$src/Config/Localization.csv" "$target/Config/"
    fi
  fi
  if [ -d "$src/UIAtlases" ]; then
    rm -rf "$target/UIAtlases"
    cp -r "$src/UIAtlases" "$target/UIAtlases"
  fi
  echo "OK: instalado en $target"
}

install_mod BloodMoonPerf
install_mod BloodMoonBags
echo "Reinicia el juego. No se toco ningun otro mod."
