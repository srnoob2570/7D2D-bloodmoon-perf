# Research: superficie de parcheo de la cola (P0/P3/P4)

Type: research
Status: open
Blocked by: —

## Question

¿Cuál es la superficie exacta de `EntityAsyncManager` y sus colaboradores en V3.4.0 b10, y qué se puede parchear con Harmony sin romper la creación de entidades?

Usar como verdad primaria `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` (C# decompilado, 23 MB) y el IL `/tmp/opencode/b10il/assembly-csharp.il`. Citar tipo, método y línea. No diseñar la solución; documentar hechos.

Cubrir:

- `EntityAsyncManager`: campos (`requestQueue`, `requestIdMap`), constructor, `Update`, `EnsureEntity`, `StartCreateEntity`, `IsEntityPending`, `OnCreateEntityRequestFinalized`. Semántica exacta del `Update` original (orden, `IsCompleted`, `TryComplete`, dequeue, excepciones, mutación de la cola durante la pasada). ¿Qué pasa si un handle lanza? ¿Se reencola?
- `EntityCreateHandle`: campos y propiedades, `TryComplete`, `CompleteNow`, `IsCompleted`, `Entity`, `Id`; quién lo completa y desde qué hilo.
- `EntityFactory.CreateEntityOperation`: `Start`, `TryComplete`, `CompleteEntity`, `LoadAssets`, `IsLoadingComplete`, estados, callbacks y coste; diferencia sync/async.
- `World.GetEntity` y sus llamadores: auditar los que desreferencian el resultado sin null check; `GameManager.Update` y el punto de llamada a `EntityAsyncManager.Update`.
- `LoadManager`: `ResourceRequestTask`, `AddressableRequestTask`, `CompleteNow`, `IsDone`; qué completa y cuándo.
- Restricciones Harmony en Mono para tipos públicos/anidados/privados, campos readonly, métodos genéricos, inlining, `AccessTools`; prioridad y unpatch. ¿`Update` es virtual? ¿Se puede prefijar y devolver false?
- Contadores sin allocaciones: qué se puede leer barato (`requestQueue.Count`, `requestIdMap.Count`), qué no; integración con `PerformanceProfiler`/`pp` y logging.
- Call sites de `StartCreateEntity` y `pendingEntityCreateOps` (World, NetPackage, spawns) que puedan verse afectados por P0/P3/P4.
- Riesgos específicos de b10 y diferencias con la documentación previa.

## Deliverable

`research/01-superficie-cola.md`: firmas, líneas, grafo de llamadas, tabla candidata de parches (método, tipo de parche, por qué), y lista de hechos vs incógnitas. Sin código de producción.
