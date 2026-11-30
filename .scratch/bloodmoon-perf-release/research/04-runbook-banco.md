# Runbook de banco y BM en Linux — V3.4.0 b10

**Ticket:** `.scratch/bloodmoon-perf-release/issues/04-runbook-banco.md`  
**Fecha:** 30-nov-2026  
**Alcance:** research. No implementa el mod ni ejecuta la campaña.  
**Evidencia:** `[C]` verificado en código, XML, log o ejecución; `[H]` inferencia que exige comprobación; `[E]` documentación externa.  
**Fuentes vivas:** `Assembly-CSharp.cs` de `/tmp/opencode/7dtd-src-cs/` (b10), instalación en `~/.local/share/Steam/steamapps/common/7 Days To Die`, logs en `~/.local/share/7DaysToDie/logs/`. Extractos de la prueba de humo en [`04-evidence/`](04-evidence/).

---

## 0. Resumen para decidir

1. **El dedicado y los comandos se pueden montar ya, aislados.** Verificado: mirror del juego con `Mods` vacío, `-UserDataFolder` en `/tmp`, `taskset` 4-11, telnet 8082, `SandboxCode`, `settime 120 21 55` → `BloodMoon SetDay: day 120`, `weather storm`, y cliente headless con login de Steam y los 26 mods. Extractos: `04-evidence/smoke-server.log`, `smoke-client.log`.
2. **El save del baseline no está en esta máquina.** La sesión del 29/11 fue en el servidor remoto `181.209.200.110:26900`, mundo **Zucoduza Valley**, partida **chocolatitos**, save de **524.299.764 B** (`RemoteWorldInfo.xml`). Local solo queda el cache del mapa (`SavesLocal/63B3.../World`, `main.ttw` de 264 B), no el save. El único **save de partida** en `Saves/` es `Saves/Navezgane/My Game`, que es **otro mundo, día 2**; los `main.ttw` >10 KB de `Data/Worlds/Pregen*` son cabeceras de mundo, no saves. Sin ese save no se puede reproducir la firma del baseline en el banco; hay que pedirlo al host o aceptar un baseline nuevo y re-medirlo.
3. **b10 no usa las claves viejas del protocolo como fuente de verdad.** La frecuencia, el cupo y la duración del día viven en `SandboxCode`. `BloodMoonEnemyCount=30` **no existe** como valor: el valor inmediato superior es 32 (la UI también ofrece 64), y el partido de 1 jugador lo recorta a 30 (`FastMin(30, 32)`). El código del banco es el del save con `BZE` → `BZH`. Verificado: el `SandboxCode` de `serverconfig.xml` **pisa** el `GameStat.SandboxCode` del save al arrancar.
4. **El cliente exige manos en el punto exacto:** Steam ya está logueado y el cliente headless arranca (`[Steamworks.NET] Login ok`, `[EOS] Login succeeded`), pero **no hay auto-join**. Entrar a `127.0.0.1:26910`, cargar la partida, colocarse en el POI fijo, abrir consola y ejecutar `pp` es GUI. El cliente headless queda en el menú principal; no sirve para medir.
5. **La firma registrada es una BM real de 8 jugadores, no un banco de 1 cliente.** En la ventana 23:33:11–00:17:13 del 29/11: 711 `loaded again sync`, 88 muestras con `Zom: 0`, 28 muestras con FPS ≤15 (mínimo 5,87), `Ent` hasta 282 (1.289 instancias), RSS 9,2 GB. El banco de 1 cliente tiene que reproducirla para valer como gate de P0/P3/P4; si no, solo vale para P5/estado estable y P0 se juzga en la BM real.

---

## 1. Hechos verificados y fuentes

| Hecho | Evidencia |
| --- | --- |
| Versión `V 3.4.0 (b10)`; binario Linux `7DaysToDie.x86_64`; datos en `7DaysToDie_Data/`; `startserver.sh` arranca `-batchmode -nographics -dedicated`. | `output_log_client__2026-11-29__21-23-00.txt:45`; `startserver.sh:32` [C] |
| El dedicado carga mods de `~/.local/share/7DaysToDie/Mods` y de `<juego>/Mods` (legacy); `TFP_Harmony` se mueve al índice 0 para `InitModCode`; un mod con el mismo nombre se ignora. | `Assembly-CSharp.cs:219536, 219552-219600`; log 29/11:113-198 [C] |
| Un mirror del juego (binario copiado, `7DaysToDie_Data`/`Data` en symlink, `Mods` vacío) corre el dedicado sin cargar los 2 mods del game-dir. | smoke: `[MODS] Start loading from .../bm-bank-04/game/.../Mods` + `Loading done`, sin `Loaded Mod` [C] |
| `-UserDataFolder` mueve `Saves` y `Mods` de usuario, **no** el `Mods` legacy del game-dir. | `GameIO.InitializeUserDataPaths` 578108; `ModsBasePath` 219536; smoke [C] |
| `SandboxCode` es `A` + grupos `XXY` (2 letras de opción + 1 letra de índice); el dedicado lo aplica al arrancar y **pisa** el `GameStat.SandboxCode` del save. | `SandboxOptionManager` 725669, 727437-727500; `StartAsServer` 521514; smoke server3 [C] |
| `BloodMoonFrequency=30` = opción 48, índice 13 (`BWN`); `BloodMoonEnemyCount=32` = opción 51, índice 7 (`BZH`); `DayNightLength=120` = opción 66, índice 7 (`COH`). | value sets 725877-725906, 726042-726046 [C] |
| El cupo activo de la party es `min(30, BloodMoonEnemyCount * miembros)`; con 1 jugador y 32 el efectivo es 30. | `AIDirectorBloodMoonParty.InitParty` 113418-113421; `cPartyEnemyMax=30` 112790 [C] |
| `settime 120 21 55` fija el día y `BloodMoon SetDay: day 120`; la BM empieza a las 22:00 con `DayLightLength=18` y dura hasta las 04:00. | `ConsoleCmdSetTime` 69837-69917; `CalcDuskDawnHours` 532529-532551; `IsBloodMoonTime` 532553-532573; smoke [C] |
| No hay comando `bloodmoon`/`bm`; `spawnscouts` (plural) existe y exige jugador o coordenadas; `se` sin argumentos lista clases y `se <playerId> <class> <count>` acepta 1-100; `0` es el jugador local (no probado en dedicado; usar el id del cliente). | grep de comandos; `ConsoleCmdAIDirectorSpawnScouts` 58285; `ConsoleCmdSpawnEntity` 70944-71058 [C] |
| `weather storm <horas> <bioma>` funciona en el dedicado sin jugador; `weather` muestra `storm WT ..., dur ...`. | `ConsoleCmdWeather` 73250-73420; smoke [C] |
| El cliente arranca headless con `-nographics -batchmode`, loguea Steam/EOS y carga los 26 mods desde un farm de symlinks; no hay auto-join por `-ConnectToServerIP`. | smoke `client-mods.log`; `XUiC_ServerBrowserDirectConnect.OnOpen` 398638 [C] |
| `pp` es solo cliente; `pp start 60` captura hasta `pp stop`; escribe `perf_raw_`, `perf_analysis_`, `perf_spikes_`, `perf_memory_`; **no** escribe `perf_aggregate.csv` fuera de una sesión de AutomationRunner (deshabilitada en este build). | `ConsoleCmdPerformanceProfiler` 66516; `PerformanceProfiler` 607895-608060; `BuildBasePath` 608339 [C] |
| El límite de FPS del cliente es `OptionsGfxLimitFpsInGame`; el log del 29/11 lo tiene en **60**, no en 0. | `Assembly-CSharp.cs:527866, 528285`; log 29/11:682 [C] |
| El servidor remoto `181.209.200.110:26900` seguía aceptando TCP el 30/11 07:17 COT; el save no está local. | `nc -zv`; `04-evidence/save-location.txt` [C] |
| El `Backup_7D2D_20261124_200326.zip` (6,2 GB) es un backup de `Mods/` del 24/11; no es un save ni contiene Zucoduza/chocolatitos. El zip del mapa es solo el mundo, no el save. | `unzip -l`; `RemoteWorldInfo.xml` [C] |

