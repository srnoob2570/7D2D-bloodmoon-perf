# Grilling: contrato de implementación (esqueleto, build, config, diagnostics, cola)

Type: grilling
Status: resolved
Blocked by: 01, 03

## Question

Cerrar el contrato que el agente implementador seguirá sin ambigüedad para el esqueleto, el build, la config, Diagnostics y la cola P0/P3/P4.

Decisiones a tomar:

- Layout del repo y artefactos; build/install/zip; `ModInfo.xml`; versión inicial.
- Ciclo del mod y registro de parches fail-closed; qué se patchea, cuándo, cómo se apaga; dedicado inerte.
- Config XML: esquema exacto (`P0`, `P3`, `P4`, `P5`, `Diagnostics`), defaults, validación, archivo faltante, sin hot reload.
- Diagnostics: CSV (columnas, tipos, frecuencia, flush), contadores de cola y presupuesto, overhead ≤2%, coexistencia con `pp`.
- Semántica P0/P3/P4 reconciliada: `EnsureEntity` nunca completa; `Update` drena todo si P3 off; presupuesto 2 ms si on; P4 round-robin y categorización; qué handle se considera listo; orden FIFO relajado; contadores; excepciones.
- Guardas de null en llamadores de `World.GetEntity`; qué cambia P0 y qué no; comportamiento si falta un campo/método (fail-closed).
- Rol/versión; logs; límites de seguridad.
- Checks de aceptación del contrato (banco/smoke) y qué evidencia produce.

## Deliverable

Respuestas en el ticket + tabla de contrato (parche, firma, semántica, invariante, contador, check). Sin código de producción. Al cerrar, `Status: resolved` y enlace al handoff cuando exista.

## Answer

Resuelto el 30-nov-2026. El contrato completo está en [docs/handoff-implementacion-beta.md](../../../docs/handoff-implementacion-beta.md): §4 (layout, build, `ModInfo`, install), §5 (lifecycle y fail-closed), §6 (cola P0/P3/P4), §8 (config), §9 (Diagnostics) y §13 (aceptación).

- **Layout/build:** `src/`, `BloodMoonPerf/`, `scripts/`, `docs/`; `mcs` contra las DLLs de b10, sin `.csproj`; `ModInfo.xml` V2 en la raíz del mod; config en la raíz (no `Config/`); versión `0.9.0-beta.1`.
- **Ciclo:** `InitMod` → rol (`GameManager.IsDedicatedServer`) → versión/hash → config → `Harmony.Patch` explícito → `ModEvents.GameShutdown`; fail-closed por firma/hash; dedicado inerte.
- **P0 dividido:** `DrainReady` (seguro, drena handles listos por snapshot; no toca `EnsureEntity`) y `NoSyncLoad` (experimental, quita `WaitForComplete` y puede devolver null). Ambos solo cliente puro (`World.IsRemote()`).
- **`NoSyncLoad` off en el beta:** `World.GetEntity` tiene 311 llamadas y 30 desreferencias inseguras ([research/01](../research/01-superficie-cola.md) §6.2). Habilitarlo exige guardas en los 8 call sites cliente críticos y smoke; aun así no será default.
- **P3:** requiere `DrainReady`, cliente puro, presupuesto blando de 2 ms comprobado antes de cada `TryComplete`; sin `NoSyncLoad` se marca `p3_partial`. **P4:** opcional, off, requiere P3, cinco categorías y round-robin de 5/frame; clasificación por `op.ec` en un postfijo de `StartCreateEntity`.
- **Config:** `Queue`, `CompletionBudget`, `Fairness`, `Visual`, `Diagnostics`; sin hot reload; defaults de desarrollo off salvo `DrainReady`; defaults publicados = ganadores medidos.
- **Diagnostics:** CSV 1 Hz, side stream, columnas en §9.2, overhead ≤2%; `pp` sigue siendo la fuente de FPS.
- **Checks:** §13.1; P0 sin pérdida, duplicado ni excepción; P3/P4/`NoSyncLoad` off en el beta.
