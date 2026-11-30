# Superficie de parcheo de la cola (P0/P3/P4) — V3.4.0 b10

Research del ticket `01-superficie-cola`. No implementa, no cambia el `Status` del ticket.
Fecha: 2026-11-30.

## 0. Resumen ejecutivo

- `EntityAsyncManager.Update` es una cola FIFO que **solo mira la cabeza**: si el primer handle no está listo, hace `break` y no visita los siguientes (`Assembly-CSharp.cs:130267-130284`). Hay **un único call site**: `GameManager.gmUpdate` (`:521043`).
- `World.GetEntity` llama **siempre** a `entityAsyncManager.EnsureEntity(id)` antes de buscar en `Entities` (`:343305-343309`). `EnsureEntity` hace `WaitForComplete()` y elimina el id del mapa (`:130295-130304`). Ese es el camino de carga síncrona forzada del cliente.
- Solo hay **tres** call sites de `StartCreateEntity`: `NetPackageEntitySpawn.ProcessPackage` (`:231241`), `Chunk.SpawnEntityAsync` (`:311708`) y `SleeperVolume.Spawn` (`:333932`). Los spawns de BM del servidor/host usan `EntityFactory.CreateEntity` síncrono (`AIDirectorBloodMoonParty.SpawnZombie`, `:113448`), fuera de la cola.
- `EntityCreateHandle.TryComplete` marca `IsCompleted = true` **antes** de `CompleteEntity`; si `CompleteEntity` o el callback lanzan, el `finally` saca el id del mapa pero el handle queda completado y **sin reintento**. En el siguiente `Update` se descarta por la rama `IsCompleted` (`:130206-130228`, `:130270-130275`).
- `EnsureEntity` saca el handle de `requestIdMap` pero **no de `requestQueue`**. Por eso `Update` tiene la rama `IsCompleted` antes de `TryComplete`; sin ella, un handle completado externamente se quedaría en la cola.
- La auditoría de `World.GetEntity` da **311** llamadas (`.GetEntity(`), no “solo 2” desreferencias inseguras: hay **5** desreferencias en la misma expresión y **25** asignaciones que se desreferencian sin guarda de null. Total identificado: **30**. El resto usa `as`, `?.`, o comprueba null.
- En b10 el ensamblado está **publicizado**: `EntityAsyncManager` es `public`, `EntityCreateHandle` es `nested public` y `requestQueue`/`requestIdMap` son campos `public` en el IL. La afirmación del ticket 09 (“`EntityAsyncManager` es privado; `AccessTools` puede fallar”) **no describe b10**; el riesgo real es deriva de firmas, no acceso.
- P3 (“solo `Update` completa”) **no es cierto en host/SP**: `Chunk.OnUnload`, `SleeperVolume.CancelPendingSpawns/CompletePendingSpawns`, `CompletePendingCreateTasks` y `EnsureEntity` llaman a `WaitForComplete()` fuera de `Update`. En cliente puro, `Chunk.OnLoad/OnUnload` están bajo `!World.IsRemote()`; `SleeperVolume` se tickea desde `World.OnUpdateTick` (`:342378`) y no se verificó si en cliente puro tiene spawns activos. El bypass confirmado es host/SP (o un mod que encole desde otro sitio). P3 necesita parchear o aceptar explícitamente esas rutas según el rol donde se aplique.
- `PerformanceProfiler`/`pp` **no tiene** un API de métricas de cola ni columnas para ellas; su CSV solo trae frame time, memoria, chunks, `enemyCount`, `entityCount`, `entityInstanceCount`, `itemCount`. Los contadores de cola tienen que ir por un log/CSV propio o por un parche adicional.
- Los contadores baratos son `requestQueue.Count` y `requestIdMap.Count` (O(1), sin allocación). `DebugInfo`/`EnsureEntity` logging sí allocan (`ecd.ToString()`, concatenación) y no deben llamarse por frame.

Convención: `[C]` = verificado en fuente primaria; `[H]` = incógnita o inferencia. Las líneas son 1-based sobre el archivo único indicado.

## 1. Fuentes y método

| Fuente | Uso | SHA-256 |
| --- | --- | --- |
| `/home/srnoob/.local/share/Steam/steamapps/common/7 Days To Die/7DaysToDie_Data/Managed/Assembly-CSharp.dll` | Binario instalado V3.4.0 b10 | `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2` |
| `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` | C# decompilado, 23 MB, fuente de las líneas | `3d4556ef23813ad1bf20362acf785e6a191d350d479906e99049932993753d58` |
| `/tmp/opencode/b10il/assembly-csharp.il` | IL de respaldo; visibilidad, `virtual`, `initonly`, atributos | `1a953c3780bcc7c8af9a6c496aa08a51796ec35b8bcd22bad791fc2499e667d7` |

Método: `grep -n`, `sed -n`, y un script de auditoría estática sobre las 311 llamadas a `.GetEntity(`. No hubo ejecución del juego, ni captura de `pp`, ni pruebas de Harmony. Los documentos previos (`docs/investigacion-tecnica.md`, `.scratch/bloodmoon-perf/research/01-carga-assets-dedicado.md`, `docs/protocolo-medicion.md`) se usan solo como contraste; sus números de línea son de otra decompilación y **no** se reutilizan.

Comandos de verificación rápida:

```bash
grep -n "class EntityAsyncManager\|class EntityCreateHandle\|class EntityFactory\|class LoadManager" /tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs
sed -n '130173,130337p' /tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs
grep -c "\.GetEntity(" /tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs   # 311
grep -n "instance default void Update ()" /tmp/opencode/b10il/assembly-csharp.il | head
```

## 2. `EntityAsyncManager` y `EntityCreateHandle`

### 2.1 Tipos, campos y visibilidad real

`EntityAsyncManager` empieza en `:130173`; `EntityCreateHandle` es una clase anidada en `:130175`.

| Miembro | Firma / línea | Visibilidad en IL | Notas |
| --- | --- | --- | --- |
| `requestQueue` | `Queue<EntityCreateHandle>` `:130240-130242` | `public` (publicized) | Capacidad inicial 64; **no es un tope**. |
| `requestIdMap` | `Dictionary<int, EntityCreateHandle>` `:130243-130245` | `public` (publicized) | Índice id → handle; se llena en `StartCreateEntity`. |
| `netEntityPackageQueue` | `readonly NetEntityPackageQueue` `:130248` | `public initonly` | Se pasa al constructor. |
| `EntityAsyncManager` ctor | `:130250-130253` | `public` | Solo asigna la cola de paquetes. |
| `StartCreateEntity` | `:130255-130265` | `public`, no virtual | Único punto de encolado. |
| `Update` | `:130267-130284` | `public`, no virtual | Un call site, `:521043`. |
| `IsEntityPending` | `:130286-130293` | `public`, no virtual | `TryGetValue` + `!IsCompleted`; sin allocación. |
| `EnsureEntity` | `:130295-130304` | `public`, no virtual | Único call site, `World.GetEntity` `:343307`. |
| `OnCreateEntityRequestFinalized` | `:130306-130310` | `public` (publicized) | `requestIdMap.Remove` + procesa paquetes del id. |
| `CompletePendingCreateTasks` | `:130312-130323` | `public` | Drena y espera todos; limpia el mapa. |
| `Cleanup` | `:130326-130329` | `public` | Llama al anterior. |

`EntityCreateHandle` (`:130175-130248`):

| Miembro | Línea | Visibilidad / semántica |
| --- | --- | --- |
| `manager` | `:130177-130179` | `public initonly`; referencia al manager. |
| `op` | `:130181-130183` | `public initonly`; `EntityFactory.CreateEntityOperation`. |
| `onComplete` | `:130185` | `public`; se pone a `null` tras invocar. |
| `IsCompleted` | `:130187-130189` | getter público, setter público en IL (publicized). |
| `Id` | `:130191` | `op.EntityId` → `ecd.id`. |
| `DebugInfo` | `:130193` | `op.DebugEntityInfo` → `ecd.ToString()`; **alloca**. |
| `Entity` | `:130195` | `op.entity`; null hasta que `CompleteEntity` termina. |
| `TryComplete` | `:130206-130228` | `public`, no virtual; completa una vez. |
| `WaitForComplete` | `:130230-130238` | `public`; fuerza carga sync y llama `TryComplete`. |

**No existe `EntityCreateHandle.CompleteNow` en b10.** `CompleteNow` es un método de `LoadManager.LoadTask` (`:538674`) implementado por `ResourceRequestTask` (`:538855`), `AssetBundleRequestTask` (`:538978`) y `AddressableRequestTask` (`:539120`). El handle solo expone `TryComplete`/`WaitForComplete`.

### 2.2 `StartCreateEntity`

```csharp
// EntityAsyncManager.cs:130255-130265
public EntityCreateHandle StartCreateEntity(EntityCreationData _ecd, Action<EntityCreateHandle> _onComplete = null)
{
    EntityFactory.CreateEntityOperation op = EntityFactory.CreateEntityAsync(_ecd);
    EntityCreateHandle handle = new EntityCreateHandle(this, op, _onComplete);
    if (!requestIdMap.TryAdd(handle.Id, handle))
        throw new Exception($"Request already exists for entity id {handle.Id}. EntityCreationData: {_ecd}");
    requestQueue.Enqueue(handle);
    return handle;
}
```

Hechos:

1. `EntityFactory.CreateEntityAsync` ejecuta `CreateEntityOperation.Start(..., _isSync:false)` y **carga los assets antes** de encolar (`:130257`, `:138442-138445`). Si `TryAdd` falla por id duplicado, los assets ya se arrancaron y el `op` no se encola ni se libera: fuga en el camino de error.
2. El id se asigna en `CreateEntityOperation.Start` antes de crear el handle (`:138021-138033`): si `ecd.id == -1`, `ecd.id = nextEntityID++`; si no, `nextEntityID = Math.Max(ecd.id + 1, nextEntityID)`. El orden de finalización no cambia ids.
3. `requestIdMap` y `requestQueue` se actualizan en ese orden: mapa primero, cola después. Si `Enqueue` lanzara (OOM), el mapa quedaría con una entrada sin cola.
4. No hay límite de longitud; la capacidad 64 es solo inicial. `Queue<T>` y `Dictionary<TKey,TValue>` crecen por duplicación.

### 2.3 `Update` original: semántica exacta

```csharp
// EntityAsyncManager.cs:130267-130284
public void Update()
{
    EntityCreateHandle result;
    while (requestQueue.TryPeek(out result))
    {
        if (result.IsCompleted)
        {
            requestQueue.Dequeue();
            continue;
        }
        if (result.TryComplete())
        {
            requestQueue.Dequeue();
            continue;
        }
        break;
    }
}
```