---

## 2. Topología, aislamiento y CPU

```text
[cliente Linux, 4 hilos 0-3]  -- 127.0.0.1:26910 -->  [dedicado vanilla, 8 hilos 4-11]
  26 mods + BloodMoonPerf                              sin mods
  pp + logs de cliente                                 log del servidor, BloodMoonParty
```

- **Aislamiento obligatorio:** el game-dir tiene `Mods/0_TFP_Harmony` y `Mods/NoAugerRecoil`; el dedicado los carga siempre. Para un dedicado vanilla de verdad se lanza desde un **mirror** con `7DaysToDie_Data` y `Data` en symlink y un `Mods` real vacío. No muevas ni borres los mods del usuario.
- **Datos y saves:** `-UserDataFolder=/tmp/opencode/bm-bank/<server-data>` (dedicado) y `<client-data>` (cliente). El cliente lee los 26 mods por symlinks desde `<client-data>/Mods`; así no se copian 6,8 GB ni se toca `~/.local/share/7DaysToDie/Mods`.
- **`prefs` de Unity:** `-UserDataFolder` **no** aísla el `prefs` de Unity (`~/.config/unity3d/The Fun Pimps/7 Days To Die/prefs`). Para no tocar la config del usuario, exporta `XDG_CONFIG_HOME` a `/tmp` antes de lanzar servidor y cliente. `[C]`
- **`taskset`:** servidor `4-11`, cliente `0-3`. El cliente se limita a 4 hilos para reproducir el cuello; el servidor usa el resto. No se fija Steam ni el launcher. Comprobar con `taskset -pc <pid>`.
- **Identificar PIDs:** `pgrep -af '7DaysToDie.x86_64'` puede mostrar cliente y servidor. Filtrar por `-configfile=` (servidor) o `-userdatafolder=`/`-logfile=` (cliente). No matar el proceso de otro usuario/sesión.
- **Un solo cliente:** antes de lanzar, comprobar que no hay otra instancia gráfica. En esta máquina había un cliente del usuario a las 07:11; no se tocó.

### 2.1 Receta del mirror

```bash
GAME="$HOME/.local/share/Steam/steamapps/common/7 Days To Die"
ROOT=/tmp/opencode/bm-bank
mkdir -p "$ROOT/server-game/Mods" "$ROOT/client-game/Mods" \
         "$ROOT/server-data" "$ROOT/client-data/Mods" "$ROOT/evidence"
cp "$GAME/7DaysToDie.x86_64" "$ROOT/server-game/"
cp "$GAME/7DaysToDie.x86_64" "$ROOT/client-game/"
for f in 7DaysToDie_Data Data UnityPlayer.so libstdc++.so.6 \
         steamclient.so steam_appid.txt platform.cfg; do
  ln -sfn "$GAME/$f" "$ROOT/server-game/$f"
  ln -sfn "$GAME/$f" "$ROOT/client-game/$f"
done
```

`startserver.sh` también se puede copiar al mirror; su `cd "$(dirname "$0")"` y su `-logfile` quedan dentro del mirror. La vía directa con `-logfile` es la que se documenta.

---

## 3. Servidor dedicado

### 3.1 Configuración mínima (b10)

Copiar `serverconfig.xml` de la instalación y cambiar solo esto:

