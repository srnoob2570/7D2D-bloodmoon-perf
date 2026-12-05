#!/usr/bin/env bash
set -euo pipefail

PUID="${PUID:-1000}"
PGID="${PGID:-1000}"
GAME_BIN="/opt/7d2d/7DaysToDie.x86_64"
CONFIG_FILE="${SERVER_CONFIG_FILE:-/data/serverconfig.xml}"
ADMIN_FILE="/data/Saves/serveradmin.xml"

if [ ! -x "$GAME_BIN" ]; then
  echo "ERROR: No se encontro $GAME_BIN. Revisa GAME_DIR en .env." >&2
  exit 1
fi

if ! getent group "$PGID" >/dev/null 2>&1; then
  groupadd -g "$PGID" steam >/dev/null 2>&1 || true
fi
if ! getent passwd "$PUID" >/dev/null 2>&1; then
  useradd -u "$PUID" -g "$PGID" -d /data -M -s /bin/bash steam >/dev/null 2>&1 || true
fi

mkdir -p /data/Saves /data/logs /data/Mods /data/.config/unity3d

if [ ! -f "$CONFIG_FILE" ] && [ "$CONFIG_FILE" = "/data/serverconfig.xml" ]; then
  cp /etc/7d2d/serverconfig.xml "$CONFIG_FILE"
fi

if [ ! -f "$ADMIN_FILE" ]; then
  cp /etc/7d2d/serveradmin.xml "$ADMIN_FILE"
fi

inject_admin() {
  local platform="$1"
  local raw_id="$2"
  local id
  id="$(printf '%s' "$raw_id" | tr -cd 'A-Za-z0-9_-')"
  [ -n "$id" ] || return 0

  if grep -q "userid=\"$id\"" "$ADMIN_FILE"; then
    return 0
  fi

  local entry="    <user platform=\"$platform\" userid=\"$id\" name=\"admin\" permission_level=\"0\" />"
  local tmp_file
  tmp_file="$(mktemp)"

  if grep -q '</users>' "$ADMIN_FILE"; then
    awk -v line="$entry" '/<\/users>/ { print line } { print }' "$ADMIN_FILE" > "$tmp_file"
  elif grep -q '<users[[:space:]]*/>' "$ADMIN_FILE"; then
    awk -v line="$entry" '{ if ($0 ~ /<users[[:space:]]*\/>/) { print "  <users>"; print line; print "  </users>" } else { print } }' "$ADMIN_FILE" > "$tmp_file"
  else
    rm -f "$tmp_file"
    echo "WARN: No se encontro <users> en $ADMIN_FILE; omitiendo inyeccion de $platform:$id" >&2
    return 0
  fi

  mv "$tmp_file" "$ADMIN_FILE"
  echo "INFO: Admin agregado en serveradmin.xml: platform=$platform userid=$id"
}

if [ -n "${ADMIN_STEAM_ID:-}" ]; then
  inject_admin "Steam" "$ADMIN_STEAM_ID"
fi

if [ -n "${ADMIN_EOS_ID:-}" ]; then
  inject_admin "EOS" "$ADMIN_EOS_ID"
fi

chown "$PUID:$PGID" /data /data/Saves /data/logs /data/Mods /data/.config /data/.config/unity3d
chown "$PUID:$PGID" "$ADMIN_FILE"
if [ -w "$CONFIG_FILE" ]; then
  chown "$PUID:$PGID" "$CONFIG_FILE"
fi

LOGFILE="/data/logs/output_log__$(date +%Y-%m-%d__%H-%M-%S).txt"
: > "$LOGFILE"
chown "$PUID:$PGID" "$LOGFILE"
ln -sfn "$(basename "$LOGFILE")" /data/logs/latest.log

ARGS=(
  -logfile "$LOGFILE"
  -quit
  -batchmode
  -nographics
  -dedicated
  "-configfile=$CONFIG_FILE"
  "-UserDataFolder=/data"
)

add_opt() {
  local key="$1"
  local val="$2"
  if [ -n "$val" ]; then
    ARGS+=("-${key}=${val}")
  fi
}

add_opt "ServerName" "${SERVER_NAME:-}"
add_opt "ServerPassword" "${SERVER_PASSWORD:-}"
add_opt "TelnetPassword" "${TELNET_PASSWORD:-}"
add_opt "GameWorld" "${GAME_WORLD:-}"
add_opt "GameName" "${GAME_NAME:-}"
add_opt "BloodMoonFrequency" "${BLOODMOON_FREQUENCY:-}"
add_opt "BloodMoonEnemyCount" "${BLOODMOON_ENEMY_COUNT:-}"
add_opt "ServerMaxPlayerCount" "${SERVER_MAX_PLAYERS:-}"

if [ -n "${EXTRA_ARGS:-}" ]; then
  # shellcheck disable=SC2206
  EXTRA_ARR=($EXTRA_ARGS)
  ARGS+=("${EXTRA_ARR[@]}")
fi

tail -n +1 -F "$LOGFILE" &
TAIL_PID=$!

SERVER_PID=""
cleanup() {
  trap - TERM INT
  if [ -n "$SERVER_PID" ] && kill -0 "$SERVER_PID" 2>/dev/null; then
    echo "INFO: Deteniendo servidor limpiamente via Telnet..."
    local tpass="${TELNET_PASSWORD:-}"
    if [ -z "$tpass" ] && [ -f "$CONFIG_FILE" ]; then
      tpass="$(sed -n 's/.*name="TelnetPassword"[^>]*value="\([^"]*\)".*/\1/p' "$CONFIG_FILE" | head -n1)"
    fi
    local tport="8081"
    if [ -f "$CONFIG_FILE" ]; then
      local parsed_port
      parsed_port="$(sed -n 's/.*name="TelnetPort"[^>]*value="\([^"]*\)".*/\1/p' "$CONFIG_FILE" | head -n1)"
      [ -n "$parsed_port" ] && tport="$parsed_port"
    fi
    if nc -z 127.0.0.1 "$tport" 2>/dev/null; then
      {
        sleep 0.5
        if [ -n "$tpass" ]; then
          printf '%s\r\n' "$tpass"
          sleep 0.5
        fi
        printf 'saveworld\r\n'
        sleep 1
        printf 'shutdown\r\n'
        sleep 0.5
      } | nc -w 4 127.0.0.1 "$tport" >/dev/null 2>&1 || true
    else
      kill -TERM "$SERVER_PID" 2>/dev/null || true
    fi
    for _ in $(seq 1 25); do
      kill -0 "$SERVER_PID" 2>/dev/null || break
      sleep 1
    done
    if kill -0 "$SERVER_PID" 2>/dev/null; then
      kill -KILL "$SERVER_PID" 2>/dev/null || true
    fi
    wait "$SERVER_PID" 2>/dev/null || true
  fi
  kill "$TAIL_PID" 2>/dev/null || true
}

trap cleanup TERM INT

cd /opt/7d2d
export LD_LIBRARY_PATH="/opt/7d2d${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export HOME="/data"

setpriv --reuid="$PUID" --regid="$PGID" --clear-groups \
  "$GAME_BIN" "${ARGS[@]}" &
SERVER_PID=$!

set +e
wait "$SERVER_PID"
EXIT_CODE=$?
set -e

sleep 0.5
kill "$TAIL_PID" 2>/dev/null || true
exit "$EXIT_CODE"