Paso a paso:

1. `TryPeek` sobre la cabeza. Si la cola está vacía, termina.
2. Si `result.IsCompleted` es true, `Dequeue` y sigue. Esta rama cubre handles completados fuera de `Update` (típicamente `EnsureEntity` → `WaitForComplete`): ya están en `Entities` (si el callback funcionó), pero siguen en la cola hasta esta pasada.
3. Si no está completado, `TryComplete()`:
   - si el handle ya estaba completado, devuelve `true` (la rama 2 ya lo habría capturado);
   - si `op.IsLoadingComplete` es false, devuelve `false` y el `break` corta la pasada: **head-of-line blocking**;
   - si está listo, completa y devuelve `true`; `Dequeue` y sigue.
4. No hay `try/catch`, ni `lock`, ni presupuesto. Se ejecuta en el hilo principal (`GameManager.gmUpdate`, `:521043`).

**Mutación durante la pasada.** `TryComplete` ejecuta `CompleteEntity` y el callback antes de volver. El callback puede:
- llamar a `StartCreateEntity` (por ejemplo, `NetEntityPackageQueue.ProcessPackagesForEntity` procesa un `NetPackageEntitySpawn` retenido y arranca otra creación): se encola al final y el `while` original **sí lo visita en la misma pasada**;
- llamar a `World.GetEntity` sobre otro id pendiente: `EnsureEntity` completa ese otro handle de forma anidada, sin dequeuearlo; el `while` lo verá después como `IsCompleted` y lo sacará;
- llamar a `CompletePendingCreateTasks` (solo si un mod o una ruta de apagado lo provoca desde un callback): ese método vacía la cola; al volver, el `Dequeue` del `while` puede lanzar `InvalidOperationException` porque la cola quedó vacía. No se observó en los callbacks vanilla, pero es una mutación posible;
- `OnCreateEntityRequestFinalized` saca el id del mapa y procesa los paquetes de ese id. Es parte del `finally` de `TryComplete`.

**Si un handle lanza.** `TryComplete` no captura. La excepción sube por `Update` y aborta el `while`; el `Dequeue` posterior a `TryComplete` **no se ejecuta**. Como `Update` se llama desde `gmUpdate` (`:521043`), la excepción aborta también el resto de `gmUpdate` de ese frame. El `finally` de `TryComplete` sí saca el id de `requestIdMap` y procesa sus paquetes. El handle queda con `IsCompleted = true`, `onComplete` sin poner a null (si el fallo fue en el callback) y **sin reintento**. En el siguiente `Update`, la rama `IsCompleted` lo saca de la cola sin volver a llamar a `CompleteEntity` ni al callback. Es decir: **no se reencola para reintentar; se descarta**. Si el fallo ocurrió en `CompleteEntity` antes de crear la entidad, la entidad se pierde silenciosamente y los paquetes de ese id se procesan con `GetEntity` null.

Distinto es que `WaitForLoadingComplete` lance antes de `TryComplete` (por ejemplo, `CompleteNow` de un asset): ahí el handle no está completado, sigue en mapa y cola, y `GetEntity` propaga la excepción; un `Update` posterior puede reintentar.

**Si `CompleteEntity` retorna sin excepción pero sin entidad** (assets no exitosos, clase desconocida, `spawnerSource == Delete`, `AddComponent` null), `TryComplete` igualmente marca completado, invoca el callback con `Entity == null` y saca el handle. No hay excepción ni reintento. Los callbacks reaccionan distinto: `NetPackageEntitySpawn` llama `SpawnEntityInWorld(null)` y este loguea “Ignore spawning of empty entity”; `SleeperVolume.AddEnemyToWorld` loguea “Spawn is null”; `Chunk.SpawnEntityAsync` puede llamar `_onEntityCreated(handle.Entity)` con null y reventar en `OnEntitySpawned`.

### 2.4 `EnsureEntity` y la divergencia mapa/cola

```csharp
// EntityAsyncManager.cs:130295-130304
public void EnsureEntity(int _entityId)
{
    if (requestIdMap.TryGetValue(_entityId, out var value))
    {
        LogWarning("force spawning pending entity " + value.DebugInfo);
        value.WaitForComplete();
        requestIdMap.Remove(value.Id);
    }
}
```

Hechos:

1. Único llamador en el ensamblado: `World.GetEntity` (`:343307`). `World.GetEntity` se usa 311 veces; cualquier llamada sobre un id pendiente entra aquí.
2. `WaitForComplete` hace `op.WaitForLoadingComplete()` y luego `TryComplete()` (`:130230-130238`). `WaitForLoadingComplete` fuerza `CompleteNow` en `EntityInstanceAssets` y `EModelInstanceAssets` (`:138066-138070`, `:140739-140745`, `:107617-107627`): es el punto donde `Resources.Load`/`WaitForCompletion` se ejecuta en el hilo principal.
3. `LogWarning` concatena `DebugInfo` (que hace `ecd.ToString()`) y llama a `Log.Warning`: **alloca en cada forzado**. El warning “force spawning pending entity …” es exactamente este.
4. Saca el id de `requestIdMap` **incondicionalmente**, incluso si `TryComplete` devolvió false (raro: `IsLoadingComplete` false tras forzar). El handle puede seguir en `requestQueue` con `IsCompleted == false`; `IsEntityPending` ya devuelve false porque el mapa no lo tiene. Es una divergencia real entre mapa y cola.
5. No hace `Dequeue`. El handle completado queda en la cola hasta el siguiente `Update`; de ahí la rama `IsCompleted` de `Update`.
6. Si `WaitForComplete` lanza, el `requestIdMap.Remove` no se ejecuta; pero el `finally` de `TryComplete` probablemente ya sacó el id. Si el fallo es anterior a `TryComplete`, el mapa conserva la entrada.
7. P0 (ticket 02) cambia esto a “solo completa si ya cargó” (`TryComplete` sin esperar). P3 (ticket 05) lo cambia a no completar ni esperar. En ambos casos, `World.GetEntity` puede devolver null para un id pendiente. En vanilla, en cambio, espera y normalmente devuelve la entidad.

### 2.5 `IsEntityPending`, finalización y drenaje

```csharp
// EntityAsyncManager.cs:130286-130293
public bool IsEntityPending(int _entityId)
{
    if (requestIdMap.TryGetValue(_entityId, out var value))
        return !value.IsCompleted;
    return false;
}
```

- `IsEntityPending` es O(1), sin allocación. Único llamador: `NetPackageEntityTargeted.ShouldProcess` (`:231512`).
- `OnCreateEntityRequestFinalized` (`:130306-130310`) hace `requestIdMap.Remove(id)` y `netEntityPackageQueue.ProcessPackagesForEntity(id)`. Se ejecuta en el `finally` de `TryComplete`, **después** de `CompleteEntity` y del callback. Por eso los paquetes de una entidad se procesan después de que el callback la haya metido en el mundo (si el callback lo hace). Si el callback no la metió, los paquetes se procesan igual y pueden encontrar null.
- `CompletePendingCreateTasks` (`:130312-130323`) comprueba `requestQueue.Count`, loguea `completing {count} pending create tasks`, hace `TryDequeue` + `WaitForComplete` hasta vaciar y luego `requestIdMap.Clear()`. Es drenaje total, sin presupuesto. Se llama desde `World.Cleanup` (`:341191`) y `GameManager.SaveAndCleanupWorld` (`:522044`).
- `Cleanup` (`:130326-130329`) es solo ese drenaje.

### 2.6 Invariantes y casos límite

| Caso | Comportamiento verificado |
| --- | --- |
| Handle listo en cabeza | `TryComplete` → `CompleteEntity` → callback → `finally` (mapa fuera, paquetes) → `Dequeue`. |
| Handle no listo en cabeza | `TryComplete` false → `break`; los de detrás no se visitan. |
| Handle completado por `EnsureEntity` | Sigue en `requestQueue`; `IsCompleted` true; siguiente `Update` lo saca sin callback. |
| Handle ya completado en la cola | Rama `IsCompleted` lo saca; no llama a `TryComplete`. |
| `CompleteEntity` lanza | `IsCompleted` true; `finally` saca mapa y procesa paquetes; excepción aborta `Update`; el handle queda en cola y se descarta en la siguiente pasada. |
| Callback lanza | Igual, pero la entidad puede existir sin haberse añadido al mundo; `onComplete` no se anula; no se reintenta. |
| `CompleteEntity` retorna sin entidad | Éxito aparente; callback con null; mapa fuera; cola dequeue. |
| Id duplicado | `TryAdd` false → `Exception`; los assets del op ya se cargaron/arrancaron; no se encola. |
| Cola vacía | `TryPeek` false; no hace nada. |
| Handle encolado durante la pasada | Se encola al final; el `while` vanilla lo puede visitar en la misma pasada. |
| Excepción en `EnsureEntity` antes de `TryComplete` | El mapa conserva la entrada; el handle sigue pendiente; `GetEntity` propaga. |

## 3. `EntityFactory.CreateEntityOperation`

`EntityFactory` empieza en `:137976`; `CreateEntityOperation` en `:137978`. Es una clase anidada `public` en IL; sus métodos relevantes son `public` (algunos publicized).

### 3.1 Firmas y campos

| Miembro | Línea | Semántica |
| --- | --- | --- |
| `entity` | `:137980` | `public Entity`; se asigna **al final** de `CompleteEntity`. |
| `ecd` | `:137982-137984` | `EntityCreationData`; publicized. |
| `ec` | `:137986-137988` | `EntityClass` resuelta y ajustada a `MaxEntityTier`; publicized. |
| `isPlayer` / `isLocalPlayer` | `:137990-137995` | Booleanos; publicized. |
| `entityInstanceAssets` / `eModelInstanceAssets` | `:137997-138002` | Assets; publicized. |
| `EntityId` | `:138000` | `ecd.id`. |
| `DebugEntityInfo` | `:138002` | `ecd.ToString()`; **alloca**. |
| `IsLoadingComplete` | `:138004-138019` | Getter; ver 3.3. |
| `Start` | `:138021-138033` | `public static`; asigna id y llama `LoadAssets`. |
| ctor | `:138035-138039` | Privado en C#, publicized en IL. |
| `LoadAssets` | `:138043-138064` | Carga clases y assets; sync/async según `_isSync`. |
| `WaitForLoadingComplete` | `:138066-138070` | Fuerza `WaitForComplete` de ambos assets. |
| `CompleteEntity` | `:138072-138253` | Instanciación + init; sync en hilo principal. |

