#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
TARGET="${1:-all}"
TEST="$(mktemp -d /tmp/opencode/bmp-load.XXXXXX)"
LOG=""

die() { printf 'FAIL: %s\n' "$*" >&2; exit 1; }

case "$TARGET" in
  all|BloodMoonPerf|BloodMoonBags) ;;
  *) die "objetivo inválido: $TARGET (usa all, BloodMoonPerf o BloodMoonBags)" ;;
esac

[ -x "$GAME/7DaysToDie.x86_64" ] || die "no existe $GAME/7DaysToDie.x86_64 (define GAME)"
[ -f "$GAME/serverconfig.xml" ] || die "falta $GAME/serverconfig.xml"
if [ "$TARGET" = "all" ] || [ "$TARGET" = "BloodMoonPerf" ]; then
  [ -f "$ROOT/BloodMoonPerf/BloodMoonPerf.dll" ] || die "falta BloodMoonPerf.dll; ejecuta scripts/build.sh"
fi
if [ "$TARGET" = "all" ] || [ "$TARGET" = "BloodMoonBags" ]; then
  [ -f "$ROOT/BloodMoonBags/BloodMoonBags.dll" ] || die "falta BloodMoonBags.dll; ejecuta scripts/build.sh"
fi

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

if [ "$TARGET" = "all" ] || [ "$TARGET" = "BloodMoonPerf" ]; then
# --- BloodMoonPerf (cliente) ---
MODDIR="$TEST/userdata/Mods/BloodMoonPerf"
mkdir -p "$MODDIR"
cp -r "$ROOT/BloodMoonPerf/ModInfo.xml" "$ROOT/BloodMoonPerf/ModSettings.xml" \
  "$ROOT/BloodMoonPerf/BloodMoonPerf.dll" "$ROOT/BloodMoonPerf/Config" "$MODDIR/"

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
fi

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

if [ "$TARGET" = "all" ] || [ "$TARGET" = "BloodMoonPerf" ]; then
cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Queue DrainReady="true" NoSyncLoad="true" />
  <CompletionBudget Enabled="true" BudgetMilliseconds="2.0" />
  <Visual Level="2" AllowTestMode="false" LodDistanceMeters="16.0" LodIntervalFrames="2" />
  <Diagnostics Enabled="true" IntervalSeconds="1.0" />
</BloodMoonPerf>
XML
run_client perf-client-patches "[BMP] parches cola=5 visuales=2 diagnostico=3"
grep -Fq -- "[BMP] Visual on level=2 lod_m=16 lod_n=2 patches=2" "$TEST/perf-client-patches.log" || die "perf-client-patches: no aparecio lod_m=16 lod_n=2"

mkdir -p "$TEST/userdata/Mods/00000-Gears" "$TEST/userdata/Gears"
cat > "$TEST/userdata/Mods/00000-Gears/ModInfo.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<xml><Name value="Gears" /><DisplayName value="Gears" /><Version value="8.0.0" /><Description value="stub" /><Author value="test" /></xml>
XML
cat > "$TEST/userdata/Gears/ModSettings.xml" <<'XML'
<ModSettings>
  <Mod name="BloodMoonPerf">
    <Tab name="Queue">
      <Category name="Queue">
        <Setting name="DrainReady" value="true" />
      </Category>
      <Category name="CompletionBudget">
        <Setting name="Enabled" value="true" />
        <Setting name="BudgetMilliseconds" value="3.5" />
      </Category>
    </Tab>
    <Tab name="Visual">
      <Category name="Visual">
        <Setting name="Level" value="3" />
        <Setting name="LodDistanceMeters" value="24" />
        <Setting name="LodIntervalFrames" value="3" />
      </Category>
    </Tab>
    <Tab name="Diagnostics">
      <Category name="Diagnostics">
        <Setting name="Enabled" value="false" />
      </Category>
    </Tab>
  </Mod>
</ModSettings>
XML
cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Queue DrainReady="false" NoSyncLoad="false" />
  <CompletionBudget Enabled="false" BudgetMilliseconds="2.0" />
  <Visual Level="0" AllowTestMode="false" />
  <Diagnostics Enabled="true" IntervalSeconds="1.0" />
</BloodMoonPerf>
XML
run_case perf-gears-override "[BMP] config: drain=True nosync=False budget=True budget_ms=3.5 visual=3 test=False lod_m=24 lod_n=3 diag=False interval=1 gears=True"
rm -rf "$TEST/userdata/Mods/00000-Gears" "$TEST/userdata/Gears"
fi

if [ "$TARGET" = "all" ] || [ "$TARGET" = "BloodMoonBags" ]; then
# --- BloodMoonBags (servidor y cliente) ---
BAGS_VERSION=$(sed -n 's/.*<Version value="\([^"]*\)".*/\1/p' "$ROOT/BloodMoonBags/ModInfo.xml" | head -n1)
[ -n "$BAGS_VERSION" ] || die "sin <Version> en BloodMoonBags/ModInfo.xml"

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
grep -Fq -- "[BMB] init version=$BAGS_VERSION " "$TEST/bags-on.log" || die "bags-on: no aparecio version=$BAGS_VERSION"
run_client bags-client "UIAtlas ItemIconAtlas: Pack took"

printf '%s\n' '<BloodMoonBags Radius="40"' > "$MODDIR/config.xml"
run_case bags-malformed "[BMB] config.xml ilegible" "[BMB] bolsas on"

mkdir -p "$TEST/userdata/Mods/00000-Gears" "$TEST/userdata/Mods/zzzCombatSandboxFLTR"
cat > "$TEST/userdata/Mods/00000-Gears/ModInfo.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<xml><Name value="Gears" /><DisplayName value="Gears" /><Version value="8.0.0" /><Description value="stub" /><Author value="test" /></xml>
XML
cat > "$TEST/userdata/Mods/zzzCombatSandboxFLTR/ModInfo.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<xml><Name value="Combat_Sandbox_FLTR" /><DisplayName value="FCS" /><Version value="3.4.0" /><Description value="stub" /><Author value="test" /></xml>
XML
cat > "$MODDIR/config.xml" <<'XML'
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonBags Radius="50" BloodMoonOnly="true" DespawnCorpsesOnBloodMoon="true" DisableIzyGloves="true" />
XML
mkdir -p "$TEST/userdata/Gears"
cat > "$TEST/userdata/Gears/ModSettings.xml" <<'XML'
<ModSettings>
  <Mod name="Combat_Sandbox_FLTR">
    <Tab name="WeaponPackSettings">
      <Category name="GlovesCategory">
        <Setting name="Enable_IZY_Gloves" value="On" />
      </Category>
    </Tab>
  </Mod>
</ModSettings>
XML
run_case bags-migrate-gloves "[BMB] migracion Gears: Combat_Sandbox_FLTR.Enable_IZY_Gloves=Off"
grep -Fq 'name="Enable_IZY_Gloves" value="Off"' "$TEST/userdata/Gears/ModSettings.xml" || die "ModSettings.xml no migrado"
[ -f "$TEST/userdata/Gears/.bmb_izy_gloves_migrated" ] || die "falta marcador de migracion"
run_case bags-migrate-idempotent "[BMB] bolsas on" "[BMB] migracion Gears:"
fi

rm -rf "$TEST"
echo "OK smoke-load"