| Propiedad | Valor banco | Nota |
| --- | --- | --- |
| `ServerName` | `BMP-Bank` | identificación |
| `ServerPort` | `26910` | 26900 es el estándar; 26910 evita chocar con el servidor real |
| `ServerVisibility` | `0` | no listar |
| `ServerMaxPlayerCount` | `1` | banco de 1 cliente |
| `ServerAllowCrossplay` | `false` | sin EOS crossplay |
| `EACEnabled` | `false` | el mod tiene `SkipWithAntiCheat=true`; con EAC se salta |
| `TelnetEnabled` | `true` | consola remota local |
| `TelnetPort` | `8082` | 8081 es el del servidor real |
| `TelnetPassword` | vacío | vacío = solo loopback; no exponer |
| `WebDashboardEnabled` | `false` | no hace falta |
| `UserDataFolder` | `/tmp/opencode/bm-bank/server-data` | saves y mods de usuario aislados |
| `GameWorld` | `Navezgane` o `Zucoduza Valley` | debe coincidir con el save |
| `GameName` | `My Game` o `chocolatitos` | debe coincidir con el save |
| `MaxSpawnedZombies` | `64` | default; el cupo de BM se controla aparte |
| `SandboxCode` | código del banco (§3.2) | **fuente de verdad** de BM/día |

No hace falta añadir `BloodMoonFrequency`, `BloodMoonRange`, `BloodMoonEnemyCount` ni `DayNightLength`: son `EnumGamePrefs` válidos y el parser los acepta, pero el componente de BM lee `SandboxOptionManager` y el `SandboxCode` es el que manda. Si se ponen ambos, verifica con `getsandboxoptions` y `getgamestat`; no asumas que la clave vieja ganó.

`GameDifficulty=1` tampoco está en el `serverconfig.xml` de b10: se pasa como `-difficulty=1` al arrancar (nuevo mundo) o se hereda del save. Verificar `getgamestat GameDifficulty`.

### 3.2 `SandboxCode`: el cupo de 30 no existe

El protocolo pide `BloodMoonEnemyCount=30`; la UI de b10 solo ofrece `{4,6,8,10,12,16,24,32,64}`. El código del banco es el del save del 29/11 con el grupo del cupo cambiado:

```text
Save 29/11: AAYBGHHAMJFZEGCFGDFANBBLEBVACVCBWNBZECACCCGCOHCXBDMKDBIDCIDDIDFIDGIDXJDNKFEDESPETG
Banco:      AAYBGHHAMJFZEGCFGDFANBBLEBVACVCBWNBZHCACCCGCOHCXBDMKDBIDCIDDIDFIDGIDXJDNKFEDESPETG
                                                              ^ BZE (12) -> BZH (32)
```

Decodificación de los grupos que importan:

| Opción | Índice | Grupo | Valor |
| --- | --- | --- | --- |
| 48 `BloodMoonFrequency` | 13 | `BWN` | 30 días |
| 49 `BloodMoonRange` | 0 (default) | omitido / `BXA` | 0 |
| 50 `BloodMoonWarning` | 1 (default) | omitido | morning (no crítico) |
| 51 `BloodMoonEnemyCount` | 7 | `BZH` | 32 (efectivo 30 con 1 jugador) |
| 66 `DayNightLength` | 7 | `COH` | 120 min |
| 52 `AirDropFrequency` | 2 | `CAC` | 1-3 días (no crítico; viene del save) |

Código mínimo verificado (todo lo demás a default): `ABWNBZHCOH`. Se probó con `setgamestat SandboxCode ABWNBZHCOH` y `getsandboxoptions` mostró 30/32/120. Para el banco se recomienda el código completo, porque conserva loot/XP/biomas del save; el mínimo solo sirve como diagnóstico.

**Verificado:** el `SandboxCode` de `serverconfig.xml` pisa el `GameStat.SandboxCode` guardado en el save. Se puso el save con `ABWNBZHCOH`, se reinició con el código completo y `getgamestat SandboxCode` devolvió el completo. No hace falta editar el save.

### 3.3 Arranque y comprobación

```bash
ROOT=/tmp/opencode/bm-bank
cd "$ROOT/server-game"
export LD_LIBRARY_PATH=.
export XDG_CONFIG_HOME="$ROOT/xdg-server"
setsid taskset -c 4-11 ./7DaysToDie.x86_64 \
  -logfile "$ROOT/evidence/server.log" \
  -batchmode -nographics -dedicated \
  -userdatafolder="$ROOT/server-data" \
  -configfile="$ROOT/serverconfig.xml" &
echo $! > "$ROOT/evidence/server.pid"
```

- El `-quit` del `startserver.sh` oficial no corta el dedicado: en la prueba con `-quit` el servidor siguió hasta el SIGTERM de `timeout` (30 s). No es un problema; el script es usable desde el mirror.
- El dedicado tarda ~30 s en `StartGame done`; telnet (8082) abre antes (~3 s), el puerto de juego (26910) después.
- Comprobación mínima:

```text
*** Connected with 7DTD server.
Server port: 26910
...
gettime                         -> Day 120, 21:54
getgamestat BloodMoonDay        -> 120
getgamestat BloodMoonEnemyCount -> 32
getgamestat DayNightLength      -> 120
getsandboxoptions               -> BMF 13/30, BMC 7/32, DNL 7/120
```

```bash
ss -ltnup | grep -E '26910|8082'
taskset -pc "$(cat "$ROOT/evidence/server.pid")"    # 4-11
grep -c '\[MODS\]     Loaded Mod:' "$ROOT/evidence/server.log"   # 0 en vanilla
```

Cliente telnet mínimo (sin password, solo loopback):

```bash
python3 - <<'PY'
import socket, time
s = socket.create_connection(("127.0.0.1", 8082), 5)
s.settimeout(1)
for cmd in ["gettime", "getgamestat BloodMoonDay", "getsandboxoptions"]:
    s.sendall((cmd + "\r\n").encode())
    time.sleep(0.5)
    try:
        print(s.recv(65536).decode(errors="replace"))
    except TimeoutError:
        pass
PY
```

- Puertos: `ServerPort/udp` + `ServerPort+1/udp` (Steam) + `ServerPort+2/udp` (LiteNetLib) + `ServerPort/tcp` (query). Con 26900 son 26900-26902; con el banco, 26910-26912. En localhost no hay que abrir nada; para la BM real, abrir 26900-26903 UDP y 26900 TCP. Telnet 8081/8082 solo loopback si no hay password.
- **El bind no es loopback:** en la prueba, 26910 quedó en `0.0.0.0` TCP+UDP; `-ip=127.0.0.1` **no** lo cambió. `ServerVisibility=0` evita el listado, no el acceso por LAN. Para el banco, no reenvíes 26910 y usa firewall/namespace si la LAN no es confiable. El telnet sí quedó en `127.0.0.1:8082`.
- Parada: `kill -TERM "$(cat "$ROOT/evidence/server.pid")"`; esperar a que guarde y salga. No matar durante el guardado.

