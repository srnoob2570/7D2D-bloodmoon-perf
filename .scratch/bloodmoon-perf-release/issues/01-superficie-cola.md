# Research: superficie de parcheo de la cola (P0/P3/P4)

Type: research
Status: resolved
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

## Answer

Resuelto el 30-nov-2026. Entregable: [research/01-superficie-cola.md](../research/01-superficie-cola.md). Hechos verificados sobre b10 (`Assembly-CSharp.cs`):

- `EntityAsyncManager.Update` es FIFO de cabeza: `TryPeek` → `IsCompleted`/`TryComplete` → `Dequeue`; si la cabeza no está lista, `break`. Un solo call site: `GameManager.gmUpdate` (`:521043`). No hay presupuesto ni `try/catch`.
- `EnsureEntity` (`:130295`) hace `WaitForComplete()` y saca el id de `requestIdMap`, pero no de `requestQueue`; único llamador `World.GetEntity` (`:343307`). `World.GetEntity` tiene 311 llamadas y 30 desreferencias inseguras (5 directas + 25 asignaciones sin guarda), tabla en §6.2. P0/P3 pueden devolver null donde vanilla esperaba.
- `TryComplete` marca `IsCompleted` antes de `CompleteEntity`; si algo lanza, el `finally` limpia mapa/paquetes y el handle se descarta sin reintento. `CompleteEntity` puede terminar sin entidad y el callback recibe null. No existe `EntityCreateHandle.CompleteNow`; `CompleteNow` es de `LoadTask`.
- Solo 3 entradas a `StartCreateEntity`: `NetPackageEntitySpawn` (`:231241`), `Chunk.SpawnEntityAsync` (`:311708`) y `SleeperVolume.Spawn` (`:333932`). La BM de servidor/host usa `EntityFactory.CreateEntity` síncrono (`:113448`), fuera de la cola.
- En b10 el ensamblado está publicizado: `EntityAsyncManager`, `EntityCreateHandle` y `CreateEntityOperation` son públicos, igual que `requestQueue`/`requestIdMap`. La afirmación del ticket 09 de que `EntityAsyncManager` es privado no describe b10; no hace falta `AccessTools` para esos miembros. El riesgo es deriva de firmas.
- P3 "solo `Update` completa" no se cumple en host/SP: `Chunk.OnUnload`, `SleeperVolume.Cancel/CompletePendingSpawns` y `CompletePendingCreateTasks` llaman a `WaitForComplete` fuera del presupuesto; en cliente puro `Chunk` está bajo `!IsRemote` y el tick de sleeper no se verificó. P3 debe fijar rol (cliente puro vs host/SP) y decidir si parchea o acepta esas rutas.
- `PerformanceProfiler`/`pp` no tiene métricas de cola; los contadores baratos son `requestQueue.Count`/`requestIdMap.Count` (O(1)); `DebugInfo` y el warning de `EnsureEntity` allocan.
- Tabla candidata de parches (§9): prefijo de `Update` (P0/P3/P4), prefijo de `EnsureEntity`, postfijos de medición (`StartCreateEntity`, `TryComplete`, `CompleteEntity`, `CompleteNow`); conservar rama `IsCompleted`, `finally`, propagación y consistencia mapa/cola.

Incógnitas para 05: inlining/prioridad real de Harmony, frecuencia de los 30 nulls y de los bypass en BM, parches de los 26 mods sobre estos métodos, y alcance de P3 por rol. El detalle, líneas y tabla están en el entregable.
