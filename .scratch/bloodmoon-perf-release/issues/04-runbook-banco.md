# Research: runbook de banco y BM en Linux

Type: research
Status: resolved
Blocked by: —

## Question

¿Cuál es el runbook reproducible para montar el banco de la Luna de Sangre en esta máquina Linux, medir con `pp` y recoger evidencia, y qué partes exigen manos?

Cubrir:

- Lanzar dedicado: `startserver.sh`, `serverconfig.xml`, EAC off, puertos, ruta de datos, logs; cómo confirmar que está arriba.
- Lanzar cliente: binario Linux vs Steam/Proton, `DISPLAY`/Wayland, cargar save, conectar a localhost; cómo automatizar lo que se pueda.
- Instalar los 26 mods + `BloodMoonPerf`; rutas de `Mods` de cliente y servidor; orden; cómo verificar que cargan.
- Forzar BM y cupo: comandos de consola exactos (`pp start 60`, `pp stop`, `settime`, `spawnscout`, `bloodmoon`?), `BloodMoonEnemyCount=30`, tormenta; si no se puede verificar, decirlo.
- Crear save día 120; backup/restore; verificar la firma del baseline (`Zom: 0`, FPS ≤15, ≥300 sync loads) y qué hacer si no aparece.
- `taskset`: cliente 0-3, servidor 4-11; cómo identificar PIDs; comprobar afinidad.
- Evidencia: ruta de CSV de `pp`, logs, esquema, nombres por pasada/brazo; cómo archivar.
- Runbook de 3 pasadas por brazo, con pasos manuales vs scriptables.
- Riesgos: versión b10, EAC, saves, mods, Wayland.

## Deliverable

`research/04-runbook-banco.md` con comandos y checklists; sin ejecutar la campaña completa. Si se puede lanzar el dedicado y forzar una BM de humo, adjuntar la evidencia; si no, documentar el bloqueo exacto.

## Answer

Resuelto el 30-nov-2026. Entregable: [research/04-runbook-banco.md](../research/04-runbook-banco.md), con evidencia en [research/04-evidence/](../research/04-evidence/).

Verificado en esta máquina:

- El dedicado arranca aislado desde un mirror con `Mods` real vacío, `-UserDataFolder` en `/tmp`, `taskset 4-11`, telnet 8082 y juego en 26910 TCP+UDP; no carga los mods del game-dir.
- `SandboxCode` es la fuente de verdad: `BloodMoonFrequency=30` (`BWN`), `DayNightLength=120` (`COH`) y `BloodMoonEnemyCount=32` (`BZH`); el cupo 30 **no existe** y el partido de 1 jugador lo recorta a 30. El `SandboxCode` del `serverconfig.xml` pisa el del save.
- `settime 120 21 55` fija día 120 y dispara `BloodMoon SetDay: day 120`; la BM empieza a las 22:00 con `DayLightLength=18`. `weather storm 1 pine_forest` funciona; no existe comando `bloodmoon`/`bm`, y `spawnscouts` desde telnet exige jugador o coordenadas.
- El cliente headless arranca, Steam/EOS loguean y carga los 26 mods por symlinks, pero **no hay auto-join**: entrar, colocarse, ejecutar `pp` y jugar exige GUI/manos.
- `pp` manual no genera `perf_aggregate.csv`; usar `perf_analysis_.csv` como contraste y el raw filtrado por la ventana. El límite de FPS real es `OptionsGfxLimitFpsInGame` (el baseline del 29/11 está en 60, no en 0). El 26910 se bindea en `0.0.0.0` aunque se pase `-ip=127.0.0.1`; no reenviar el puerto.
- **Bloqueo:** el save del baseline (Zucoduza Valley / chocolatitos, 524 MB) no está en esta máquina; solo queda el cache del mapa. La firma registrada es de una BM real de 8 jugadores: 711 `loaded again sync`, 88 muestras con `Zom: 0`, 28 con FPS ≤15 (mínimo 5,87). Sin el save hay que pedirlo al host o declarar un baseline nuevo y re-medirlo. Si el banco de 1 cliente no reproduce la firma, P0/P3/P4 se juzgan en la BM real; el banco solo vale para P5/estado estable.
- El runbook de 3 pasadas por brazo, el esquema de evidencia y la separación manual/scriptable están en §8-§9 del entregable. El preflight exige join real, 27 mods cargados en cliente y 0 en servidor, `pp` probado y `OptionsGfxLimitFpsInGame` congelado.