---

## 4. Save: baseline, copia y restauración

### 4.1 Dónde vive

```text
~/.local/share/7DaysToDie/Saves/<World>/<GameName>/     # save de partida (main.ttw, Region/, Player/, ConfigsDump/)
~/.local/share/7DaysToDie/SavesLocal/<guid>/World/      # cache de un mundo descargado (mapa, no save)
```

- El save que pide el protocolo es `Saves/Zucoduza Valley/chocolatitos` (mundo Zucoduza, partida chocolatitos), **no** `Saves/Navezgane/My Game`.
- El 29/11 el cliente se conectó a `181.209.200.110:26900`; `RemoteWorldInfo.xml` dice `gameName="chocolatitos" worldName="Zucoduza Valley" saveSize="524299764"`. El cache local `SavesLocal/63B3.../` contiene el mundo y cache de regiones del cliente (`World/`, `main.ttw` de 264 B, `Player/`), **no** el save del servidor.
- **No hay copia local del save del baseline.** El único save de partida en `Saves/` es `Saves/Navezgane/My Game/main.ttw` (87.920 B, 29/11 20:26), un mundo Navezgane distinto, día 2; los `main.ttw` >10 KB de `Data/Worlds/Pregen*` son cabeceras de mundo. El backup `Backup_7D2D_20261124_200326.zip` es un backup de `Mods/` del 24/11, no un save. Sin el save del host no se reproduce la firma; hay que pedirlo al dueño del servidor o declarar un baseline nuevo.
- El mapa se puede extraer de `~/Descargas/Mapa-Zucoduza-Valley.zip` (solo mundo). Para el dedicado, el `GameWorld=Zucoduza Valley` debe resolverse; el cache está en `SavesLocal/<guid>/World`, que el dedicado puede no ver si no conoce el GUID. El preflight debe confirmar en el log `World.Load: Zucoduza Valley World (src: LocalSave, DeviceLocal)`; si no, copiar el `World/` a un `Data/Worlds/Zucoduza Valley/` de una **copia** del game-dir (no escribas a través del symlink `Data` del mirror) o al `Data/Worlds` de la instalación con permiso, y registrarlo. `[H]` hasta probarlo con el save.

### 4.2 Copia y restauración

```bash
SNAP="$ROOT/snapshots/baseline"          # copia congelada
DEST="$ROOT/server-data/Saves/Zucoduza Valley/chocolatitos"
rm -rf "$DEST"
cp -a "$SNAP" "$DEST"
sha256sum "$DEST/main.ttw"               # comparar con el snapshot
```

- Parar el servidor antes de copiar/restaurar. `rsync -a --delete "$SNAP/" "$DEST/"` es más seguro si el destino ya existe.
- Restaurar **antes de cada pasada**; el servidor escribe al salir, así que el hash post-pasada no coincide con el snapshot. El hash del snapshot es el que se congela.
- Verificar después de arrancar: `gettime` (día 120), `getgamestat BloodMoonDay` (120), `getgamestat BloodMoonEnemyCount` (32 banco / 12 real), `getsandboxoptions`.
- **Trampa comprobada:** el servidor carga el save que coincide con `GameWorld`/`GameName`; si esos nombres apuntan a otro mundo, mide otro mundo. En la prueba, `Navezgane/My Game` era un save distinto y el día era 2, no 120; no se midió. Si `gettime` no da 120, para y corrige la ruta; no sigas.

### 4.3 Día 120

- Si el save ya está en día 120/BM day 120, no hace falta `settime`.
- Si hay que saltar: `settime 120 21 55` por telnet. Verificado: `BloodMoon SetDay: day 120`, `gettime` Day 120 21:54. El `CalcNextDay(isSeek)` reajusta el BM day al día actual.
- Si no hay save del baseline: crear un mundo nuevo con el mismo `SandboxCode`, `settime 120 21 55`, y **etiquetarlo `baseline-nuevo`**. No es el baseline del 29/11: el POI, nivel, gamestage y estado del mundo no coinciden. Hay que re-medir la firma del control y no comparar contra la firma registrada.

---

## 5. Cliente

### 5.1 Lanzamiento

La sesión del 29/11 usó el binario directo, no Proton:

```text
./7DaysToDie.x86_64 -force-glcore -disablenativeinput -nogs -noeac \
  -logfile ~/.local/share/7DaysToDie/logs/output_log_client__...txt
```

Lanzamiento aislado desde el mirror (cliente-data con el farm de mods):

```bash
cd "$ROOT/client-game"
export LD_LIBRARY_PATH=.
export XDG_CONFIG_HOME="$ROOT/xdg-client"
setsid taskset -c 0-3 env DISPLAY=:0 WAYLAND_DISPLAY=wayland-0 XDG_CONFIG_HOME="$XDG_CONFIG_HOME" \
  ./7DaysToDie.x86_64 -force-glcore -disablenativeinput -nogs -noeac \
  -userdatafolder="$ROOT/client-data" \
  -logfile "$ROOT/evidence/client.log" &
echo $! > "$ROOT/evidence/client.pid"
```

