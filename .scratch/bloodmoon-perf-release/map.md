# Mapa: handoff de implementación y beta de BloodMoonPerf

## Destination

Un handoff paso a paso, ejecutable por un agente en este repo, para implementar y publicar una beta/RC usable de `BloodMoonPerf` en GitHub antes de la ventana de Luna de Sangre del domingo 6-dic-2026 (22:00–22:30 COT): P0-P5 con flags, Diagnostics, config, build, banco, smoke y docs. La 1.0.0 pública queda fuera del mapa: exige 3 pasadas de 7-8 jugadores y no se finge. El mapa termina con el handoff escrito y las decisiones cerradas; no con código.

## Notes

- **Dominio:** 7 Days to Die V3.4.0 (b10), Unity 2022.3.62f2, Mono, Linux; cliente + dedicado locales en esta máquina (12 núcleos, 45 GB RAM, RX 6600). El cliente del banco se fija a 4 hilos con `taskset`.
- **Evidencia:** mapa anterior `.scratch/bloodmoon-perf/` (P0-P7 cerrados), `docs/investigacion-tecnica.md`, `docs/protocolo-medicion.md`. La decompilación viva de b10 está en `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` (23 MB, generada el 30-nov-2026); el IL de respaldo, en `/tmp/opencode/b10il/assembly-csharp.il`.
- **Modo:** handoff, no implementación. El mapa decide y especifica; el código arranca en un esfuerzo posterior con el documento como prompt operativo.
- **Release:** beta/RC público en GitHub con evidencia de banco + smoke local/1-2 personas; repo público, licencia MIT. La 1.0.0 pública espera el gate real de 3 pasadas de 7-8. Si P0 falla, no se publica.
- **Ejecutor:** un agente en este repo; varias sesiones al día. Un ticket por sesión, salvo research; reclamar con `Status: claimed` antes de trabajar. Los research se resuelven con un subagente que escribe `research/NN-slug.md`; el padre commitea y apunta desde el ticket.
- **Tracker local:** `Type: research|grilling|task`, `Status: open|claimed|resolved`, `Blocked by: —|NN`.
- **Skills:** `grilling`, `domain-modeling`, `research`.
- **Sin remoto git:** el repo público y el release se crean en 07; el historial local se conserva.
- **Deadline:** la beta debe estar publicada y documentada antes de la BM del domingo 6-dic (22:00–22:30 COT). La BM es la ventana de uso del beta, no el gate de 1.0.0. Las líneas de corte se fijan en 07.

## Decisions so far

- **03 (research):** scaffold viable y probado en esta máquina: `mcs` compila contra las DLLs de b10 y el dedicado cargó el DLL y ejecutó `InitMod` a los 1,49 s; `0_TFP_Harmony` aporta HarmonyX 2.13.0.0 y `Assembly-CSharp` es parcheable; `ModInfo.xml` V2, config en la raíz (no `Config/`), rol con `GameManager.IsDedicatedServer` y fail-closed por hash de `Assembly-CSharp.dll`. Detalle en [issues/03](issues/03-scaffold-build.md) y [research/03](research/03-scaffold-build.md).
- **01 (research):** la cola vanilla es FIFO estricta de cabeza (`break` si la cabeza no carga), no "drena y rota"; `EnsureEntity` fuerza `WaitForComplete` y saca el id del mapa pero no de la cola; `TryComplete` marca completado antes de trabajar y no reintenta; no existe `CompleteNow` en el handle. b10 está publicizado (el ticket 09 lo daba por privado); `World.GetEntity` tiene 311 llamadas y 30 desreferencias inseguras; P3 "solo `Update` completa" no se cumple en host/SP por chunk/sleeper/apagado; `pp` no mide la cola. Detalle en [issues/01](issues/01-superficie-cola.md) y [research/01](research/01-superficie-cola.md).
- **02 (research):** `CullUpdateTransforms`/`AlwaysAnimate` son valores de `AnimatorCullingMode`, no métodos; el prefab arranca culled y `ResetAnimations` lo pasa a `AlwaysAnimate` tras un knockdown. `AvatarZombieController.Update` ya sale temprano por `isVisible`, pero eso es el fade de 90/120 m, no la cámara: en cliente todos los zombis están a ≤80 m. Saltar `StartRagdoll` deja el cadáver en su pose previa; el nivel 1 exige elegir política (solo off-camera, sustituir por animación de muerte, o capar/congelar N). Nivel 2 seguro: prefix de `AvatarZombieController.Update` para remotos fuera de cámara, `LateUpdate` intacto y postfix de `ResetAnimations` a `CullUpdateTransforms`; nunca `CullCompletely`. Nivel 3: el ojo es 1 draw call, el pelo ya lo apaga LOD2 (~16 m), y la palanca real es `EModelBase.LateUpdate` (look-at/crouch); cuerpo/LOD/SMR, CopyChunks y GC fuera. Sin pooling; host/SP conserva ragdoll local; dedicado inerte. Detalle en [issues/02](issues/02-superficie-visual.md) y [research/02](research/02-superficie-visual.md).
- **04 (research):** el banco Linux está montado y verificado en parte: mirror con `Mods` vacío, `-UserDataFolder` aislado, `taskset` 4-11/0-3, telnet, `SandboxCode` (el cupo 30 no existe: 32 y el partido lo recorta a 30), `settime 120 21 55` y `weather storm`; el cliente headless carga los 26 mods pero no hay auto-join ni `pp` sin GUI. `pp` manual no genera `perf_aggregate.csv`; el límite de FPS real es `OptionsGfxLimitFpsInGame` (baseline en 60). **Bloqueo:** el save del baseline (Zucoduza/chocolatitos, 524 MB) no está en esta máquina; sin él no se reproduce la firma (711 sync loads, `Zom: 0`, 28/88 muestras ≤15 FPS). El banco de 1 cliente puede no reproducir la firma de 8 jugadores; si no, P0 se juzga en la BM real. Detalle en [issues/04](issues/04-runbook-banco.md) y [research/04](research/04-runbook-banco.md).

## Not yet specified

- Cómo se categoriza un handle por tipo para P4 sin tocar el flujo de creación.
- Qué llamadores de `World.GetEntity` desreferencian null y qué guardas exige el contrato.
- Cómo se restaura el estado visual al apagar P5, cambiar de nivel, morir o desaparecer el zombi.
- Qué parte del banco es automatizable en Linux y cómo se valida la firma del baseline.
- Qué evidencia mínima de smoke con 1-2 personas cuenta como pass y cómo se registra.
- Cómo se crea el repo público y el release sin perder el historial local.

## Out of scope

- **P1 (precarga de assets):** aparcado en el mapa anterior; el dedicado no tiene cola async.
- **P6 (assets/LOD3):** condicional y posterior a 1.0.0.
- **P7 (mapa/prefab):** cerrado; no resuelve rendimiento.
- **Gate real de 1.0.0:** 3 pasadas de 7-8 jugadores; post-beta.
- **Ejecutar la implementación o la campaña:** este mapa entrega el handoff, no el código ni las pasadas.
- **Gameplay/IA, EAC/consolas, hot reload, features de servidor.**