### 3.2 `Start` y `LoadAssets`: qué es sync y qué es async

```csharp
// EntityFactory.cs:138021-138033
public static CreateEntityOperation Start(EntityCreationData _ecd, bool _isSync)
{
    if (_ecd.id == -1) _ecd.id = nextEntityID++;
    else nextEntityID = Math.Max(_ecd.id + 1, nextEntityID);
    var op = new CreateEntityOperation(_ecd);
    op.LoadAssets(_isSync);
    return op;
}
```

`LoadAssets` (`:138043-138064`):

1. `ec = EntityClass.GetEntityClass(ecd.entityClass)`. Si null: `Log.Error("unknown type ...")` y `return`; deja `entityInstanceAssets` y `eModelInstanceAssets` null.
2. `ec = EntityClass.GetEntityClassWithinMaxTier(ec, MaxEntityTier)`. Si null: `Log.Error("no entity within Max Tier ...")` y `return`.
3. `ecd.entityClass = EntityClass.GetId(ec.entityClassName)`: **reescribe** el id de clase al de la clase realmente usada (puede cambiar por el clamp de tier). Para P4, clasificar con `op.ec`, no con el `ecd.entityClass` original.
4. Calcula `isPlayer` (contra `EntityClass.playerMaleClass/playerFemaleClass`) e `isLocalPlayer` (`isPlayer && ecd.id == ecd.belongsPlayerId`).
5. `entityInstanceAssets = new EntityInstanceAssets(); entityInstanceAssets.Load(_isSync, ec, isLocalPlayer);`
6. `eModelInstanceAssets = new EModelInstanceAssets(); eModelInstanceAssets.Load(_isSync, ecd, ec);`

`EntityInstanceAssets.Load` (`:140721-140737`):

- Si `isLocalPlayer`: `LoadManager.LoadAsset<GameObject>("Prefabs/prefabEntityPlayerLocal", ..., _deferLoading:false, _loadSync:true)` y asigna `PrefabT = prefabHandle.Asset.transform` inmediatamente. **Siempre sync**, incluso en cliente.
- Si no: `LoadManager.LoadAsset<GameObject>(_ec.prefabPath, OnPrefabLoaded, ..., _deferLoading:false, _loadSync)`. `OnPrefabLoaded` asigna `PrefabT = prefab.transform`.
- `IsLoadComplete => prefabHandle.IsDone` (`:140703`). `IsLoadSuccessful` exige completo y `PrefabT != null` (`:140705-140719`).

`EModelInstanceAssets.Load` (`:107565-107615`):

- Si `_ec.meshPath` no está vacío: `LoadManager.LoadAsset(_ec.meshPath, OnMeshLoaded, ..., _deferLoading:false, _loadSync)`.
- Si `_ec.AltMatNames == null`, termina. Si no, elige un índice con `GameRandomManager.Instance.CreateGameRandom(_ecd.id)` y, si el índice es >= 0, carga `AltMatNames[num]` con `_loadSync`.
- `IsLoadComplete` (`:107536-107547`): `meshHandle == null || meshHandle.IsDone`, y `altMaterialHandle == null || altMaterialHandle.IsDone`.
- `IsLoadSuccessful` (`:107549-107563`): completo y, si `meshHandle != null`, `Mesh != null`. **No valida `AltMaterial != null`.**

Con `_isSync:false` (async), `LoadManager.LoadAsset` no carga en el acto: crea la tarea y la encola en `LoadManager` (ver §4). En dedicado, `LoadManager.AddTask` la ejecuta con `LoadSync` aunque se haya pedido async (`:539806-539812`). En cliente, el prefab/mesh de Resources usa `Resources.LoadAsync`; un path `@:` usa Addressables; un path `#bundle?asset` usa `AssetBundleManager`. `DataLoader.ParseDataPathIdentifier` decide (`:573553-573584`); `EntityClass` prefija `Prefabs/prefabEntity` solo si el path no es `#`/`@` (`:131651-131667`). Por eso, en vanilla, los prefabs/mallas de entidad suelen ir por **Resources**; los mods pueden meter bundles o Addressables.

### 3.3 `IsLoadingComplete`

```csharp
// EntityFactory.cs:138004-138019
public bool IsLoadingComplete
{
    get
    {
        if (ec == null) return true;                       // trampa: clase desconocida
        var obj = entityInstanceAssets;
        if (obj != null && obj.IsLoadComplete)
            return eModelInstanceAssets?.IsLoadComplete ?? false;
        return false;
    }
}
```

Consecuencias:

- Si `ec == null` (clase desconocida o tier sin resultado), `IsLoadingComplete` devuelve **true** y `TryComplete` llama a `CompleteEntity`, que hace `entityInstanceAssets.IsLoadComplete` sobre null → `NullReferenceException`. No hay guarda.
- Si `entityInstanceAssets` es null por una excepción temprana, devuelve false para siempre: handle pendiente eterno.
- Si `eModelInstanceAssets` es null, devuelve false (a menos que `ec == null`).
- `IsLoadingComplete` solo mira que las tareas estén `IsDone`; no mira `IsLoadSuccessful`. Un asset que falló sigue considerándose “cargado”; `CompleteEntity` es quien comprueba el éxito y retorna sin entidad.

### 3.4 `CompleteEntity`: coste y puntos de fallo

Rango `:138072-138253`. Todo ocurre en el hilo principal y de forma síncrona:

1. Comprueba `entityInstanceAssets.IsLoadComplete`, `eModelInstanceAssets.IsLoadComplete`, `IsLoadSuccessful` de ambos; si algo falla, `Log.Error` y `return` (sin entidad). (`:138074-138095`)
2. Comprueba que `this.entity == null`; si ya existe, error y return. (`:138096-138100`)
3. `Object.Instantiate(prefabT, Vector3.zero, Quaternion.identity)`: clona la jerarquía completa del prefab. (`:138102-138104`)
4. Busca el hijo `"GameObject"`; si existe, lo usa como transform principal. (`:138105-138110`)
5. Asigna posición `ecd.pos - Origin.position`. (`:138111`)
6. Ramas por tipo:
   - jugador local: `AddComponent` con `ec.classname.FullName + "Local"`, asigna `RootTransform`, `ModelTransform`, `PhysicsTransform`, `playerProfile`, `Init`, añade `LocalPlayer`; (`:138115-138131`)
   - jugador remoto: `AddComponent(ec.classname)`, transforms, `Init`, `GUIHUDEntityName`, inventario/team/skin/parent/nombre; (`:138133-138160`)
   - item: `EntityItem`, transforms, `Init`, parent `"Items"`, nombre, `SetItemStack`; (`:138162-138175`)
   - falling block / falling blocks / falling tree: ramas específicas con `Init`, parent, datos; (`:138176-138208`)
   - resto: `addEntityComponent(gameObject, ec.classname)`, `transform.eulerAngles`, `entityId`, transforms, `Init`, posible `GUIHUDEntityName`, parent, nombre, `SetEntityName`, `SetSkinTexture`, y dos recorridos `GetComponentsInChildren<CapsuleCollider>()` / `<BoxCollider>()` para capa 14. (`:138210-138253`)
7. `ecd.ApplyToEntity(entity)`. (`:138245`)
8. Si `entity.GetSpawnerSource() == EnumSpawnerSource.Delete`: `Destroy(prefabT.gameObject)` y `return`; **no asigna `this.entity`**. (`:138246-138250`)
9. `lifetime`, `entityId`, `belongsPlayerId`, `InitLocation`, `onGround`, `SetScale`, `overrideSize`, `overrideHeadSize`, `PostInit`, y finalmente `this.entity = entity`. (`:138251-138253`)

Coste: `Instantiate` + `AddComponent` + `Init` + `PostInit` + dos recorridos de colliders + `ApplyToEntity`. No hay medida de µs por tipo en esta investigación; `[H]` el reparto exacto. Lo que sí es `[C]`: **P0/P3/P4 no reducen este coste**, solo cambian cuándo se ejecuta (y P4 el orden). `CompleteEntity` no es async; el único trabajo async es la carga de assets.

### 3.5 Sync vs async, dedicado y alcance de P0

| Camino | Entrada | Assets | `CompleteEntity` | ¿Pasa por la cola? |
| --- | --- | --- | --- | --- |
| Síncrono | `EntityFactory.CreateEntity(ecd)` `:138435-138440` | `Start(_isSync:true)` → `LoadSync` inmediato | En la misma llamada (`:138438`) | No |
| Async de cola | `StartCreateEntity` → `CreateEntityAsync` `:138442-138445` | `Start(_isSync:false)`; en cliente async, en dedicado `LoadSync` por `AddTask` | En `EntityAsyncManager.Update` o `EnsureEntity` | Sí |
| Local player | `EntityInstanceAssets.Load` con `isLocalPlayer` | `LoadSync` forzado (`:140723-140728`) | Según el camino | Si viene de `StartCreateEntity`, sí (pero assets ya listos) |

Call sites síncronos relevantes (42 en total; estos son los que importan a la BM y al mundo):

| Línea | Clase.método | Uso |
| --- | --- | --- |
| `:113448` | `AIDirectorBloodMoonParty.SpawnZombie` | Zombi de BM; servidor/host. `:113449` lo mete al mundo. |
| `:524851` | `GameManager` (loot container) | Loot de BM; servidor/host. |
| `:524220` | `GameManager` (item) | Ítems; servidor/host. |
| `:343695`, `:343797` | `World` (falling block/blocks) | Bloques que caen; servidor/host. |
| `:521656`, `:522940` | `GameManager` (player local/remoto) | Spawn de jugadores. |
| `:305695` | `EntitySpawner` | Spawns dinámicos. |
| `:115675`, `:116158` | `AIHordeSpawner`, `AIWanderingHordeSpawner` | Hordas no-BM. |

Consecuencia: en un **dedicado**, todos los spawns de BM/loot/ítems/falling blocks son síncronos y no tocan `EntityAsyncManager`; en **SP/host**, la BM también usa `CreateEntity` síncrono. P0/P3/P4 solo afectan a lo que entra por `StartCreateEntity`: paquetes de spawn de red (cliente de dedicado), `Chunk.SpawnEntityAsync` (carga de chunks/biomas) y `SleeperVolume.Spawn` (host/servidor). En un cliente de dedicado, los zombis de BM llegan por `NetPackageEntitySpawn` y **sí** pasan por la cola. `[C]`

### 3.6 Metadatos disponibles para P4 en el encolado

