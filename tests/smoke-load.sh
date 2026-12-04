#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
SRC="$ROOT/BloodMoonPerf"
TEST="$(mktemp -d /tmp/opencode/bmp-load.XXXXXX)"
MODDIR="$TEST/userdata/Mods/BloodMoonPerf"
LOG=""

die() { printf 'FAIL: %s\n' "$*" >&2; exit 1; }

[ -x "$GAME/7DaysToDie.x86_64" ] || die "no existe $GAME/7DaysToDie.x86_64 (define GAME)"
[ -f "$GAME/serverconfig.xml" ] || die "falta $GAME/serverconfig.xml"
[ -f "$SRC/ModInfo.xml" ] || die "falta $SRC/ModInfo.xml"
[ -f "$SRC/BloodMoonPerf.dll" ] || die "falta $SRC/BloodMoonPerf.dll; ejecuta scripts/build.sh"
mkdir -p "$MODDIR" "$TEST/xdg"
cp "$GAME/serverconfig.xml" "$TEST/serverconfig.xml"
sed -i 's#<property name="ServerPort" value="26900"/>#<property name="ServerPort" value="26998"/>#' "$TEST/serverconfig.xml"
cp "$SRC/ModInfo.xml" "$SRC/BloodMoonPerf.dll" "$MODDIR/"
if [ -d "$SRC/Config" ]; then cp -r "$SRC/Config" "$MODDIR/Config"; fi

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

rm -f "$MODDIR/config.xml"
run_case missing-config "[BMP] config.xml no encontrado"

printf '%s\n' '<BloodMoonPerf><Queue DrainReady="true"' > "$MODDIR/config.xml"
run_case malformed-config "[BMP] config.xml ilegible" "[BMP] rol=dedicado"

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
run_case defaults "[BMP] rol=dedicado"

cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Bags Enabled="true" Radius="40" BloodMoonOnly="false" />
</BloodMoonPerf>
XML
run_case bags-dedicated "[BMP] parches bolsas=1"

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
run_case invalid-values "[BMP] Visual.Level=4 requiere AllowTestMode=true"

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
run_client client-patches "[BMP] parches cola=5 visuales=2 diagnostico=3"

rm -rf "$TEST"
echo "OK smoke-load"