- `-force-glcore` fuerza OpenGL/XWayland; con `DISPLAY=:0` y `WAYLAND_DISPLAY=wayland-0` es la ruta verificada (Mesa 26.0.8, RX 6600). Sin `-force-glcore` puede intentar Wayland nativo; no está probado en esta sesión.
- `-noeac` es obligatorio: `BloodMoonPerf` tiene `SkipWithAntiCheat=true`; con EAC el mod se salta. El dedicado debe tener `EACEnabled=false`. No lances `7DaysToDie_EAC`.
- Steam debe estar corriendo y logueado; el binario usa `steamclient.so` + `steam_appid.txt`. Verificado en headless: `[Steamworks.NET] Login ok`, `[EOS] Login succeeded`. Si Steam pide contraseña/2FA, es manos.
- Si se lanza desde Steam, elegir "Play without EAC" y luego aplicar `taskset -pc 0-3 <pid>` al proceso del juego (Steam no hereda la afinidad). Si se lanza directo, `taskset -c 0-3` en el comando.
- `LD_LIBRARY_PATH=.` desde el game-dir/mirror; el cliente del 29/11 corrió con el runtime de Steam. Si el binario directo falla por librerías, lanzar desde Steam o usar el runtime.

### 5.2 Mods: 26 + BloodMoonPerf

Rutas y orden:

- `~/.local/share/7DaysToDie/Mods`: 25 carpetas (incluye `0_TFP_Harmony` y el symlink `SilentTasks`).
- En la **instalación real**, `<juego>/Mods` tiene `0_TFP_Harmony` (duplicado, se ignora) y `NoAugerRecoil`; el `NoAugerRecoil` es el mod 26. En el **mirror** el `<juego>/Mods` se deja vacío para que el cliente no cargue duplicados; el `NoAugerRecoil` se enlaza desde el game-dir real al `client-data/Mods`.
- `ModManager.loadModsFromFolder` ordena los nombres de carpeta con `Array.Sort`; después mueve `TFP_Harmony` al índice 0 para `InitModCode`. El `Loaded Mod` del log sale en orden de carpeta; la inicialización de código empieza por TFP_Harmony.
- `BloodMoonPerf` se instala en `<client-data>/Mods/BloodMoonPerf/` (DLL + `ModInfo.xml` en la raíz; `config.xml` en la raíz, no en `Config/`). Su carpeta `B...` carga después de `BdubsVehicles` y antes de `IGP_Classic`; si el orden de parches importa, renombrar con prefijo `zzz_` y registrarlo. El dedicado **no** lo lleva (vanilla).

Farm de symlinks verificado (26 mods cargados, sin copiar 6,8 GB):

```bash
for d in "$HOME/.local/share/7DaysToDie/Mods"/*; do
  ln -sfn "$(readlink -f "$d")" "$ROOT/client-data/Mods/$(basename "$d")"
done
ln -sfn "$GAME/Mods/NoAugerRecoil" "$ROOT/client-data/Mods/NoAugerRecoil"
ln -sfn "$BLOODMOONPERF_DIR" "$ROOT/client-data/Mods/BloodMoonPerf"
```

Verificación: `grep -c '\[MODS\]     Loaded Mod:' client.log` = 26 sin `BloodMoonPerf`, 27 con él; el servidor debe tener 0 `Loaded Mod`. Si se lanza desde la instalación real (no el mirror), `grep 'Mod with same name'` muestra el `TFP_Harmony` del game-dir ignorado; en el mirror no hay duplicado.

Lista/orden del log del 29/11 (26 mods, nombres y versiones del Apéndice A del protocolo):

```text
PaintUnlocked 1.5.2, TFP_Harmony 1.1.0.4, Gears 8.0.0, Izayo_WeaponFixes 3.4.0.110,
Alter_Soundoverride 1.1.0.4, Quartz 10.0.0, avos_palette 1.0.0, Bdubs_Vehicles 3.3.0.1,
IGP_Classic 3.4.0.601, IGP_Resources 3.0.6.0.0, kfearWorkstationAutoOff 1.1.0,
MPLogue_Prefabs_7D2D_V3_1_1 3.1.1, RFS_..._NoConsoleOnError 0.2.4, NWG_BaseElevator 1.5,
OcbCustomTextures 0.8.1.10502, QoL 1.0.0, SilentTasks 1.0.0, steel_and_stone 1.0.0,
steel_and_stone2 1.0.0, steel_and_stone3 1.0.0, Telrics_Decorations_Pack_V3 3.0.0.0,
WraithsBackpacks 3.3.0, CK_Textures_N_Paints 1.0.0, ZZZ_BEPoolLogger 1.4,
Combat_Sandbox_FLTR 3.4.0.300, NoAugerRecoil 1.1.0
```

**Riesgo de compatibilidad:** el dedicado es vanilla y el cliente lleva 26 mods, varios con XML de bloques/ítems (IGP, steel_and_stone, Telrics, etc.). El protocolo acepta que los mods que dependen del XML del servidor no se ejerciten en su forma real, pero el cliente puede fallar al recibir chunks con IDs que no conoce. El preflight debe incluir un join real y revisar el log por excepciones/`block mapping`; si el join falla, el banco con dedicado vanilla no es válido y hay que documentar la desviación (servidor con los mismos mods) o replantear el banco.

### 5.3 Entrar y medir

1. Menú principal → "Join Game" → "Connect to IP" → `127.0.0.1` / `26910` (o el servidor real). `-ConnectToServerIP=127.0.0.1 -ConnectToServerPort=26910` solo pre-rellena el diálogo; **no** auto-conecta. El clic final es manual.
2. Esperar spawn; colocarse en el POI/posición fijos. Se puede fijar desde el servidor con `teleportplayer <nombre> <x> <y> <z> [view]`; anotar coordenadas. No usar `teleport` desde telnet (es solo cliente).
3. Consola del cliente (F1): `pp start 60`; `pp stop`. `pp` es solo cliente y no acepta duración: captura hasta `pp stop`.
4. Ruta de loot/daño de bloques igual en todas las pasadas; si hay que forzar, `se <playerId> <class> <count>` (máx. 100) y anotar cada comando. La pasada forzada deja de ser "BM real".
5. `pp stop`; el log del cliente imprime `Saved performance output to <ruta>`; copiar esa carpeta a la pasada. Archivos: `perf_raw_.csv`, `perf_analysis_.csv`, `perf_spikes_.csv`, `perf_memory_.csv`. **No** hay `perf_aggregate.csv` en captura manual; usar `perf_analysis_.csv` como contraste de toda la captura y el raw para la ventana.

   Esquema del raw (cabecera exacta de b10):

   ```text
   Frame,FrameTime(ms),SystemTextureMem,SystemTextureMemDelta,TexStreamCurrent(MB),TexStreamTarget(MB),TexStreamDesired(MB),TexStreamBudget(MB),GCHeap(MB),RSS(MB),Chunks,DisplayedCGOs,Enemies,Entities,EntityInstances,Items,TimeSinceLevelLoad(min)
   ```

   `perf_analysis_.csv` es `Metric,Value`; incluye `AverageFPS`, `1%Low(ms)`, `0.1%Low(ms)`, `MaxFrameTime(ms)`, `SpikeEventCount`, `GcAttributedSpikeCount`, `NonGcAttributedSpikeCount`, `TargetFramerate`, `TotalFramesCaptured`, `CaptureDuration(s)`. Los `*Low(ms)` están en milisegundos, no en FPS.