P4 necesita clasificar el handle al encolar, sin esperar a `CompleteEntity`. En b10:

- `StartCreateEntity` es el único punto de encolado (`:130255`); un postfijo sobre él ve `__result` (`EntityCreateHandle`) y puede leer `handle.op.ec` (público en IL) y `handle.op.ecd`.
- `LoadAssets` ya ha resuelto `ec` y ha reescrito `ecd.entityClass` al id canónico antes de que `StartCreateEntity` retorne (`:138043-138064`). Clasificar con `ecd.entityClass` original puede ser incorrecto si `GetEntityClassWithinMaxTier` cambió la clase; usar `op.ec`.
- `EntityClass` expone `classname` (`Type`), `entityClassName`, `bIsEnemyEntity`, `bIsAnimalEntity`, `prefabPath`, `meshPath`; los ids especiales son `EntityClass.itemClass`, `fallingBlockClass`, `fallingBlocksClass`, `fallingTreeClass`, `playerMaleClass`, `playerFemaleClass` (`:131352-131362`). `EntityLootContainer` se reconoce por `ec.classname` (`typeof(EntityLootContainer)`), no por un id estático.
- `handle.Entity` es null hasta que termina `CompleteEntity` (`:130195`, `:138253`); no sirve para clasificar al encolar. `handle.DebugInfo` hace `ecd.ToString()` y aloca (`:138002`); no usar en el scheduler.
- `requestQueue`/`requestIdMap` no guardan categoría; P4 necesita una estructura lateral (o un handle extendido) y limpiarla en `OnCreateEntityRequestFinalized`/`CompletePendingCreateTasks`. `[C]` para los metadatos; el diseño de la estructura lateral es del ticket 06/09.



## 4. `LoadManager`: quién completa los assets y cuándo

`LoadManager` es `public static` (`:538583`). `LoadTask` (`:538631`) es la base; `WaitForComplete` (`:538667-538671`) hace `CompleteNow()` + `RemoveRequest(this)`. `CompleteNow` es abstracto (`:538674`).

### 4.1 Tareas relevantes

| Tipo | `Load` | `LoadSync` | `Complete` | `CompleteNow` |
| --- | --- | --- | --- | --- |
| `ResourceRequestTask<T>` `:538786` | `Resources.LoadAsync<T>` (`:538823-538828`) | `Resources.Load<T>` + `assetRetrieved` + callback (`:538830-538838`) | exige no pendiente; `request.asset as T` + callback (`:538840-538853`) | si async y no recuperado: warning si `request != null`, `asyncCancelled = true`, `LoadSync()` (`:538855-538871`) |
| `AssetBundleRequestTask<T>` `:538873` | `AssetBundleManager.GetAsync<T>` (`:538917-538929`) | `AssetBundleManager.Get<T>` + callback (`:538931-538950`) | resultado + callback (`:538952-538976`) | warning + `LoadSync()` (`:538978-538994`) |
| `AddressableRequestTask<T>` `:538996` | `Addressables.LoadAssetAsync<T>` (`:539060-539068`) | `WaitForCompletion()` + resultado + callback (`:539070-539092`) | resultado + callback (`:539094-539118`) | si async y no recuperado: `LoadSync()`; **no loguea** (`:539120-539131`) |

`IsDone` en `AssetRequestTask<T>` es `assetRetrieved` (`:538737`); `INTERNAL_IsPending` depende de la operación async (`:538797-538819` para Resource, `:539013-539035` para Addressable, `:538887-538909` para Bundle). `WaitForComplete` de `LoadTask` no sabe si la tarea estaba en `workingList` o en `queuingList`; `RemoveRequest` solo quita de `queuingList` (`:539634-539639`). En la práctica se llama desde `EntityInstanceAssets.WaitForComplete` solo si `!IsDone` (`:140739-140745`), así que normalmente está en cola.

### 4.2 `AddTask` y el dedicado

```csharp
// LoadManager.cs:539806-539825
private static void AddTask(LoadGroup _lg, LoadTask _task)
{
    if (GameManager.IsDedicatedServer)
    {
        _task.LoadSync();
        _lg.DecrementPending();
    }
    else if (_task.Load())
    {
        loadRequests.Add(_task);
    }
    else
    {
        _lg.DecrementPending();
        _task.Complete();
    }
}
```

`addOrExecLoadTask` (`:539784-539804`) hace `IncrementPending` y, si no es `forceLoadSync`/`_loadSync`, llama `AddTask`; si no, `LoadSync`. `GameManager.IsDedicatedServer` (`:520049-520060`) se calcula de los argumentos de arranque. Por eso:

- En dedicado, cualquier `LoadAsset(..., _loadSync:false)` termina en `LoadSync` **inmediato**. `EntityFactory.CreateEntityAsync` en dedicado tiene los assets listos al volver de `StartCreateEntity`; la cola solo difiere el `Instantiate`.
- En cliente, `Resources.LoadAsync`/`Addressables.LoadAssetAsync` arrancan y la tarea se añade a `WorkBatch`. `LoadManager.Update` la completa cuando `INTERNAL_IsPending` es false.
- `WorldStaticData.InitSync` pone `forceLoadSync = true` y `ThreadManager.IsInSyncCoroutine` fuerza `_loadSync` en `LoadAsset` (`:539669-539684`); cualquier creación de entidad en esas ventanas es síncrona. No es la ventana de BM.

### 4.3 Orden de `LoadManager.Update` y `EntityAsyncManager.Update`

`GameManager.gmUpdate` (`:520904`):

```
520922  LoadManager.Update();
520923  assetLoaders.Update();
...
521038  if (!gameStateManager.IsGameStarted()) return;
521043  m_World.entityAsyncManager.Update();
```

`LoadManager.Update` (`:539600-539617`) primero mueve hasta 64 tareas diferidas y luego `loadRequests.DoWork(UpdateRequest)`. `WorkBatch.DoWork` (`:555660-555665`) intercambia listas y ejecuta `workingList.ForEach(_action)`; `UpdateRequest` (`:539619-539632`) hace:

```csharp
if (_request.INTERNAL_IsPending) { _request.Update(); loadRequests.Add(_request); }
else { _request.Complete(); _request.Group.DecrementPending(); }
```

Consecuencia: si un asset termina durante `LoadManager.Update`, su `Complete()` (y el callback que pone `PrefabT`/`Mesh`) ocurre **antes** de `EntityAsyncManager.Update` en el mismo frame. Si termina después, el handle espera al siguiente frame. El presupuesto de P3, si se mide con `Stopwatch` dentro de `Update`, **no incluye** el tiempo de `LoadManager.Update`; el burst de assets y el burst de instanciación son dos cosas distintas.

### 4.4 Qué completa y cuándo

- `LoadManager.Update` completa tareas async cuando la operación subyacente termina; el callback de `EntityInstanceAssets`/`EModelInstanceAssets` corre en ese momento, en el hilo principal.
- `LoadTask.WaitForComplete` completa **a la fuerza**: `CompleteNow` + `RemoveRequest`. `ResourceRequestTask` rehace la carga con `Resources.Load` si había un `ResourceRequest` en vuelo y escribe el warning; `AddressableRequestTask` llama `WaitForCompletion` sobre el handle existente y **no** escribe warning; `AssetBundleRequestTask` rehace la carga síncrona y escribe warning.
- `EntityAsyncManager.EnsureEntity` es el único camino de `World.GetEntity` a `WaitForComplete`; pero no es el único `WaitForComplete` del juego (ver §5.4).

## 5. Grafo de llamadas y puntos de entrada

### 5.1 Grafo principal

```
GameManager.Update (MonoBehaviour.Update, :520898)
└─ gmUpdate (:520904)
   ├─ LoadManager.Update (:520922)
   │  └─ WorkBatch.DoWork → UpdateRequest
   │     ├─ LoadTask.Update (poll async)
   │     └─ LoadTask.Complete → AssetRequestTask.callback
   │        └─ EntityInstanceAssets.OnPrefabLoaded / EModelInstanceAssets.OnMeshLoaded
   ├─ ... (IA, chunks, etc.)
   └─ m_World.entityAsyncManager.Update (:521043)
      └─ try peek requestQueue
         ├─ IsCompleted → Dequeue
         └─ TryComplete (:130206)
            ├─ op.IsLoadingComplete (:138004)
            ├─ op.CompleteEntity (:138072)
            │  ├─ Object.Instantiate + AddComponent + Init + PostInit
            │  └─ ecd.ApplyToEntity
            ├─ onComplete(handle)
            │  ├─ NetPackageEntitySpawn → World.SpawnEntityInWorld(handle.Entity) (:231241-231244)
            │  ├─ Chunk.SpawnEntityAsync → pendingEntityCreateOps.Remove + callback + SpawnEntityInWorld (:311708-311714)
            │  └─ SleeperVolume.Spawn → AddEnemyToWorld (:333932-333938)
            └─ finally OnCreateEntityRequestFinalized (:130306)
               ├─ requestIdMap.Remove(id)
               └─ NetEntityPackageQueue.ProcessPackagesForEntity(id) (:226437)
                  └─ NetPackage.ProcessPackage(world, GameManager.Instance)
                     └─ puede llamar World.GetEntity / StartCreateEntity
```

### 5.2 Entrada de creación async

```
NetPackageEntitySpawn.ProcessPackage (:231223)
└─ World.entityAsyncManager.StartCreateEntity (:231241)

Chunk.SpawnEntityAsync (:311701)
├─ llamado por Chunk.OnLoad (:311618) para entityStubs
└─ llamado por SpawnManagerBiomes (:306466)

SleeperVolume.Spawn (:333915)
└─ StartCreateEntity (:333932)
```

No hay otro `StartCreateEntity` en `Assembly-CSharp`. `World` no encola directamente; solo `Chunk` y `SleeperVolume` lo hacen, además del paquete de red.

Los paquetes se procesan en `ConnectionManager.ProcessPackages` (`:222439-222480`): para cada uno llama `ShouldProcess`; si true, `ProcessPackage`; si false, `HandleSkipped` (que en `NetPackageEntityTargeted` encola en `NetEntityPackageQueue`). `ConnectionManager` es un `MonoBehaviour`; el orden de su `Update` respecto a `GameManager.Update` depende del script execution order de Unity, no está fijado en este código. `[H]` para el orden exacto; `[C]` para el flujo `ShouldProcess → ProcessPackage/HandleSkipped`.

### 5.3 `World.GetEntity`

