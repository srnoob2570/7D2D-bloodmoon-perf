#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
TEST="$(mktemp -d /tmp/opencode/bmp-load.XXXXXX)"
LOG=""

die() { printf 'FAIL: %s\n' "$*" >&2; exit 1; }

[ -x "$GAME/7DaysToDie.x86_64" ] || die "no existe $GAME/7DaysToDie.x86_64 (define GAME)"
[ -f "$GAME/serverconfig.xml" ] || die "falta $GAME/serverconfig.xml"
[ -f "$ROOT/BloodMoonPerf/BloodMoonPerf.dll" ] || die "falta BloodMoonPerf.dll; ejecuta scripts/build.sh"
[ -f "$ROOT/BloodMoonBags/BloodMoonBags.dll" ] || die "falta BloodMoonBags.dll; ejecuta scripts/build.sh"

mkdir -p "$TEST/xdg"
cp "$GAME/serverconfig.xml" "$TEST/serverconfig.xml"
sed -i 's#<property name="ServerPort" value="26900"/>#<property name="ServerPort" value="26998"/>#' "$TEST/serverconfig.xml"

run_case() {
  local name="$1" expect="$2" forbid="${3:-}"
  LOG="$TEST/$name.log"
  rm -f "$LOG"
  cd "$GAME"
  XDG_CONFIG_HOME="$TEST/xdg" setsid ./7DaysToDie.x86_64 \
    -logfile "$LOG" -quit -batchmode -nographics -dedicated \
    -userdatafolder="$TEST/userdata" -configfile="$TEST/serverconfig.xml" \
    > "$TEST/$name.stdout" 2>&1 &
  local pid=$!
  for i in $(seq 1 25); do
    if grep -Fq -- "$expect" "$LOG" 2>/dev/null; then break; fi
    if ! kill -0 "$pid" 2>/dev/null; then break; fi
    sleep 1
  done
  kill -TERM -"$pid" 2>/dev/null || true
  sleep 1
  kill -KILL -"$pid" 2>/dev/null || true
  wait "$pid" 2>/dev/null || true

  if ! grep -Fq -- "$expect" "$LOG"; then
    echo "--- $name log tail ---" >&2
    tail -40 "$LOG" >&2 || true
    die "$name: no aparecio '$expect' (log: $LOG)"
  fi
  if [ -n "$forbid" ] && grep -Fq -- "$forbid" "$LOG"; then
    echo "--- $name log tail ---" >&2
    tail -40 "$LOG" >&2 || true
    die "$name: aparecio lo prohibido '$forbid' (log: $LOG)"
  fi
  echo "OK $name"
}

# --- BloodMoonPerf (cliente) ---
MODDIR="$TEST/userdata/Mods/BloodMoonPerf"
mkdir -p "$MODDIR"
cp "$ROOT/BloodMoonPerf/ModInfo.xml" "$ROOT/BloodMoonPerf/BloodMoonPerf.dll" "$MODDIR/"

rm -f "$MODDIR/config.xml"
run_case perf-missing-config "[BMP] config.xml no encontrado"

printf '%s\n' '<BloodMoonPerf><Queue DrainReady="true"' > "$MODDIR/config.xml"
run_case perf-malformed "[BMP] config.xml ilegible" "[BMP] rol=dedicado"

cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Queue DrainReady="false" NoSyncLoad="false" />
  <CompletionBudget Enabled="false" BudgetMilliseconds="2.0" />
  <Fairness Enabled="false" />
  <Visual Level="0" AllowTestMode="false" />
  <Diagnostics Enabled="false" IntervalSeconds="1.0" />
</BloodMoonPerf>
XML
run_case perf-defaults "[BMP] rol=dedicado"

cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Queue DrainReady="true" NoSyncLoad="true" />
  <CompletionBudget Enabled="true" BudgetMilliseconds="9.0" />
  <Visual Level="4" AllowTestMode="false" />
  <Diagnostics Enabled="true" IntervalSeconds="0.1" />
  <Foo Bar="1" />
</BloodMoonPerf>
XML
run_case perf-invalid-values "[BMP] Visual.Level=4 requiere AllowTestMode=true"

run_client() {
  local name="$1" expect="$2"
  LOG="$TEST/$name.log"
  rm -f "$LOG"
  cd "$GAME"
  XDG_CONFIG_HOME="$TEST/xdg" setsid ./7DaysToDie.x86_64 \
    -logfile "$LOG" -quit -batchmode -nographics \
    -userdatafolder="$TEST/userdata" \
    > "$TEST/$name.stdout" 2>&1 &
  local pid=$!
  for i in $(seq 1 25); do
    if grep -Fq -- "$expect" "$LOG" 2>/dev/null; then break; fi
    if ! kill -0 "$pid" 2>/dev/null; then break; fi
    sleep 1
  done
  kill -TERM -"$pid" 2>/dev/null || true
  sleep 1
  kill -KILL -"$pid" 2>/dev/null || true
  wait "$pid" 2>/dev/null || true

  if ! grep -Fq -- "$expect" "$LOG"; then
    echo "--- $name log tail ---" >&2
    tail -40 "$LOG" >&2 || true
    die "$name: no aparecio '$expect' (log: $LOG)"
  fi
  echo "OK $name"
}

cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Queue DrainReady="true" NoSyncLoad="true" />
  <CompletionBudget Enabled="true" BudgetMilliseconds="2.0" />
  <Visual Level="2" AllowTestMode="false" />
  <Diagnostics Enabled="true" IntervalSeconds="1.0" />
</BloodMoonPerf>
XML
run_client perf-client-patches "[BMP] parches cola=5 visuales=2 diagnostico=3"

# --- BloodMoonBags (servidor y cliente) ---
MODDIR="$TEST/userdata/Mods/BloodMoonBags"
mkdir -p "$MODDIR"
cp -r "$ROOT/BloodMoonBags/ModInfo.xml" "$ROOT/BloodMoonBags/config.xml" \
  "$ROOT/BloodMoonBags/BloodMoonBags.dll" "$ROOT/BloodMoonBags/Config" \
  "$ROOT/BloodMoonBags/UIAtlases" "$MODDIR/"

cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonBags Radius="40" BloodMoonOnly="false" DespawnCorpsesOnBloodMoon="true" />
XML
run_case bags-on "[BMB] bolsas on radio=40 solo_bm=False loot=servidor despawn_bm=True"
run_client bags-client "UIAtlas ItemIconAtlas: Pack took"

printf '%s\n' '<BloodMoonBags Radius="40"' > "$MODDIR/config.xml"
run_case bags-malformed "[BMB] config.xml ilegible" "[BMB] bolsas on"

rm -rf "$TEST"
echo "OK smoke-load"