6. Ajustes congelados: `OptionsGfxLimitFpsInGame=0` (protocolo) o 60 (baseline registrado); no mezclar. Verificar con `getgamepref OptionsGfxLimitFpsInGame` en la consola del cliente. El log del 29/11 tiene 60; si se compara contra él, usar 60 en todas las pasadas o re-capturar el control con 0. **No hay `config.xml` de cliente en b10**: los ajustes del juego viven en `GamePrefs`/`prefs`; el `config.xml` del protocolo es el del mod `BloodMoonPerf`, en la raíz del mod.
7. `Diagnostics=true` del mod: el CSV y su ruta los fija el contrato 05; el runbook exige que `[BMPERF]` imprima la ruta efectiva y que el CSV exista antes de cerrar la pasada. Sin CSV del mod, la pasada no vale para P0.

### 5.4 Cliente headless: qué se probó y qué no

Probado: `-nographics -batchmode` arranca, Steam/EOS loguean, carga los 26 mods desde el farm y llega al menú principal. **No** hay auto-join: el cliente se queda en el menú; no hay jugador, no hay `pp` útil. Por eso el smoke no forzó una BM con zombis. Para el banco hace falta el cliente gráfico y el clic de conexión; es el bloqueo manual exacto.

---

## 6. Forzar la BM y el cupo

| Comando | Dónde | Efecto / límite |
| --- | --- | --- |
| `settime 120 21 55` | servidor (telnet/consola) | Fija día/hora; `BloodMoon SetDay: day 120`; la BM empieza a las 22:00. Es el disparador real. |
| `gettime` | servidor | `Day 120, 21:54`. |
| `getgamestat BloodMoonDay` | servidor | 120. |
| `getgamestat BloodMoonEnemyCount` | servidor | 32 banco / 12 real. |
| `getsandboxoptions` | servidor | Lista el código y los valores efectivos (BMF/BMC/DNL). |
| `weather storm 1 pine_forest` | servidor | Programa tormenta (`storm WT ..., dur 1000`); **no** es una BM. |
| `spawnscouts` | servidor | Necesita jugador o `<x> <y> <z>`; desde telnet sin args falla. Es exploradores, no BM. |
| `se` | servidor | Sin args lista jugadores y clases. `se <playerId> <class> <count>`; 1-100. |
| `se 0 ...` | servidor | `0` = jugador local (no probado en dedicado); usar el id listado por `se`. |
| `teleportplayer <nombre> <x> <y> <z> [view]` | servidor | Posición fija del cliente. |
| `pp start 60` / `pp stop` | cliente | Captura de rendimiento; no es comando de servidor. |
| `bloodmoon` / `bm` | — | **No existe** en b10. |

- La BM no se puede iniciar "a mano" con un comando; se programa con el día (`BloodMoonDay`) y la hora. `settime 120 21 55` sirve si el save tiene frecuencia 30/rango 0; si no, el BM day calculado será otro.
- `DayLightLength=18` → dusk 22:00, dawn 04:00; con `DayNightLength=120`, la BM dura ~30 min reales. La ventana del protocolo es primera/última línea `BloodMoonParty` del servidor; fallback, primer/último `force spawning pending entity` del cliente.
- Sin jugador no hay `BloodMoonParty`: el componente crea partidos por jugador. En el smoke no se pudo forzar la BM con zombis; `spawnscouts` desde telnet falla (probado) y `se 0` no se probó, pero el código lo resuelve contra `GetPrimaryPlayer`, que en dedicado no es el cliente: usa el id listado por `se`. El bloqueo es el cliente GUI, no el dedicado.

---

## 7. Firma del baseline y validez del banco

### 7.1 Lo registrado el 29/11 (BM real, 8 jugadores)

| Métrica | Valor | Fuente |
| --- | --- | --- |
| Servidor | `181.209.200.110:26900`; mundo Zucoduza Valley; partida chocolatitos | log 29/11:502, 1137; `RemoteWorldInfo.xml` |
| Jugadores | 8 al inicio de la BM, 7 al final | `Ply: 8` → `Ply: 7` en las muestras |
| Ventana proxy | `23:33:11` → `00:17:13` (44 min 2 s) | líneas 4538/6582 |
| Sync loads | **711** `loaded again sync` en la ventana | conteo sobre el log |
| `Zom` | **0** en las 88 muestras de 30 s | muestras `Zom: 0` |
| FPS | 28/88 muestras ≤15; mínimo 5,87 | muestras |
| Entidades | `Ent` hasta 282; instancias 1.289; RSS 9,2 GB | muestras |
| Firma | `Zom: 0` + FPS ≤15, o ≥300 sync loads | protocolo §3.3 |

### 7.2 Cómo comprobarla en el control