```csharp
// World.cs:343305-343310
public override Entity GetEntity(int _entityId)
{
    entityAsyncManager?.EnsureEntity(_entityId);       // :343307
    Entities.dict.TryGetValue(_entityId, out var value); // :343308
    return value;                                      // :343309
}
```

`World` empieza en `:340500`; `entityAsyncManager` se construye en el ctor de `World` (`:340951-340952`) junto a `NetEntityPackageQueue`. `GetEntity` es `virtual override` (`WorldBase.GetEntity` es abstracto, `:345960`). `EnsureEntity` se ejecuta **antes** de mirar `Entities`; si el handle está pendiente, fuerza la carga y luego busca. Si el callback no metió la entidad, devuelve null aunque el handle se haya “completado”.

### 5.4 Otros `WaitForComplete` que saltan el presupuesto de P3

| Línea | Contexto | Efecto |
| --- | --- | --- |
| `:130230-130238` | `EntityCreateHandle.WaitForComplete` | Fuerza `CompleteNow` de los assets y `TryComplete`. |
| `:130300` | `EnsureEntity` | Ya descrito; P0/P3 lo pueden desactivar. |
| `:130318-130321` | `CompletePendingCreateTasks` | Drena toda la cola al apagar/limpiar el mundo. |
| `:311658-311667` | `Chunk.OnUnload` | Copia `pendingEntityCreateOps` y hace `WaitForComplete` de cada handle antes de descargar el chunk. |
| `:333281-333293` | `SleeperVolume.CancelPendingSpawns` | `WaitForComplete` + `Destroy(result.Entity.RootTransform)`; si el handle devuelve null, `result.Entity` es null y el `Destroy` puede lanzar. |
| `:333296-333307` | `SleeperVolume.CompletePendingSpawns` | `WaitForComplete` de todos los pendientes. |

Por tanto, la afirmación “`Update` es el único punto de finalización” del ticket 05 **no se cumple en host/SP** con el código vanilla si esas rutas se ejecutan durante la BM. P3 puede dejar handles pendientes y, al descargar un chunk o cancelar un sleeper, `WaitForComplete` los completa fuera del presupuesto. En un **cliente puro** (`World.IsRemote() == true`), `Chunk.OnLoad/OnUnload` están dentro de `if (!_world.IsRemote())` (`:311609-311620`, `:311640-311667`); `SleeperVolume` se tickea desde `World.OnUpdateTick` (`:342378`) y no se verificó si en cliente puro tiene `isSpawning`/`respawnMap` activos. El bypass confirmado es host/SP; `CompletePendingCreateTasks` queda para el apagado. Hay que parchear esas rutas, aceptar el bypass, o demostrar que no ocurren en la ventana medida. `[C]` para las llamadas; `[H]` para la frecuencia real en BM y para el tick de sleeper en cliente.

## 6. Auditoría de llamadores de `World.GetEntity`

### 6.1 Método y recuento

- `grep -c "\.GetEntity("` → **311** llamadas en `Assembly-CSharp.cs` (excluye definiciones/abstractos).
- **192** usan `as` (`GetEntity(...) as EntityX`): el cast a referencia devuelve null sin lanzar; el peligro es desreferenciar después.
- **5** desreferencian en la misma expresión:
  - 2 × `GetEntity(...).name` en `ProjectileManager.AddProjectileItem` (`:549735`, `:549742`).
  - 3 × `(GetEntity(...) as EntityX).Método()`: `:63817` (`ConsoleCmdJunkDrone`), `:151841` (`EntityTurret.InitDynamicSpawn`), `:233792` (`NetPackageNPCQuestList.ProcessPackage`).
- **25** asignan el resultado y lo desreferencian sin comprobar null en las líneas siguientes (tabla 6.2).
- Total identificado: **30**. El resto (281) no muestra una desreferencia directa sin guarda; algunas pasan el resultado a métodos que pueden desreferenciarlo, y los mods no están auditados. La afirmación previa “solo 2 desreferencian en la misma línea” es cierta solo si se cuenta el patrón `GetEntity(...).` literal; **subestima** el riesgo.

### 6.2 Tabla de los 30 puntos inseguros

| Línea | Clase.método | Patrón |
| --- | --- | --- |
| `:549735` | `ProjectileManager.AddProjectileItem` | `GetEntity(...).name` en el nombre del proyectil. |
| `:549742` | `ProjectileManager.AddProjectileItem` | `GetEntity(...).name` en el nombre del proyectil. |
| `:63796` | `ConsoleCmdJunkDrone.Execute` | `as EntityDrone` y `DebugToggleFriendlyFire()` sin guarda. |
| `:63806` | `ConsoleCmdJunkDrone.Execute` | `as EntityDrone` y `DebugToggleDebugCamera()` sin guarda. |
| `:63817` | `ConsoleCmdJunkDrone.Execute` | `(GetEntity(...) as EntityDrone).SetDebugCameraEnabled(...)`. |
| `:63849` | `ConsoleCmdJunkDrone.toggleDebugCam` | `as EntityDrone` y `DebugToggleDebugCamera()` sin guarda. |
| `:63890` | `ConsoleCmdJunkDrone.toggleEnemiesInRange` | `as EntityDrone` y `DebugEnemiesInRange` sin guarda. |
| `:135920` | `EntityDrone.OnCollectLocal` | `as EntityPlayerLocal` y `LocalPlayerUI.GetUIForPlayer(...)` sin guarda. |
| `:141239` | `EntityItem.OnCollectLocal` | `as EntityPlayerLocal` y `obj.inventory` sin guarda. |
| `:151841` | `EntityTurret.InitDynamicSpawn` | `(GetEntity(...) as EntityAlive).AddOwnedEntity(this)`. |
| `:151905` | `EntityTurret.OnCollectLocal` | `as EntityPlayerLocal` y `LocalPlayerUI.GetUIForPlayer(...)` sin guarda. |
| `:155264` | `EntityVehicle.OnCollectLocal` | `as EntityPlayerLocal` y `LocalPlayerUI.GetUIForPlayer(...)` sin guarda. |
| `:232037` | `NetPackageGameEventRequest.ProcessPackage` | `as EntityPlayer`; luego `entityPlayer.Party` en la condición. |
| `:233742` | `NetPackageNPCQuestList.ProcessPackage` | `as EntityPlayer`; `entityPlayer.QuestJournal` sin guarda (rama servidor). |
| `:233748` | `NetPackageNPCQuestList.ProcessPackage` | `as EntityTrader`; `entityTrader.activeQuests` sin guarda (rama servidor). |
| `:233785` | `NetPackageNPCQuestList.ProcessPackage` | `as EntityPlayer`; `entityPlayer2.QuestJournal` sin guarda (rama cliente). |
| `:233792` | `NetPackageNPCQuestList.ProcessPackage` | `(GetEntity(...) as EntityTrader).SetActiveQuests(...)` (rama cliente). |
| `:235719` | `NetPackageQuestEntitySpawn.ProcessPackage` | `as EntityPlayer`; `entityPlayer.PartyGameStage` sin guarda. |
| `:236317` | `NetPackageQuestGotoPoint.ProcessPackage` | `as EntityAlive`; `entityAlive.position` sin guarda. |
| `:236509` | `NetPackageQuestObjectiveUpdate.HandlePlayer` | `as EntityPlayer`; `entityPlayer.GetDistance(...)` sin guarda. |
| `:246992` | `Party.ServerHandleKickParty` | `as EntityPlayer`; `entityPlayer.Party` sin guarda. |
| `:267832` | `QuestActionSpawnEnemy.SpawnQuestEntity` | `player = world.GetEntity(...) as EntityPlayer`; `player.position` sin guarda. |
| `:267921` | `QuestActionSpawnGSEnemy.SpawnQuestEntity` | Igual que el anterior. |
| `:273868` | `ObjectiveRandomGoto.CalculateRandomPoint` | `as EntityAlive`; `entityAlive.position` sin guarda. |
| `:273935` | `ObjectiveRandomGoto.CalculateRandomPositionFromFlatAreas` | `as EntityAlive`; `entityAlive.position` sin guarda. |
| `:280038` | `QuestEventManager.SetupActivateForMP` | `as EntityPlayer`; si es null, el `else` usa `entityPlayer2.entityId`. |
| `:280113` | `QuestEventManager.HandleContainerPositions` | `as EntityPlayer`; si es null, el `else` usa `entityPlayer.entityId`. |
| `:280130` | `QuestEventManager.HandleContainerPositions` | Igual, dentro del bucle de compartidos. |
| `:457704` | `XUiC_PlayersListEntry.oniconPartyIconPress` | `as EntityPlayer`; `entityPlayer2.partyInvites` sin guarda. |
| `:523145` | `GameManager.PlayerDisconnected` | `(EntityPlayer)m_World.GetEntity(...)`; `entityPlayer.EntityName` sin guarda. |

### 6.3 Lectura de riesgo

- **Cliente / BM:** los más críticos son `ProjectileManager.AddProjectileItem` (cada proyectil con dueño pendiente), `EntityItem/Drone/Turret/Vehicle.OnCollectLocal` (recoger loot/vehículo/turreta), y los `NetPackage*` que corren en cliente (`NetPackageQuestObjectiveUpdate.HandlePlayer`, la rama cliente de `NetPackageNPCQuestList`, `NetPackageQuestGotoPoint`). P3 puede devolver null para un id pendiente y convertir esos caminos en `NullReferenceException` dentro de `Update`/procesado de paquetes.
- **Servidor/host:** `Party.ServerHandleKickParty`, `QuestActionSpawn*`, `QuestEventManager.*`, `GameManager.PlayerDisconnected`, `NetPackageGameEventRequest` y `NetPackageQuestEntitySpawn` son rutas de servidor. En un dedicado no se parchea P3; en SP/host sí corre el código de servidor y la cola se usa para chunk/bioma/sleeper, así que un null sigue siendo posible.
- **`NetPackageEntityTargeted`:** mitiga parte del riesgo porque difiere los paquetes de una entidad pendiente (`ShouldProcess`, `:231502-231517`; `HandleSkipped`, `:231519-231523`). Pero si `EnsureEntity` saca el id del mapa antes de que el callback meta la entidad en el mundo, o si el handle se completa sin entidad, `IsEntityPending` ya es false y los paquetes se procesan con `GetEntity` null.
- **No auditado:** llamadas que pasan el resultado a otro método que lo desreferencia; llamadas desde otros ensamblados/mods; bucles con null checks fuera de la ventana de 12 líneas. La lista de 30 es un **mínimo estático**, no una garantía.

## 7. Restricciones Harmony en Mono (b10)

