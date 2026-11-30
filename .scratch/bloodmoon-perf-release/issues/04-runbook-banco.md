# Research: runbook de banco y BM en Linux

Type: research
Status: open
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