- En el CSV del mod: columna/contador `Zom` y sync loads de la ventana; en el log del cliente: muestras `Time: ... FPS: ... Zom: ... Ent: ...` cada 30 s.
- En el log del servidor: primera y última línea `BloodMoonParty`; descartar los 2 primeros minutos.
- En el log del cliente: `grep -c 'loaded again sync'` dentro de la ventana; el número es un **mínimo** (Addressables no loguea).
- Si el control no muestra `Zom: 0` + FPS ≤15 **o** ≥300 sync loads, el banco no vale para P0/P3/P4; solo para P5/estado estable. No se fuerza la firma con spawns de admin: eso convierte la pasada en "forzada" y no es la BM real.
- La firma registrada es de una BM real de 8 jugadores. Un banco de 1 cliente + 30 zombis puede no reproducirla; el protocolo exige comprobarlo una vez por configuración. Si no se reproduce, P0 se juzga en la BM real (§3.3), no en el banco.

---

## 8. Evidencia, archivo y análisis

### 8.1 Estructura

```text
mediciones/<fecha>/
  README.md
  control/run_01/
    config.xml                 # config del mod, tal cual
    serverconfig.xml           # copia congelada
    perf_raw_.csv
    perf_analysis_.csv
    perf_spikes_.csv
    perf_memory_.csv
    client.log
    server.log
    medicion.md
    hashes.txt
  control/run_02/ ...
  candidato/run_01/ ...
```

- `perf_aggregate.csv` **no se produce** en captura manual; no lo exijas. `perf_analysis_.csv` cubre toda la captura y sirve de contraste; el raw filtrado por la ventana es la fuente.
- No editar CSV/logs; copiarlos tal cual. Renombrar la carpeta de la pasada, no el contenido.
- `hashes.txt`: `sha256sum` del DLL, `config.xml`, `serverconfig.xml`, `main.ttw` del snapshot, y un hash de la lista de mods (`find ... -name ModInfo.xml -print0 | sort -z | xargs -0 sha256sum`). Guardar también `git rev-parse HEAD` y la versión del juego.
- `medicion.md` mínimo:

```text
fecha / brazo (A/B ciego) / build (git sha + sha256 DLL)
flags: P0 P3 P4 P5 Diagnostics / versión del mod
save: snapshot / sha256 main.ttw / día / BM day / jugadores
servidor: vanilla b10 / puerto / EAC / tick / mods (0)
cliente: nombre / CPU / GPU / RAM / resolución / OptionsGfxLimitFpsInGame
mods: 26+1 / hash de la lista / orden
T_load / T_pp_start / T_bm_start / T_bm_end / T_pp_stop / TimeSinceLevelLoad
comandos de spawn/loot/storm / coordenadas / incidencias
```

### 8.2 Análisis

1. Filtrar `perf_raw_.csv` por `TimeSinceLevelLoad(min)` entre los hitos de la BM; descartar 2 min.
2. Calcular 1% low / 0,1% low (media de los más lentos, ms), p99, máximo, media. Fórmula del protocolo §7.
3. Contrastar con `perf_analysis_.csv`; si difiere >10%, documentar y usar el raw en todas las ramas.
4. Comparar candidato vs control: mediana de 3 pasadas; dispersión >20% → más pasadas o no concluyente.
5. A ciegas: renombrar A/B antes de calcular, descubrir el orden después.
6. Registrar en `medicion.md` y en la tabla de release; no editar el CSV.

---

## 9. Runbook de 3 pasadas por brazo

### 9.1 Preflight (T-2 días)

- [ ] Obtener el save del host (`chocolatitos`, 524 MB) o declarar baseline nuevo. Sin esto, el banco no reproduce la firma; no empieces la campaña.
- [ ] Verificar que el mapa Zucoduza se resuelve en el dedicado (`World.Load: ... src: LocalSave`); si no, copiarlo a una copia del game-dir (no escribas a través del symlink `Data`) y registrarlo.
- [ ] Construir/instalar `BloodMoonPerf` en `<client-data>/Mods/BloodMoonPerf`; `ModInfo.xml` V2, `SkipWithAntiCheat=true`; `config.xml` en la raíz.
- [ ] Farm de 26 + 1; contar 27 `Loaded Mod:` y 0 en el servidor.
- [ ] Join real del cliente a `127.0.0.1:26910`; revisar excepciones/IDs de bloques; si falla, banco inválido.
- [ ] Prueba de `pp start 60`/`pp stop` y localizar la carpeta de captura; verificar el header del raw.
- [ ] Control de `Diagnostics` on/off: ≤2% de deriva en 1% low; si no, corregir antes de medir.
- [ ] Congelar `OptionsGfxLimitFpsInGame` (0 o 60, no mezclar), resolución y ajustes; hashes.

### 9.2 Pasada (repetir 3 veces por brazo, alternando)

| Paso | Acción | Manual/script |
| --- | --- | --- |
| 1 | Parar servidor; restaurar snapshot; `sha256sum main.ttw` | script |
| 2 | Arrancar dedicado con `taskset 4-11`; esperar `StartGame done`; telnet | script |
| 3 | Verificar día 120, BM day 120, BMC 32, BMF 30, DNL 120; `getsandboxoptions` | script |
| 4 | Arrancar cliente con `taskset 0-3`, `-force-glcore -noeac`, userdata aislado | script + manos (Steam/GUI) |
| 5 | Entrar a `127.0.0.1:26910`, cargar, POI/posición fijos; anotar coordenadas | manos |
| 6 | Calentar 2 min; `pp start 60`; anotar `T_pp_start` y `TimeSinceLevelLoad` | manos |
| 7 | `settime 120 21 55`; a las 22:00 empieza la BM; ruta de loot/daño; si hace falta, `se <playerId> <class> <count>` | manos + servidor |
| 8 | Capturar 10 min desde el inicio o hasta cola 60 s a cero; `pp stop`; copiar CSVs/logs/config | manos + script |
| 9 | Parar cliente/servidor; copiar logs; restaurar snapshot; `medicion.md`; hashes | script |
| 10 | Alternar brazo; sortear orden; repetir hasta 3 por brazo | — |

### 9.3 BM real (6-dic, gate de release)