### 7.1 Visibilidad y tipos

El IL de b10 está publicizado. Verificado también con `monodis` sobre la DLL instalada, no solo sobre el `.il` de respaldo. Hechos verificados:

- `EntityAsyncManager` es `.class public` (`assembly-csharp.il:454506`); `EntityCreateHandle` es `.class nested public` (`:454807`); `CreateEntityOperation` es `.class nested public` (`:478969`).
- `requestQueue` y `requestIdMap` son `.field public` (`:454509`, `:454512`); `netEntityPackageQueue` es `public initonly` (`:454515`).
- `EntityCreateHandle.manager` y `.op` son `public initonly`; `onComplete` es `public`; `IsCompleted` tiene getter y setter públicos (`:454807-454900`).
- `CreateEntityOperation.entity`, `ecd`, `ec`, `isPlayer`, `isLocalPlayer`, `entityInstanceAssets`, `eModelInstanceAssets` son `public` en IL (`:478969-478995`).
- `LoadManager` y sus clases anidadas son `public`; `LoadTask.CompleteNow` es `public virtual abstract` en IL (`:1944368`), y los overrides son `public virtual` (`:1944868`, `:1945131`, `:1945481`).

Por tanto, en b10 **no hace falta `AccessTools` para acceder a los miembros relevantes**: se puede compilar contra los tipos públicos. La frase del ticket 09 (“`EntityAsyncManager` es privado”) describe una decompilación con anotaciones `[PublicizedFrom(Private)]`, no el IL real. El riesgo no es acceso, es que un update del juego cambie la firma o deje de publicizar; el `Prepare`/fail-closed sigue siendo obligatorio.

### 7.2 `virtual`, prefijos y `return false`

| Objetivo | Flags IL | ¿Prefijo que devuelve false? |
| --- | --- | --- |
| `EntityAsyncManager.Update` | `public hidebysig instance`, **no virtual** (`:454587`) | Sí; es `void`, no necesita `__result`. |
| `EntityAsyncManager.EnsureEntity` | `public hidebysig instance`, no virtual (`:454650`) | Sí; `void`. |
| `EntityCreateHandle.TryComplete` | `public hidebysig instance`, no virtual (`:454917`) | Sí; es `bool`, hay que asignar `__result` antes de devolver false. |
| `CreateEntityOperation.CompleteEntity` | `public hidebysig instance`, no virtual | Sí; `void`. |
| `World.GetEntity` | `public virtual hidebysig instance` (`:1221923`) | Sí; devuelve `Entity`; hay que asignar `__result`. |
| `LoadTask.WaitForComplete` | `public hidebysig instance`, no virtual | Sí; `void`. |
| `ResourceRequestTask<T>.CompleteNow` | `public virtual hidebysig instance` (`:1944868`) | Sí; `void`; parchear la instanciación cerrada. |
| `AddressableRequestTask<T>.CompleteNow` | `public virtual` (`:1945481`) | Ídem. |
| `AssetBundleRequestTask<T>.CompleteNow` | `public virtual` (`:1945131`) | Ídem. |

`Update` y `EnsureEntity` no son virtuales: no se pueden sobrescribir; Harmony es la única vía. `World.GetEntity` sí es virtual, pero parchearlo afecta a 311 llamadas; para P3 basta con `EnsureEntity` si se quiere el mismo efecto (devolver null sin forzar).

### 7.3 Campos `readonly`

- `EntityAsyncManager.netEntityPackageQueue`, `EntityCreateHandle.manager`, `EntityCreateHandle.op` son `initonly`: se pueden leer, no escribir sin `unsafe`/reflection; no hace falta escribirlos.
- `requestQueue` y `requestIdMap` **no** son readonly; se pueden reemplazar, pero si se reemplaza una referencia hay que asegurarse de que `StartCreateEntity`, `Update`, `EnsureEntity`, `OnCreateEntityRequestFinalized` y `CompletePendingCreateTasks` usan la misma. `Update` y `EnsureEntity` leen los campos directamente; un reemplazo parcial deja el mapa y la cola desincronizados.
- `EntityClass.itemClass`, `fallingBlockClass`, `fallingBlocksClass`, `fallingTreeClass`, `playerMaleClass`, `playerFemaleClass` son `public static readonly int` (`:131352-131362`); solo lectura.

### 7.4 Genéricos

- `LoadManager.LoadAsset<T>`, `LoadAssetFromResources<T>`, `LoadAssetFromAddressables<T>` y las clases `ResourceRequestTask<T>`, `AssetBundleRequestTask<T>`, `AddressableRequestTask<T>`, `AssetRequestTask<T>` son genéricos.
- Harmony no parchea “la definición abierta” de forma fiable; se parchea la **instanciación cerrada** que usa el juego: `ResourceRequestTask<GameObject>`, `ResourceRequestTask<Material>`, `AddressableRequestTask<GameObject>`, `AddressableRequestTask<Material>`, `AssetBundleRequestTask<GameObject>`, etc. `AccessTools.Method(typeof(ResourceRequestTask<GameObject>), "CompleteNow")` es el patrón; hay que enumerar las que existan en el binario/mod.
- `EntityAsyncManager`, `EntityCreateHandle`, `CreateEntityOperation` y `World.GetEntity` no son genéricos: parcheo directo.

### 7.5 Inlining

- `Update` (60 bytes IL), `EnsureEntity` (64), `TryComplete` (91), `World.GetEntity` (40, virtual) y `CompleteEntity` (cientos de bytes) están por encima del umbral típico de inlining del JIT; es razonable parchearlos, pero **no hay garantía** sin probarlo en la build. `[H]`
- Los getters pequeños (`IsCompleted` 7 bytes, `Id` 12, `Entity` 12) pueden inlinarse; **no parchear getters** para medir o cambiar comportamiento. Medir en `Update`/`TryComplete`/`CompleteEntity`.
- Harmony aplica el detour a la entrada del método; si un llamador ya fue JIT-compilado con el método inlineado antes del parche, el parche no afecta a ese call site. Cargar el mod antes de que `GameManager.gmUpdate` se JIT-compile reduce el riesgo; verificar con el log de Harmony. `[H]`

### 7.6 `AccessTools`, prioridad y unpatch

- Con b10 publicizado, `AccessTools` solo es necesario para resistencia a cambios o para miembros que dejen de ser públicos. `AccessTools.FieldRefAccess<T, TField>` cachea un delegate y no alloca por llamada; `Traverse` crea objetos y boxea, **no usar en `Update`**.
- Resolver `MethodInfo`/`FieldInfo` una vez en el arranque; no llamar `AccessTools.Method` por frame.
- `Harmony.Patch` con `[HarmonyPatch(typeof(EntityAsyncManager), nameof(EntityAsyncManager.Update))]` y un `Prepare` que devuelva false si el target no existe: fail-closed.
- Prioridad: usar `Priority.First` si se quiere ejecutar antes que otros prefijos; la semántica exacta de “un prefijo devuelve false y se saltan los siguientes” depende de la versión de Harmony que empaquete el mod. Verificarlo con la versión incluida. `[H]`
- Unpatch: guardar el `MethodInfo` original y el `Harmony` id; `Unpatch(original, patchMethod)` o `UnpatchAll(id)` al desactivar. La release 1.0.0 no tiene hot reload (ticket 09/11), pero el unpatch es la salida limpia si una capa falla o se apaga.
- No parchear `Update` con un transpiler salvo necesidad: un prefijo que reemplaza el método es más fácil de auditar y de fail-closed. Un transpiler sobre IL de Mono puede romperse con el JIT y con otros mods. `[H]`

## 8. Contadores, `PerformanceProfiler`/`pp` y logging

### 8.1 Qué es barato y qué no

| Lectura | Coste | Nota |
| --- | --- | --- |
| `requestQueue.Count` | O(1), sin allocación | `Queue<T>.Count` lee `_size`. Campo público en b10. |
| `requestIdMap.Count` | O(1), sin allocación | `Dictionary<TKey,TValue>.Count`. |
| `handle.IsCompleted` / `handle.Id` / `handle.Entity` | O(1), sin allocación | Getters; no parchear por inlining. |
| `handle.op.IsLoadingComplete` | O(1), sin allocación | Dos propiedades; no fuerza nada. |
| `requestIdMap.TryGetValue` / `IsEntityPending(id)` | O(1), sin allocación | `IsEntityPending` es la vía barata para saber si un id está pendiente. |
| `handle.DebugInfo` | **allocación** | `ecd.ToString()` (`:138002`); no usar por frame. |
| `EnsureEntity` warning | **allocación** | Concatenación + `Log.Warning` (`:130298-130300`); una por forzado. |
| `CompletePendingCreateTasks` log | allocación | Solo apagado; aceptable. |
| `requestQueue.ToArray()` / LINQ / `new List` | allocación | Evitar en `Update`; usar `Count` y `TryPeek`. |
| `foreach` sobre `Queue<T>`/`Dictionary` | sin heap en el enumerador struct, pero no mutar durante la iteración | No es una pasada estable si el callback encola. |
| `Stopwatch` reutilizado | sin allocación por frame | `Restart()`, `Elapsed.TotalMilliseconds`; crear uno estático. |
| `Time.realtimeSinceStartupAsDouble` | sin allocación | Alternativa para timestamps. |
| `DateTime.Now` | allocación/conversión | Evitar en caliente. |
| `GC.GetTotalMemory(false)` / `GetRSS` | coste no trivial | `PerformanceProfiler.CaptureFrameTime` ya los lee cada frame; no duplicar. |

### 8.2 `PerformanceProfiler` y `pp`

- `PerformanceProfiler` es `public static` (`:607623`). API pública relevante: `StartCapture` (`:607919`), `StopCapture` (`:607953`), `IsCapturing` (`:608016`), `GetLastFrameTime` (`:608026`), `GetCurrentFrameCount` (`:608021`), `GetLastRunSpikeEvents` (`:608011`), eventos `OnRunComplete`/`OnSessionComplete`.
- `CaptureFrameTime` (`:608047-608090`) llena `FrameInfo` con: memoria de texturas, `gcHeapMemoryMB`, `rssMemoryMB`, `chunkCount`, `displayedChunkObjects`, `enemyCount`, `entityCount`, `entityInstanceCount`, `itemCount`, `timeSinceLevelLoadMin`. **No hay `requestQueue.Count` ni `requestIdMap.Count`**.
- El CSV de `pp` (`SaveRawData`, `:608374-608391`) tiene columnas fijas; no se pueden añadir contadores sin parchear `FrameInfo`/`CaptureFrameTime`/`SaveRawData`. `FrameInfo` es un struct compilado; no se puede extender en runtime.
- `pp` es un comando de cliente (`ConsoleCmdPerformanceProfiler`, `:66516-66527`): `pp` alterna, `pp start [fps]`, `pp stop`. `DefaultPermissionLevel` 1000; `AllowedDeviceTypesClient` incluye Linux. El argumento es el FPS objetivo, no la duración.
- `pp` ya añade overhead (List de frame times, `GC.GetTotalMemory`, RSS, texturas, `GameStats`). El protocolo de medición exige el mismo `pp` en todos los brazos y no compararlo con capturas sin `pp` (`docs/protocolo-medicion.md`).
- Para correlacionar contadores de cola con `pp`, lo más limpio es un CSV/log propio con `Time.frameCount` + `Time.realtimeSinceStartupAsDouble` y las mismas marcas de start/stop; o un postfix de `CaptureFrameTime` que escriba a un side stream. **No** es un API de métricas: cualquier integración directa exige parchear código de `PerformanceProfiler`. `[C]` para la ausencia de campos; `[H]` para el coste exacto del side stream.

### 8.3 Logging

- `Log.Out`/`Log.Warning` formatean y allocan; usarlos a 1 Hz, en cambios de estado o al cerrar la captura, nunca por frame.
- El warning de `EnsureEntity` es útil para verificar P0/P3 (debe desaparecer si `EnsureEntity` deja de esperar), pero no debe quedar en la ruta caliente de P3. Si se mantiene para diagnóstico, rate-limit o contador.
- `CompletePendingCreateTasks` ya loguea `completing {count} pending create tasks`; es una buena señal de apagado, no de frame.
- Para el log de diagnóstico, un formato estable tipo `[BMPERF] q=… m=… done=… forced=… p50=… p99=…` una vez por segundo es suficiente; el `pp` cubre frame time.

## 9. Tabla candidata de parches

No es una decisión de implementación; es la superficie que el ticket 09/11 puede usar.

Los parches de menor riesgo son los **postfijos de medición** que no cambian el contrato: `StartCreateEntity` (captura de `__result`), `TryComplete` (p50/p99), `CompleteEntity` (coste) y `CompleteNow` (sync loads). Los que cambian comportamiento son `Update` y `EnsureEntity`; deben preservar: (a) un `CompleteEntity` y un callback como máximo por handle, (b) `OnCreateEntityRequestFinalized` exactamente una vez, (c) la rama `IsCompleted` para handles completados fuera de `Update`, (d) la propagación de excepciones, y (e) la consistencia `requestIdMap`/`requestQueue`. `[C]` para el contrato; el diseño del scheduler es del ticket 02/05/06.

| Objetivo | Línea / firma | Tipo de parche | Para qué | Riesgo / nota |
| --- | --- | --- | --- | --- |
| `EntityAsyncManager.Update` | `:130267`, `public void Update()` | Prefijo que devuelve false (reemplazo) | P0: drenar todos los listos; P3: presupuesto; P4: round-robin | No virtual; un solo call site; conservar la rama `IsCompleted`, el `finally` y la propagación de excepciones. |
| `EntityAsyncManager.EnsureEntity` | `:130295`, `public void EnsureEntity(int)` | Prefijo que devuelve false | P0: `TryComplete` sin esperar; P3: no completar ni esperar | Único call site `World.GetEntity`; no sacar el id del mapa si no se completa. |
| `EntityCreateHandle.TryComplete` | `:130206`, `public bool TryComplete()` | Postfijo (medición) o prefijo con `__result` | Medir p50/p99 por handle y por tipo; contar completados | No virtual; si se reemplaza, replicar `finally` y el orden `IsCompleted` → `CompleteEntity` → callback. |
| `EntityFactory.CreateEntityOperation.CompleteEntity` | `:138072`, `public void CompleteEntity()` | Prefijo/postfijo de medición | Coste de `Instantiate`/`Init` por tipo; p99 real | No virtual; no cambiar el comportamiento; las excepciones no deben tragarse. |
| `EntityFactory.CreateEntityOperation.Start` / `LoadAssets` | `:138021`, `:138043` | Postfijo | Contar primeras cargas y clasificar `op.ec` | `Start` es static; `LoadAssets` es publicized; `op.ec` ya está resuelto al volver. |
| `EntityAsyncManager.StartCreateEntity` | `:130255` | Postfijo | P4: capturar `__result` y clasificar por `op.ec`; contadores de llegada | Único punto de encolado; si `TryAdd` lanza, el postfijo puede no ejecutarse; no cambiar la excepción. |
| `World.GetEntity` | `:343305`, `public override Entity` | Prefijo con `__result` (opcional) | Devolver null sin llamar a `EnsureEntity` | Virtual; 311 callers; más superficie que parchear `EnsureEntity`; no necesario si `EnsureEntity` ya es no-op. |
| `LoadTask.WaitForComplete` | `:538667` | Prefijo/postfijo | Contar forzados totales y tiempos | No genérico; incluye tareas que no son de entidad; hay que filtrar por tipo. |
| `ResourceRequestTask<T>.CompleteNow` | `:538855` | Prefijo/postfijo | Contar sync loads de Resources y warning | Genérico; parchear `ResourceRequestTask<GameObject>` y `<Material>` (y las que use el mod). |
| `AssetBundleRequestTask<T>.CompleteNow` | `:538978` | Prefijo/postfijo | Contar sync loads de bundles | Genérico; ídem. |
| `AddressableRequestTask<T>.CompleteNow` | `:539120` | Prefijo/postfijo | Contar sync loads de Addressables (no loguean) | Genérico; ídem. |
| `LoadManager.Update` | `:539600` | Prefijo/postfijo | Medir el tiempo de carga antes de la cola | Método grande; el coste del parche es bajo, pero no es el objetivo de P0. |
| `PerformanceProfiler.CaptureFrameTime` | `:608047` | Postfijo | Correlacionar contadores de cola con frame time | `public static`; `FrameInfo` fijo; escribir side stream; overhead. |

## 10. Impacto de P0/P3/P4 en los call sites y colas auxiliares

| Estructura / ruta | Línea | P0 | P3 | P4 |
| --- | --- | --- | --- | --- |
| `requestQueue` / `requestIdMap` | `:130240-130245` | Drena todos los listos; los handles nuevos de la pasada pueden esperar al siguiente frame si se congela el count. | Presupuesto; puede dejar pendientes y crecer la cola. | Colas por categoría; solo orden. |
| `NetPackageEntitySpawn` | `:231223-231244` | El callback `SpawnEntityInWorld` corre antes. | Se retrasa; los paquetes dirigidos a esa entidad quedan en `NetEntityPackageQueue`. | Orden de spawn entre categorías. |
| `Chunk.SpawnEntityAsync` | `:311701-311715`; caller `:311618`, `:306466` | El callback y `pendingEntityCreateOps.Remove` corren antes. | Solo host/SP: `Chunk.OnUnload` (`:311658-311667`) puede forzar `WaitForComplete` y saltar el presupuesto; en cliente puro el bloque está bajo `!IsRemote()`. | Orden; el set no cambia. |
| `SleeperVolume.Spawn` | `:333915-333940` | `AddEnemyToWorld` corre antes. | En host/SP, `CancelPendingSpawns` (`:333281`) / `CompletePendingSpawns` (`:333296`) pueden forzar; `pendingSpawnMap` sigue conteniendo ids completados hasta `Despawn`/`Reset`. En cliente no se verificó si el tick de sleeper tiene spawns activos. | Orden; el `pendingSpawnMap` no cambia. |
| `World.GetEntity` | `:343305-343309` | Puede completar si ya cargó; null si no. | Null mientras el handle siga pendiente. | Sin cambio directo. |
| `NetPackageEntityTargeted.ShouldProcess` | `:231502-231517` | `IsEntityPending` puede pasar a false antes; los paquetes se procesan antes. | `IsEntityPending` sigue true más tiempo; los paquetes se acumulan (`HandleSkipped`, `:231519`). | Sin cambio. |
| `World.Cleanup` / `SaveAndCleanupWorld` | `:341191`, `:522044` | Drenan todo; bypass de P0. | Drenan todo; bypass del presupuesto. | Sin cambio. |
| `EntityFactory.CreateEntity` síncrono | `:138435-138440`; BM `:113448`, loot `:524851`, item `:524220`, falling `:343695/:343797` | No afectado. | No afectado. | No afectado. |

## 11. Riesgos específicos de b10 y diferencias con la documentación previa