- 7-8 jugadores, misma copia del save, mismos 26 mods, solo el cliente medido captura `pp`; servidor `BloodMoonEnemyCount=12` por jugador, BMF 30, DNL 120, dificultad 1; **sin** `taskset`.
- `pp start 60` a las 21:55; `pp stop` 5 min después del último spawn; ventana `BloodMoonParty`; 3 pasadas alternando y restaurando el save.
- Registrar jugadores, party, gamestage, muertes, desconexiones, ping, carga del servidor, excepciones.
- Si no se pueden reunir 7-8 jugadores o el host no restaura el save, la release no se aprueba: el banco solo no basta para P0.

### 9.4 Manual vs scriptable

| Bloque | Scriptable | Manual |
| --- | --- | --- |
| Mirror, symlinks, config, hashes | sí | — |
| Arrancar servidor, telnet, settime, verificar stats | sí | — |
| Restaurar save, copiar logs/CSVs | sí | — |
| Login Steam, join, POI/posición, ruta de loot | no | sí |
| `pp start/stop` | no (consola del cliente) | sí |
| BM real 7-8 jugadores / host | no | sí |

---

## 10. Riesgos y bloqueos (ordenados)

1. **Save del baseline ausente (bloqueante).** El 29/11 fue en `181.209.200.110:26900`, mundo Zucoduza/chocolatitos, save 524 MB; local solo el mapa. Sin el save no hay firma; pedirlo al host o aceptar baseline nuevo y re-medir.
2. **El servidor real no es tuyo.** El gate de 7-8 jugadores, el restore del save y los logs del servidor dependen del dueño. El banco local no lo sustituye.
3. **26 mods de cliente contra dedicado vanilla.** IDs de bloques/ítems y XML pueden fallar al join. Preflight obligatorio; si falla, documentar la desviación (servidor con los mismos mods) o replantear.
4. **Cupo 30 vs 32.** 30 no existe; usar 32 (`BZH`) y verificar el efectivo 30 (`FastMin`). El `SandboxCode` del serverconfig pisa el del save; no editar el save.
5. **EAC.** Con EAC, `BloodMoonPerf` se salta (`SkipWithAntiCheat`); cliente `-noeac`, servidor `EACEnabled=false`.
6. **Wayland/Steam.** `-force-glcore` es la ruta probada; el login de Steam es automático si la sesión está viva, pero el join es GUI. Un cliente headless no sirve.
7. **Afinidad/PIDs.** `pgrep` puede confundir cliente y servidor; filtrar por `-configfile`/`-userdatafolder`; `taskset -pc` debe dar 4-11/0-3.
8. **`pp` sin aggregate.** La captura manual no produce `perf_aggregate.csv`; usar `perf_analysis_.csv` como contraste y el raw para la ventana. La ruta de captura está bajo `<game>/7DaysToDie/PerformanceCaptures/`.
9. **Escrituras en el game-dir.** El juego escribe logs/capturas en el game-dir; el mirror lo evita. El `-UserDataFolder` no evita el `Mods` legacy.
10. **Save equivocado.** `Navezgane/My Game` es día 2, no el baseline; si `gettime` no da 120, parar. Restaurar con el servidor parado.
11. **`OptionsGfxLimitFpsInGame`.** El baseline se capturó con 60, el protocolo pide 0; no mezclar. Elegir uno y usarlo en todas las pasadas.
12. **Puertos expuestos.** El 26910 se bindea en `0.0.0.0` TCP+UDP aunque `-ip=127.0.0.1`; no reenvíes el puerto y usa firewall/namespace. Telnet sin password queda en loopback; no abrir 8081/8082 a Internet. El 8081 del servidor real no se toca.
13. **Clientes concurrentes.** Un segundo cliente compite por GPU/CPU y ensucia el `pp`; comprobar `pgrep` y cerrar el que no sea el medido.
14. **Versión/deriva.** Cualquier cambio de DLL, mods, config o save reinicia la campaña; hashes y `git rev-parse HEAD` en cada pasada.

---

## Apéndice A — Referencias de código

| Tema | `Assembly-CSharp.cs` |
| --- | --- |
| `ModManager` paths/orden/duplicados | 219536, 219552-219600 |
| `SandboxCode` formato/versión | 725669, 727437-727500 |
| Value sets BMF/BMC/DNL | 725877-725906, 726042-726046 |
| `UpdateInGameValuesWithSandboxOptions` | 726955 |
| `AIDirectorBloodMoonParty.InitParty` / cupo 30 | 113418-113421, 112790 |
| `CalcDuskDawnHours` / `IsBloodMoonTime` | 532529-532573 |
| `settime` / `gettime` | 69837-69917, 62293-62315 |
| `spawnscouts` / `se` / `weather` / `teleportplayer` | 58285, 70944-71058, 73250-73420, 71877-71900 |
| `setgamestat` / `getsandboxoptions` | 69683, 62195 |
| `pp` / capturas / aggregate | 66516, 607895-608060, 608339 |
| `GameIO` user data / saves / scratch | 578108, 578204-578240, 578623 |
| `GameStartupHelper` flags genéricos | 530350-530430 |
| `OptionsGfxLimitFpsInGame` / `GameDifficulty` | 527866, 528285, 525778 |

## Apéndice B — Evidencia de la prueba

- [`04-evidence/smoke-server.log`](04-evidence/smoke-server.log): arranque del dedicado en mirror, sin mods, `taskset 4-11`, telnet, `SandboxCode`, `settime`, `weather`, `spawnscouts`.
- [`04-evidence/smoke-client.log`](04-evidence/smoke-client.log): cliente headless, Steam/EOS, 26 mods desde symlinks.
- [`04-evidence/save-location.txt`](04-evidence/save-location.txt): servidor remoto, `RemoteWorldInfo.xml`, cache del mapa, ausencia del save.
- [`04-evidence/sandbox-code.txt`](04-evidence/sandbox-code.txt): código completo, código mínimo y decodificación.

**No verificado en esta sesión:** BM con zombis (sin jugador), join del cliente gráfico, carga del save de Zucoduza, `pp` real, CSV de `Diagnostics` (mod no implementado), y las 3 pasadas de 7-8 jugadores. Son los bloqueos manuales/de campaña, no fallos del dedicado.