1. **Ensamblado publicizado.** En b10 los campos y métodos relevantes son públicos en IL. El ticket 09 dice “`EntityAsyncManager` es privado; `AccessTools` puede fallar”; eso no es cierto para b10. El riesgo real es que un update deje de publicizar o cambie la firma. `[C]`
2. **No hay `EntityCreateHandle.CompleteNow`.** La documentación previa habla de `CompleteNow` en el contexto de `LoadTask`; el handle solo tiene `TryComplete` y `WaitForComplete`. Buscar un método inexistente en el handle es un fallo de implementación probable. `[C]`
3. **La auditoría de `GetEntity` está subestimada.** “Solo 2 desreferencian en la misma línea” cuenta el patrón `GetEntity(...).`; hay 5 desreferencias directas (incluyendo `(GetEntity(...) as T).`) y 25 asignaciones sin guarda. Total 30. `[C]`
4. **`Update` tiene la rama `IsCompleted`.** Un reemplazo que solo haga `TryPeek` + `TryComplete` sin comprobar `IsCompleted` puede quedar atrapado en un handle ya completado que sigue en la cola (por `EnsureEntity`) o reencolarlo indefinidamente. `[C]`
5. **`TryComplete` marca completado antes de trabajar.** Un fallo en `CompleteEntity` o en el callback deja `IsCompleted = true`, mapa limpio y cola con un handle que se descarta en la siguiente pasada. P0, al drenar más, aumenta la exposición a este patrón. `[C]`
6. **`CompleteEntity` puede terminar sin entidad.** Clase desconocida (`ec == null` → `IsLoadingComplete` true → NRE en `CompleteEntity`), assets no exitosos (return con log), `spawnerSource == Delete` (Destroy y return), `AddComponent` null. El callback se invoca igual con `Entity == null`; `Chunk.SpawnEntityAsync` puede reventar en su callback. `[C]`
7. **`EnsureEntity` saca del mapa pero no de la cola.** `IsEntityPending` puede devolver false mientras el handle sigue en `requestQueue`; `Update` lo descarta por `IsCompleted`. Los contadores `requestQueue.Count` y `requestIdMap.Count` pueden diferir entre frames; no asumir igualdad salvo tras un `Update` completo. `[C]`
8. **P3 “solo `Update` completa” no es cierto en host/SP.** `Chunk.OnUnload`, `SleeperVolume.CancelPendingSpawns/CompletePendingSpawns`, `CompletePendingCreateTasks` y el propio `EnsureEntity` llaman `WaitForComplete`. Si P3 no los toca, el presupuesto se puede saltar en descargas de chunk, cancelaciones de sleeper y apagado. En cliente puro, `Chunk.OnUnload` está bajo `!IsRemote`; `SleeperVolume` se tickea en `World.OnUpdateTick` y no se verificó si puede forzar en cliente. El riesgo confirmado es host/SP o mods que encole por esas rutas. `[C]`
9. **`LoadManager.Update` va antes de `EntityAsyncManager.Update`.** Un asset completado en `LoadManager.Update` está listo para el `Update` de la cola en el mismo frame; el presupuesto de P3 no incluye ese trabajo. `[C]`
10. **Dedicado: `AddTask` fuerza `LoadSync`.** La cola del dedicado no tiene carga async; solo difiere el `Instantiate`. Los spawns de BM del dedicado/host usan `EntityFactory.CreateEntity` síncrono y **no pasan por la cola**. P0/P3/P4 no cambian la BM de un dedicado ni la de SP/host en la parte de spawn de BM. `[C]`
11. **La capacidad 64 no es un tope.** `requestQueue` y `requestIdMap` crecen; P3 puede hacer crecer la cola si la finalización va por debajo de la llegada. `[C]`
12. **`StartCreateEntity` duplicado carga assets antes de lanzar.** El `TryAdd` falla después de `CreateEntityAsync`; el `op` no se encola ni se libera. No es un camino normal, pero P4/medición no debe provocar duplicados. `[C]`
13. **`NetPackageEntityTargeted` difiere paquetes.** `ShouldProcess` encola el paquete si hay paquetes pendientes o el id está pendiente; `HandleSkipped` lo guarda. P3 alarga la ventana y puede hacer crecer `NetEntityPackageQueue`. `OnCreateEntityRequestFinalized` procesa los paquetes en el `finally`, después del callback. `[C]`
14. **`pp` no tiene métricas de cola.** Su CSV no incluye `requestQueue.Count` ni `requestIdMap.Count`; integrarlas exige parchear `CaptureFrameTime`/`SaveRawData` o un log propio. `[C]`
15. **Las líneas de la documentación previa no son las de b10.** Los documentos anteriores citan `EntityAsyncManager.cs:99-116`, `World.cs:2819-2824`, etc., de una decompilación por archivos. En este documento se usan las líneas del archivo único de b10; no mezclarlas. `[C]`

## 12. Hechos vs incógnitas

### Hechos verificados `[C]`

1. `EntityAsyncManager.Update` solo procesa la cabeza y hace `break` si no está lista (`:130267-130284`); un único call site en `GameManager.gmUpdate` (`:521043`).
2. `EnsureEntity` espera (`WaitForComplete`) y elimina el id del mapa, pero no de la cola (`:130295-130304`); solo lo llama `World.GetEntity` (`:343307`).
3. Hay tres call sites de `StartCreateEntity` (`:231241`, `:311708`, `:333932`) y 42 de `EntityFactory.CreateEntity` síncrono; la BM del servidor/host usa el síncrono (`:113448`).
4. `TryComplete` marca `IsCompleted` antes de `CompleteEntity`; el `finally` saca el mapa y procesa paquetes; no hay reintento si algo lanza (`:130206-130228`).
5. `Update` tiene una rama `IsCompleted` que descarta handles completados externamente (`:130270-130275`); sin ella, `EnsureEntity` dejaría handles completados en la cola.
6. `EntityCreateHandle` no tiene `CompleteNow`; `CompleteNow` está en `LoadTask` y sus derivados (`:538674`, `:538855`, `:538978`, `:539120`).
7. En b10 el ensamblado está publicizado: `EntityAsyncManager`/`EntityCreateHandle`/`CreateEntityOperation` y sus campos relevantes son públicos en IL.
8. `LoadManager.Update` corre antes de `EntityAsyncManager.Update` (`:520922` vs `:521043`); en dedicado `AddTask` hace `LoadSync` (`:539806-539812`).
9. `World.GetEntity` tiene 311 llamadas; 5 desreferencias directas y 25 asignaciones sin guarda identificadas (30 total).
10. P3 “solo `Update` completa” no se cumple en host/SP con las rutas de `WaitForComplete` de chunk/sleeper/apagado; en cliente puro `Chunk` está guardado por `IsRemote` y el tick de `SleeperVolume` no se verificó.
11. `PerformanceProfiler.FrameInfo`/CSV no incluye contadores de cola; `pp` es captura de frame time, no un sink de métricas.
12. `requestQueue.Count`/`requestIdMap.Count` son O(1) y sin allocación; `DebugInfo` y el warning de `EnsureEntity` allocan.

### Incógnitas `[H]`

1. Coste real (µs/p99) de `CompleteEntity` por tipo de entidad en b10; no hay captura de `pp` en esta investigación.
2. Frecuencia real de los 30 nulls inseguros durante una BM; no se ejecutó el juego.
3. Mods de los 26 que parchean `Update`, `EnsureEntity`, `StartCreateEntity` o `CompleteEntity`; no se auditó el conjunto de mods.
4. Versión exacta de Harmony que empaqueta el mod y su comportamiento con prefijos de prioridad, genéricos cerrados y `return false`; no se probó.
5. Inlining real de `Update`/`EnsureEntity`/`TryComplete` en el JIT de esta build; el análisis es estático.
6. Ciclo de vida completo de `SleeperVolume.pendingSpawnMap`: no se vio un `Remove` de ids completados fuera de `CancelPendingSpawns`/`CompletePendingSpawns`/`Despawn`; el efecto en la detección de sleepers no se trazó por completo.
7. Rol real (cliente/servidor/host) de cada `NetPackage` con `PackageDirection` por defecto `Both`; no se instrumentó.
8. Comportamiento exacto de Unity si `CompleteEntity` lanza a mitad de `Instantiate`/`AddComponent` (objeto parcial, componentes huérfanos); no se probó.
9. Overhead de `pp` en esta build y su impacto en el 1% low; el protocolo exige medirlo, no se midió aquí.
10. Llamadas a `World.GetEntity` desde otros ensamblados (mods, `Assembly-CSharp-firstpass`) y desreferencias indirectas; fuera del alcance de esta auditoría.

## 13. Índice de líneas

| Símbolo | Línea |
| --- | --- |
| `EntityAsyncManager` | `:130173` |
| `EntityCreateHandle` | `:130175` |
| `requestQueue` / `requestIdMap` | `:130240-130245` |
| `EntityAsyncManager..ctor` | `:130250` |
| `StartCreateEntity` | `:130255` |
| `Update` | `:130267` |
| `IsEntityPending` | `:130286` |
| `EnsureEntity` | `:130295` |
| `OnCreateEntityRequestFinalized` | `:130306` |
| `CompletePendingCreateTasks` | `:130312` |
| `EntityCreateHandle.TryComplete` | `:130206` |
| `EntityCreateHandle.WaitForComplete` | `:130230` |
| `EntityFactory` | `:137976` |
| `CreateEntityOperation` | `:137978` |
| `IsLoadingComplete` | `:138004` |
| `CreateEntityOperation.Start` | `:138021` |
| `LoadAssets` | `:138043` |
| `CompleteEntity` | `:138072-138253` |
| `EntityFactory.CreateEntity` | `:138435` |
| `EntityFactory.CreateEntityAsync` | `:138442` |
| `EntityInstanceAssets` | `:140691` |
| `EntityInstanceAssets.Load` | `:140721` |
| `EModelInstanceAssets` | `:107514` |
| `EModelInstanceAssets.Load` | `:107565` |
| `LoadManager` | `:538583` |
| `LoadTask` / `WaitForComplete` | `:538631`, `:538667` |
| `ResourceRequestTask<T>` | `:538786` |
| `AssetBundleRequestTask<T>` | `:538873` |
| `AddressableRequestTask<T>` | `:538996` |
| `LoadManager.Update` | `:539600` |
| `LoadManager.AddTask` | `:539806` |
| `WorkBatch` | `:555624` |
| `NetEntityPackageQueue` | `:226409` |
| `ProcessPackagesForEntity` | `:226437` |
| `NetPackageEntitySpawn` | `:231197` |
| `ConnectionManager.ProcessPackages` | `:222439` |
| `NetPackageEntityTargeted.ShouldProcess` | `:231502` |
| `NetPackageEntityTargeted.HandleSkipped` | `:231519` |
| `Chunk` / `OnLoad` / `OnUnload` / `SpawnEntityAsync` | `:308354`, `:311609`, `:311640`, `:311701` |
| `SleeperVolume` / `Tick` / `Spawn` | `:332779`, `:333160`, `:333915` |
| `SleeperVolume.Cancel/CompletePendingSpawns` | `:333281`, `:333296` |
| `World` / `entityAsyncManager` / ctor | `:340500`, `:340596`, `:340952` |
| `World.GetEntity` | `:343305` |
| `World.OnUpdateTick` → `TickSleeperVolumes` | `:342315`, `:342378` |
| `WorldBase.GetEntity` (abstracto) | `:345960` |
| `GameManager.Update` / `gmUpdate` | `:520898`, `:520904` |
| `LoadManager.Update` call | `:520922` |
| `EntityAsyncManager.Update` call | `:521043` |
| `GameManager.SaveAndCleanupWorld` | `:522041` |
| `World.Cleanup` → `entityAsyncManager.Cleanup` | `:341191` |
| `AIDirectorBloodMoonParty.SpawnZombie` | `:113430`, `CreateEntity` `:113448` |
| `PerformanceProfiler` | `:607623` |
| `PerformanceProfiler.CaptureFrameTime` | `:608047` |
| `ConsoleCmdPerformanceProfiler` / `pp` | `:66516`, `:66527` |
| `EntityClass` IDs de clase | `:131352-131362` |
| `DataLoader.ParseDataPathIdentifier` | `:573553` |

---

**Cierre.** Este documento no cambia código, saves ni la instalación. El `Status` del ticket queda como está. La verificación de comportamiento en runtime (Harmony, nulls, coste de `CompleteEntity`, overhead de `pp`) queda como incógnita `[H]` y debe resolverse en la implementación/medición, no aquí.
