# Carga de assets de entidades en servidor dedicado

**Ticket:** `.scratch/bloodmoon-perf/issues/01-carga-assets-dedicado.md`  
**Juego:** 7 Days to Die V3.4.0 (b10), Unity 2022.3.62f2, Mono, LinuxPlayer 64-bit  
**Fecha:** 30 de noviembre de 2026  
**Fuente principal:** decompilación de `Assembly-CSharp.dll` en `/tmp/opencode/7dtd-src` (3.378 archivos `.cs`). Las referencias `Archivo.cs:línea` corresponden a esa decompilación.  
**Estado:** investigación cerrada; no se implementa nada.

**Niveles de evidencia**

| Nivel | Significado |
|---|---|
| **[C]** | Verificado en código, XML, catálogo, bundle o log. |
| **[H]** | Hipótesis o inferencia; requiere medición. |
| **[E]** | Documentación externa (Unity/Addressables). |

---

## 0. Resumen para decidir

1. **En un servidor dedicado el pipeline del juego no es asíncrono.** `LoadManager.AddTask` comprueba `GameManager.IsDedicatedServer` y ejecuta `LoadSync()` para *cualquier* tarea, aunque el llamador pida carga asíncrona (`LoadManager.cs:1232-1240`). Los spawns de la Luna de Sangre, loot, falling blocks e ítems usan además `EntityFactory.CreateEntity`, que pasa `_isSync: true` (`EntityFactory.cs:466-471`). El `EntityAsyncManager` existe, pero en dedicado no aporta asincronía: solo puede retrasar el `CompleteEntity` (el `Instantiate`) al siguiente `GameManager.Update` (`GameManager.cs:1476`).
2. **Cada spawn de zombi de BM carga un prefab de Resources pequeño y un prefab de Addressables del personaje.** El prefab común es `Prefabs/prefabEntityZ` (3 GameObjects: raíz, `GameObject`, `Physics` con cápsula). La parte pesada es la malla `@:Entities/Zombies/<Personaje>/<Variante>.prefab`, que vive en un bundle por personaje (10–42 MB cada uno). En la ventana de BM analizada aparecen **47 clases de zombi, 33 mallas distintas y 408 spawns pendientes**; las 33 mallas se agrupan en **22 bundles de personaje que suman 508 MiB en disco**.
3. **El loot container es el activo más desproporcionado.** Su prefab `Prefabs/prefabEntityBackpack` es pequeño, pero su malla `@:Entities/LootContainers/zpackPrefab.prefab` (y las variantes azul/roja/dorada) está en `automatic_assets_entities/lootcontainers.bundle`, un bundle de **576 MiB en disco** con 9.002 objetos. El primer loot bag que se cree paga ese bundle; en la ventana hubo **238 loot containers pendientes**.
4. **Falling block e ítem son baratos en el prefab y distintos en la malla.** El falling block solo carga `Prefabs/prefabEntityFallingBlock`; el servidor dedicado **omite** su malla (`EntityFallingBlock.cs:199-204`). El ítem carga `Prefabs/prefabEntityItem` y, en el primer `OnUpdateEntity`, llama a `EntityItem.createMesh()` (`EntityItem.cs:258-263,335`), que carga el modelo real del ítem de forma síncrona; ese coste **no aparece** en el log de `loaded again sync`.
5. **El log de la BM solo cuenta una parte de las cargas síncronas.** Las 711 líneas `loaded again sync` de la ventana son de `ResourceRequestTask` (Resources): 339 `prefabEntityZ`, 238 `prefabEntityBackpack`, 127 `prefabEntityFallingBlock`, 6 `prefabEntityItem`, 1 `prefabEntityPlayer`. `AddressableRequestTask.CompleteNow` no escribe warning (`LoadManager.cs:548-560`), así que las esperas de las mallas Addressables son silenciosas. **711 es un mínimo de operaciones forzadas, no el total.**
6. **Precargar assets es posible sin GPU, pero no precarga instancias.** `Resources.Load`, `Addressables.LoadAssetAsync` y `WaitForCompletion` funcionan en `-nographics`; el juego ya carga esos mismos assets en cada spawn. Lo que no se puede precargar como asset es el `Object.Instantiate` por entidad, `AddComponent`, `Init`, el `AvatarController`/`Animator`, el ragdoll y el registro físico; eso exige pooling o un cambio de ciclo de vida.
7. **La memoria es el límite real de P1.** Precachear los 22 bundles de personaje son ~508 MiB en disco; si `common.bundle` (99 MiB) resulta ser dependencia, ~607 MiB; añadir loot son ~1,18 GiB. El runtime puede ser mayor por texturas/mallas descomprimidas. Addressables descuenta refcount por bundle y lo descarga cuando llega a cero; sostener handles evita el churn pero retiene la memoria. Soltar tras precargar solo calienta la primera carga y puede volver a descargarse.
8. **P1 debe decidir el conjunto, el presupuesto, el momento y la política de handles.** No es lo mismo arreglar el cliente (cola FIFO + `EnsureEntity`) que el dedicado (carga síncrona dentro del tick de la IA). La precarga ayuda a ambos, pero no elimina el coste por instancia del servidor.

---

## 1. Método y fuentes

- **Código:** `/tmp/opencode/7dtd-src`, decompilación de V3.4.0. Clases principales: `EntityFactory`, `EntityInstanceAssets`, `EModelInstanceAssets`, `EntityAsyncManager`, `LoadManager`, `DataLoader`, `EntityClass`, `EModelBase`, `EntityAlive`, `EntityItem`, `EntityContainerAbs`, `EntityFallingBlock`, `AIDirectorBloodMoonParty`, `GameManager`, `World`.
- **XML:** `Data/Config/entityclasses.xml` de la instalación (`~/.local/share/Steam/steamapps/common/7 Days To Die/Data/Config/`). Se resolvió la herencia `extends` para obtener `Prefab`, `Mesh`, `AltMats`, `Class` y `ModelType` efectivos.
- **Addressables:** `7DaysToDie_Data/StreamingAssets/aa/catalog.json` (claves e internal IDs) y bundles en `Data/Addressables/Standalone/`. Se confirmaron las claves `Entities/Zombies/Arlene/ZArlene.prefab`, `Entities/LootContainers/zpackPrefab.prefab`, `Prefabs/prefabEntityZ` y `Prefabs/prefabEntityBackpack`.
- **Bundles:** inspección con UnityPy 1.25.4 del `data.unity3d` (prefabs de Resources) y de `arlene.bundle`, `common.bundle`, `lootcontainers.bundle` (jerarquías, componentes, texturas y mallas).
- **Log:** `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-29__21-23-00.txt`, ventana de BM `2026-11-29T23:33:11` → `2026-11-30T00:17:13`.
- **Documentación Unity:** Addressables 1.22.3 (versión detectada en `Unity.Addressables.dll`), gestión de memoria y refcount de bundles.

---

## 2. La cadena de carga

### 2.1 Punto de entrada: `CreateEntity` frente a `CreateEntityAsync`

`EntityFactory` tiene dos entradas:

- **Síncrona:** `EntityFactory.CreateEntity(EntityCreationData)` → `CreateEntityOperation.Start(_ecd, _isSync: true)` → `LoadAssets(true)` → `CompleteEntity()` en la misma llamada (`EntityFactory.cs:466-471`).
- **Asíncrona:** `EntityFactory.CreateEntityAsync(_ecd)` → `Start(..., _isSync: false)` (`EntityFactory.cs:473-476`). La usa `EntityAsyncManager.StartCreateEntity`, que solo se invoca desde paquetes de red de spawn y desde `Chunk.SpawnEntityAsync` / `SleeperVolume` (`NetPackageEntitySpawn.cs:49`, `Chunk.cs:3357-3370`, `SleeperVolume.cs:1161`).

`LoadAssets` hace dos cargas independientes por entidad (`EntityFactory.cs:74-95`):

```csharp
entityInstanceAssets = new EntityInstanceAssets();
entityInstanceAssets.Load(_isSync, ec, isLocalPlayer);   // prefab
eModelInstanceAssets = new EModelInstanceAssets();
eModelInstanceAssets.Load(_isSync, ecd, ec);              // malla + material alternativo
```

- `EntityInstanceAssets.Load` carga `_ec.prefabPath` como `GameObject` (`EntityInstanceAssets.cs:33-44`).
- `EModelInstanceAssets.Load` carga `_ec.meshPath` y, si hay `AltMats`, un material aleatorio elegido con `GameRandom` a partir del id de la entidad (`EModelInstanceAssets.cs:54-78`).

### 2.2 `LoadManager`: en dedicado todo es `LoadSync`

La ruta es:

```
LoadManager.LoadAsset<T>(...)
  → addOrExecLoadTask(...)
    → AddTask(...)
      → if (GameManager.IsDedicatedServer) { _task.LoadSync(); ... }
```

`LoadManager.cs:1212-1240`:

```csharp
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
    ...
}
```

`GameManager.IsDedicatedServer` se activa con el argumento `-dedicated` (`GameManager.cs:482-499`; `Constants.cs:159`). El script oficial `startserver.sh:32` arranca con `-batchmode -nographics -dedicated`. Por tanto, **en el dedicado no hay un pipeline de cargas asíncronas en segundo plano**: cada `LoadAsset` llama directamente a `LoadSync`, aunque el llamador haya pasado `_loadSync: false`. En Addressables, `LoadSync` arranca la operación y la espera con `WaitForCompletion`; en Resources, llama a `Resources.Load`.

Además, `WorldStaticData.InitSync` pone `forceLoadSync = true` durante la carga de XML (`WorldStaticData.cs:159-166`, `LoadManager.cs:1020-1026`); cualquier carga de assets en ese momento también es síncrona. `GameManager.Awake` había llamado antes a `LoadManager.Init()`, que lo resetea (`GameManager.cs:731`, `LoadManager.cs:1000-1004`).

### 2.3 Qué hace cada `LoadSync`

| Tipo de tarea | Implementación | Coste |
|---|---|---|
| `ResourceRequestTask<T>` | `Resources.Load<T>(assetPath)` (`LoadManager.cs:258-267`) | Deserializa el asset de Resources en el hilo principal. |
| `AddressableRequestTask<T>` | `Addressables.LoadAssetAsync<T>(key)` + `WaitForCompletion()` (`LoadManager.cs:498-517`) | Arranca la operación y **bloquea el hilo principal** hasta que termina; carga el bundle y sus dependencias. |
| `AssetBundleRequestTask<T>` | `AssetBundleManager.Get<T>(bundlePath, assetName)` (`LoadManager.cs:359-380`) | Carga síncrona desde un bundle de mod (`#bundle?asset`). |

En el caso de Addressables, `CompleteNow` no marca el async como cancelado ni avisa: si la operación ya estaba en vuelo, `WaitForCompletion` espera; si no, la arranca y espera (`LoadManager.cs:548-560`). En Resources, `CompleteNow` sí abandona el async y vuelve a llamar a `Resources.Load`, con el warning que aparece en el log (`LoadManager.cs:283-300`).

### 2.4 `CompleteEntity`: lo que no es carga de assets

`EntityFactory.CreateEntityOperation.CompleteEntity` (`EntityFactory.cs:103-284`) hace, todo en el hilo principal:

1. `Object.Instantiate(prefabT, ...)` del prefab de Resources (`:126`).
2. Busca el hijo `"GameObject"` y lo usa como transform de la entidad (`:128-133`).
3. Añade el componente de entidad (`AddComponent`, `:223`).
4. `entity.Init(...)` (`:232`), que añade el `EModel` y llama a `EModelBase.Init` (`Entity.cs:1074-1126`).
5. `EModelBase.createModel` instancia la malla de Addressables (`Object.Instantiate(assets.Mesh, ...)`, `EModelBase.cs:1894-1910`).
6. `EModelBase.Init` crea el `AvatarController`; en dedicado, si la entidad no tiene root motion ni ragdoll, usa `AvatarControllerDummy` y desactiva los `Animator`; si los tiene (zombis), crea el controlador real y llama a `SetVisible(true)` (`EModelBase.cs:368-401`).
7. `EntityAlive.InitPostCommon` llama a `ServerHelper.SetupForServer`, que **desactiva todos los `Renderer`** del modelo (`EntityAlive.cs:2094-2099`, `ServerHelper.cs:5-13`).
8. `EntityFactory.CompleteEntity` recorre dos veces la jerarquía para poner en capa 14 los `CapsuleCollider` y `BoxCollider` (`EntityFactory.cs:244-257`).
9. `entity.PostInit()` (`:282`); en `EntityAlive.PostInit` se ajusta el último umbral del `LODGroup` a `0.003` (`EntityAlive.cs:2130-2142`).

Los pasos 4–9 explican por qué precargar assets **no elimina** el coste por spawn: el `Instantiate` de la malla, el `AddComponent`, el `AvatarController`, el ragdoll, los colliders y el `PostInit` se ejecutan por entidad.

### 2.5 `EntityAsyncManager` y `World.GetEntity`

`EntityAsyncManager.Update` es una cola FIFO que solo mira la cabeza (`EntityAsyncManager.cs:99-116`):

```csharp
while (requestQueue.TryPeek(out result))
{
    if (result.IsCompleted) { requestQueue.Dequeue(); continue; }
    if (result.TryComplete()) { requestQueue.Dequeue(); continue; }
    break;
}
```

Si la cabeza no está lista, las siguientes esperan. `World.GetEntity` llama antes a `entityAsyncManager.EnsureEntity(id)` (`World.cs:2819-2824`); si el id está pendiente, `EnsureEntity` hace `WaitForComplete()` y elimina el handle del mapa (`EntityAsyncManager.cs:127-135`). `WaitForComplete` termina en `ResourceRequestTask.CompleteNow` o `AddressableRequestTask.CompleteNow`, es decir, en carga síncrona.

Matices para dedicado:

- En dedicado, `StartCreateEntity` ya cargó todo síncronamente, así que `op.IsLoadingComplete` es `true` inmediatamente. `EntityAsyncManager.Update` puede completar todos los handles listos en un mismo frame; el bloqueo de cabeza no se manifiesta por assets, pero un burst de `Chunk.SpawnEntityAsync`/`SleeperVolume` puede instanciar muchas entidades en un solo `Update`.
- Los spawns de BM no pasan por `EntityAsyncManager`: `AIDirectorBloodMoonParty.SpawnZombie` llama directamente a `EntityFactory.CreateEntity` (`AIDirectorBloodMoonParty.cs:290-334`, concreto `:305`). Lo mismo hacen loot (`GameManager.cs:5284`), ítems (`GameManager.cs:4653`) y falling blocks (`GameManager.cs:3919`, `World.cs:3209`). En un servidor dedicado, cada uno bloquea el hilo principal en el momento del spawn.
- En el cliente, los paquetes `NetPackageEntitySpawn` usan `StartCreateEntity` (`NetPackageEntitySpawn.cs:28-54`). Ahí sí hay async, y `EnsureEntity` puede forzar la carga síncrona. La cola FIFO y el `EnsureEntity` son el mecanismo del cliente documentado en la sección 13; no es el mecanismo principal del dedicado.

### 2.6 Cuándo se cargan los assets

| Momento | Qué ocurre | Evidencia |
|---|---|---|
| Arranque / carga de XML | `EntityClass.Init` resuelve `prefabPath` y `meshPath`, pero **no carga** el prefab ni la malla. Solo carga `meshFP` si existe y precalienta bundles de `ParticleOnSpawn`, `Colliders` y `SkinTexture` si están configurados. Los zombis, loot, falling blocks e ítems de vanilla no tienen esas propiedades. | `EntityClass.cs:686-727,760-789` |
| Primer spawn de un tipo | `EntityFactory.CreateEntity` → `LoadAssets(true)` carga prefab + malla + material; `CompleteEntity` instancia. | `EntityFactory.cs:52-95,466-471` |
| BM | `AIDirectorBloodMoonParty.SpawnZombie` dentro del tick de la IA (20 Hz) llama a `EntityFactory.CreateEntity` síncrono; hasta 3 intentos por party y tick, limitados por `AIDirector.CanSpawn`. | `AIDirectorBloodMoonParty.cs:196-216,290-334` |
| Muerte de zombi / loot bag | `GameManager` crea `EntityLootContainer` con `EntityFactory.CreateEntity` síncrono. | `GameManager.cs:5284` |
| Caída de bloque / explosión | `EntityFactory.CreateEntity` síncrono para `fallingBlock`/`fallingBlocks`. | `GameManager.cs:3919`, `World.cs:3209` |
| Drop de ítem | `EntityFactory.CreateEntity` síncrono; el modelo real se carga en el primer `OnUpdateEntity` con `EntityItem.createMesh`. | `GameManager.cs:4653`, `EntityItem.cs:258-263,335-410` |
| Sleepers / spawns de bioma | `Chunk.SpawnEntityAsync` / `SleeperVolume` usan `EntityAsyncManager.StartCreateEntity`; en dedicado las cargas siguen siendo síncronas y el `CompleteEntity` se difiere al `Update`. | `Chunk.cs:3357-3370`, `SleeperVolume.cs:1161` |

**Corrección importante:** en el dedicado no hay una "primera carga asíncrona" que luego se vuelve síncrona. La carga es síncrona desde el primer spawn, siempre. Lo que cambia entre el primer spawn y los siguientes es que el bundle ya esté cargado (y siga estando por los handles de otras entidades).

---

## 3. Inventario de assets por tipo

### 3.1 Zombi de Luna de Sangre

**Clases observadas en la ventana de BM:** 47 clases, 408 spawns pendientes. Las 47 usan el mismo prefab de Resources `Z` (ninguna usa `ZLong` en esta ventana). En `entityclasses.xml`, 153 clases con tag `zombie` usan `Prefab=Z` y 5 usan `Prefab=ZLong` (`zombieSpider*`).

**Assets por operación:**

| Asset | Clave / ruta | Contenedor | Cuándo |
|---|---|---|---|
| Prefab de entidad | `Prefabs/prefabEntityZ` (o `Prefabs/prefabEntityZLong`) | Resources, dentro de `7DaysToDie_Data/data.unity3d` | En `EntityInstanceAssets.Load` (`EntityInstanceAssets.cs:42`) |
| Malla del personaje | `@:Entities/Zombies/<Personaje>/<Variante>.prefab` | Addressables; bundle `Data/Addressables/Standalone/zombies_assets_entities/zombies/<personaje>.bundle` | En `EModelInstanceAssets.Load` (`EModelInstanceAssets.cs:56-62`) |
| Material alternativo | `@:Entities/Zombies/<Personaje>/Materials/<mat>.mat` | Addressables, normalmente el mismo bundle del personaje | En `EModelInstanceAssets.Load` si `AltMats` no es nulo (`:63-77`) |
| Dependencias de la malla | Materiales, texturas, `AnimatorController`, `Avatar` | El bundle del personaje y, si aplica, bundles compartidos | Al cargar la malla |

**Las 47 clases y sus mallas (ventana de BM):** 33 claves de malla distintas. Las más frecuentes:

| Clase | Spawns pendientes | Malla |
|---|---:|---|
| `zombieSkateboarder` | 31 | `@:Entities/Zombies/Thug/ZThug.prefab` |
| `zombieFemaleFatFeral` | 27 | `@:Entities/Zombies/BigMama/ZBigMamaFeral.prefab` |
| `zombieBusinessMan` | 24 | `@:Entities/Zombies/Suit/ZSuit.prefab` |
| `zombieJoe` | 21 | `@:Entities/Zombies/Joe/ZJoe.prefab` |
| `zombiePartyGirlRadiated` | 20 | `@:Entities/Zombies/CocktailWaitress/ZCocktailWaitressRadiated.prefab` |
| `zombieMaleHazmatRadiated` | 19 | `@:Entities/Zombies/Hazmat/ZHazmatRadiated.prefab` |
| `zombieJanitor` | 18 | `@:Entities/Zombies/Mechanic/ZMechanic.prefab` |
| `zombieBurntRadiated` | 17 | `@:Entities/Zombies/Burnt/ZBurntRadiated.prefab` |
| `zombieSoldier` | 17 | `@:Entities/Zombies/Soldier/ZSoldier.prefab` |
| `zombieMarleneRadiated` | 17 | `@:Entities/Zombies/Marlene/ZMarleneRadiated.prefab` |

El resto de las 47 clases usa las otras 23 mallas; el conjunto completo de claves está en el anexo A. Varias clases comparten malla: por ejemplo, `zombieLabCharged` y `zombieLab*` usan `ZLabRadiated.prefab`; `zombieYoCharged`, `zombieYoInfernal` y `zombieYoRadiated` usan `ZYoRadiated.prefab`. Eso reduce 47 clases a 33 mallas.

**Bundles:** las 33 mallas se agrupan en 22 bundles de personaje (Arlene, BigMama, Boe, Burnt, CocktailWaitress, Cop, Darlene, Hawaiian, Hazmat, Joe, Lab, Marlene, Mechanic, Moe, Mutated, Nurse, Soldier, Steve, Suit, Thug, TomClark, Yo). Tamaños en disco:

| Bundle | MiB |
|---|---:|
| `burnt.bundle` | 42,0 |
| `bigmama.bundle` | 35,6 |
| `hawaiian.bundle` | 33,9 |
| `steve.bundle` | 33,8 |
| `suit.bundle` | 33,2 |
| `cocktailwaitress.bundle` | 29,6 |
| `mechanic.bundle` | 28,7 |
| `darlene.bundle` | 28,1 |
| `thug.bundle` | 27,6 |
| `nurse.bundle` | 27,6 |
| … (12 más) | … |
| **Total 22 bundles** | **508,0** |

Además, el grupo `zombies_assets_entities` contiene `common.bundle` (99,4 MiB) con mallas, materiales, animadores y avatares compartidos. No se ha verificado qué prefabs dependen de él; si lo hacen, se suma al conjunto anterior. [H]

**Contenido de un bundle (Arlene, UnityPy):**

| Elemento | Cantidad |
|---|---:|
| `Transform` / `GameObject` | 549 / 549 |
| `SkinnedMeshRenderer` | 29 |
| `Mesh` | 22 |
| `Material` | 14 |
| `Texture2D` | 11 |
| `Animator` | 4 |
| `Avatar` | 1 |
| `ParticleSystem` | 86 |
| `Rigidbody` | 40 |
| `CharacterJoint` | 30 |

El prefab activo `ZArlene` no usa los 549 transforms: la instancia clonada tiene **90 transforms, 7 `SkinnedMeshRenderer`, 11 `Rigidbody`, 12 `CapsuleCollider`, 10 `CharacterJoint`, 1 `Animator` y 1 `LODGroup`**. Los 549 transforms del bundle incluyen variantes Feral/Radiated, gibs y partículas. El coste de memoria por instancia es la jerarquía clonada, no una copia de las mallas ni de las texturas.

**Material alternativo:** `EModelInstanceAssets.Load` elige un índice aleatorio en `[0, AltMatNames.Length]`; si es `>= 0`, carga ese material. Para Arlene con dos `AltMats`, la probabilidad de cargar uno es 2/3. Es una operación Addressables más por entidad, pero del mismo bundle.

### 3.2 Loot container (bolsa de loot)

**Clases observadas:** 6 en la ventana: `EntityLootContainerStrong` (131), `Regular` (87), `Soldier` (9), `Thug` (8), `Boss` (2), `Nurse` (1). Total 238.

**Assets por operación:**

| Asset | Clave / ruta | Contenedor | Cuándo |
|---|---|---|---|
| Prefab de entidad | `Prefabs/prefabEntityBackpack` | Resources | `EntityInstanceAssets.Load` |
| Malla | `@:Entities/LootContainers/zpackPrefab.prefab` (Regular, Nurse, Lab, Utility, Soldier, Thug); `@:Entities/LootContainers/zpackBluePrefab.prefab` (Strong); `@:Entities/LootContainers/zpackRedPrefab.prefab` (Boss); `@:Entities/LootContainers/zpackGoldPrefab.prefab` (Plague) | Addressables; `automatic_assets_entities/lootcontainers.bundle` | `EModelInstanceAssets.Load` |
| Material alternativo | — | — | No hay `AltMats` |

**Bundle:** `lootcontainers.bundle` = **575,9 MiB** en disco, 9.002 objetos, 1.978 `GameObject`, 1.497 `MeshFilter`, 586 `Mesh`, 252 `Texture2D`, 267 `LODGroup`, 230 `BoxCollider`. Las cuatro mallas están en el mismo bundle; cargar una bolsa carga ese bundle, no hay un bundle por variante. Addressables no descarga partes de un bundle: el bundle se libera entero cuando su refcount llega a cero.

**Instancia:** `zpackPrefab` tiene raíz con `LODGroup` y dos `MonoBehaviour`, y un hijo `z_pack` con `MeshFilter`, `MeshRenderer` y `MeshCollider`. El servidor necesita el `MeshCollider` para la física; `EntityContainerAbs.Start` activa todos los colliders y los pone en capa 13 (`EntityContainerAbs.cs:35-49`). `EntityContainerAbs.createMesh` está vacío (`:107`), así que no se carga el modelo de ítem; pero `EModelBase.createModel` sí instancia `zpackPrefab` en el servidor, porque `EntityLootContainer` hereda de `EntityContainerAbs` → `EntityItem` → `Entity` y su `ModelType` es `Custom`.

**Nota:** las bolsas de loot son `Entity`, no `EntityAlive`; por tanto `ServerHelper.SetupForServer` no se ejecuta sobre ellas y sus `Renderer` **no se desactivan** en dedicado. No hay cámara, pero los componentes y el culling existen.

### 3.3 Falling block

**Clases:** `fallingBlock` (127 pendientes en la ventana) y `fallingBlocks` (grupo; no apareció en la ventana).

**Assets:**

| Asset | Clave / ruta | Contenedor | Cuándo |
|---|---|---|---|
| Prefab de entidad | `Prefabs/prefabEntityFallingBlock` / `Prefabs/prefabEntityFallingBlocks` | Resources | `EntityInstanceAssets.Load` |
| Malla | — | — | El servidor la omite; el cliente la construye proceduralmente desde `BlockShape`/atlas de texturas |

`EntityFallingBlock.Update` solo llama a `CreateMesh()` si `!GameManager.IsDedicatedServer` (`EntityFallingBlock.cs:199-204`). El prefab `prefabEntityFallingBlock` es un `GameObject` con `Rigidbody`, `BoxCollider` y `SphereCollider`; no tiene malla. En el servidor el coste es el prefab (pequeño) + `Instantiate` + física.

### 3.4 Ítem

**Clase:** `item` (6 pendientes en la ventana).

**Assets:**

| Asset | Clave / ruta | Contenedor | Cuándo |
|---|---|---|---|
| Prefab de entidad | `Prefabs/prefabEntityItem` | Resources | `EntityInstanceAssets.Load` |
| Modelo del ítem | `ItemClass.GetMeshfilePath(...)` (por tipo de ítem; `@:...` o bundle) | Addressables/Resources vía `AssetManagers.Items` | Primer `EntityItem.OnUpdateEntity` → `createMesh()` |
| Ítems de bloque | Malla procedural de `ItemClassBlock.CreateMesh` + atlas | `MeshDescription`/`BlockShape` | Primer `OnUpdateEntity` |

`EntityItem.OnUpdateEntity` llama a `createMesh()` si `!bMeshCreated` (`EntityItem.cs:258-263`). `createMesh` usa `itemClass.CloneModel(...)` para ítems no-bloque (`:367`) o `ItemClassBlock.CreateMesh(...)` para bloques (`:355`). `CloneModel` llama a `AssetManagers.Items.AcquireAsset<GameObject>(meshfilePath)` (`ItemClass.cs:1193-1218`), que usa `LoadManager.LoadAsset(..., _loadSync: true)` (`AssetManagement/AssetManager.cs:9-17`). Es síncrono incluso en cliente, y en dedicado también.

`AssetManagers.Items` es un `AssetManagerLifetimed(softMax: 0, timeout: 5.0)` (`AssetManagers.cs:7-11`): mantiene el asset 5 s después de la última referencia y luego lo libera. Un precache que cargue y suelte un modelo de ítem no dura más de 5 s si nadie lo referencia.

**El log no cuenta esta carga:** las 6 líneas `prefabEntityItem` son solo el prefab raíz; los modelos de los ítems se cargan después y no generan `loaded again sync` porque `AcquireAsset` ya pide `_loadSync: true` (no hay una fase async que cancelar).

### 3.5 Otros

- **Jugadores:** `Prefabs/prefabEntityPlayerLocal` (siempre síncrono, `EntityInstanceAssets.cs:37`) o `Prefabs/prefabEntityPlayer`. En la ventana hubo 1 `prefabEntityPlayer` forzado. No es el cuello de la BM.
- **Vehículos / mods:** los prefabs de mods usan `#bundle?asset` o `@:...`; en el log completo aparecen `TrophyTruck` y `Dirt_Bike` desde `BdubsVehicles/Resources/BV1.unity3d`. Una precarga debe ser data-driven y no asumir solo claves vanilla.
- **Vultures de BM:** `SpawnZombie` puede sustituir un zombi por `animalZombieVultureRadiated` si el jugador está attached y sale el 50 % (`AIDirectorBloodMoonParty.cs:299-303`). Esa clase no usa `prefabEntityZ` ni las mallas de zombies humanoides; su prefab es `@:Entities/Animals/Vulture/animalBirdVulturePrefab.prefab`. No apareció en la ventana, pero un precache que solo mire `prefabEntityZ` la perdería.

---

## 4. Servidor dedicado sin GPU: qué se omite y qué se carga igual

El servidor Linux usa el mismo binario y los mismos datos que el cliente, arrancado con `-batchmode -nographics -dedicated` (`startserver.sh:32`). No hay un build separado con assets recortados: los bundles y Resources son los mismos. `-nographics` no aparece en la ruta de carga de entidades; solo cambia el render.

| Elemento | ¿Se omite en dedicado? | Evidencia |
|---|---|---|
| `Renderer` de `EntityAlive` (zombis) | **Sí**, se desactivan | `ServerHelper.SetupForServer`, llamado desde `EntityAlive.InitPostCommon` (`EntityAlive.cs:2094-2099`, `ServerHelper.cs:5-13`) |
| `Renderer` de loot containers e ítems | **No** | `ServerHelper` solo se llama desde `EntityAlive`; `EntityItem`/`EntityContainerAbs` no lo llaman |
| `Animator` de entidades sin root motion/ragdoll | **Sí**, se usa `AvatarControllerDummy` y se desactivan los `Animator` | `EModelBase.Init` (`EModelBase.cs:378-387`) |
| `Animator` de zombis (root motion + ragdoll) | **No**: se crea el `AvatarController` real | `EModelBase.Init` (`:388-397`); `RootMotion=true` y `HasRagdoll=true` en `zombieTemplateMale` |
| Cloth / Jiggle | **Sí**, se desactivan | `ClothSimInit` (`EModelBase.cs:1536-1553`), `JiggleInit` (`:1581-1593`) |
| Malla de falling block | **Sí** | `EntityFallingBlock.Update` (`:199-204`) |
| Malla de loot container | **No**: se instancia `zpackPrefab` | `EModelBase.createModel` (`:1894-1910`) |
| Modelo de ítem | **No**: se carga en el primer tick | `EntityItem.OnUpdateEntity` / `createMesh` (`:258-263,335-410`) |
| Texturas y materiales | **No se omiten en código**; se cargan con la malla | El bundle contiene `Texture2D`/`Material`; `createModel` no los salta |
| `Object.Instantiate` / `AddComponent` / `Init` | **No** | `EntityFactory.CompleteEntity` (`:103-284`) |
| Ragdoll / físicas | **No**; se inicializan por entidad | `EModelBase.InitRigidBodies` (`:420`), `EntityAlive`/`Entity` |
| Subida a GPU / render | **Sí** (no hay dispositivo gráfico) | `-nographics`; el código de carga no lo consulta |

**Lo que esto implica:**

- El servidor dedicado **sí carga** las mallas, materiales y texturas de zombis/loot/ítems; no hay un "modo servidor" que las sustituya por colliders. La única omisión sistemática es desactivar `Renderer` en `EntityAlive` y usar el avatar dummy en entidades sin root motion.
- Los zombis de BM tienen root motion y ragdoll, así que **no** usan el avatar dummy: el servidor crea el `AvatarController` real y el `Animator` del prefab. El prefab `ZArlene` trae `Animator.cullingMode = 1` (`CullUpdateTransforms`); el código no lo cambia en el `Init` normal. Si el Animator se evalúa en headless con los renderers desactivados es una medida pendiente [H], pero el componente y el avatar existen y consumen memoria.
- Las texturas se cargan en CPU; sin GPU no hay subida a VRAM. El coste real de memoria en headless es a medir; el tamaño de los bundles es solo una cota de orden de magnitud.

---

## 5. Qué se puede precargar sin GPU

### 5.1 Sí se puede precargar (son assets, no instancias)

- **Prefabs de Resources:** `Prefabs/prefabEntityZ`, `prefabEntityZLong`, `prefabEntityBackpack`, `prefabEntityFallingBlock`, `prefabEntityFallingBlocks`, `prefabEntityItem`. Son pequeños (3, 2 o 1 `GameObject`) y `Resources.Load` funciona sin GPU. Se pueden cargar al arrancar y mantener una referencia para que `Resources.UnloadUnusedAssets` no los descargue: en cliente se llama cada 1200 s (`GameManager.cs:1574-1591`); en dedicado ese bloque no se ejecuta (está en el `else` de `IsDedicatedServer`; en dedicado se hace `GC.Collect` cada 120 s, `GameManager.cs:1556-1561`).
- **Mallas de Addressables:** `@:Entities/Zombies/...`, `@:Entities/LootContainers/...`. `Addressables.LoadAssetAsync` funciona en headless; el juego ya lo usa en cada spawn. Se puede calentar el bundle y sostener el handle.
- **Materiales alternativos:** están en el mismo bundle del personaje; cargar la malla ya carga el bundle. No hace falta precargar cada material por separado.
- **Modelos de ítems:** se pueden cargar con `AssetManagers.Items.AcquireAsset`, pero el cache es de 5 s y hay muchos tipos; el beneficio es dudoso. [H]

### 5.2 No se puede precargar como asset

- **La instancia por entidad:** `Object.Instantiate` del prefab y de la malla, `AddComponent`, `Init`, `PostInit`, colliders, `AvatarController`, `Animator`, ragdoll y registro físico. Eso solo se evita con pooling de `GameObject`, que es otro diseño (ids, estado, red, guardado) y no entra en P1.
- **El estado de animación/ragdoll por entidad:** depende de la instancia.
- **La decisión de spawn de la BM:** es lógica de la IA, no un asset.

### 5.3 Cómo calentar sin bloquear el hilo principal

En dedicado, `LoadManager.LoadAsset(..., _loadSync: false)` **no** es asíncrono: `AddTask` fuerza `LoadSync` (`LoadManager.cs:1232-1240`). Para calentar de verdad en async hay que llamar a `Addressables.LoadAssetAsync(key)` directamente y sostener el `AsyncOperationHandle`, fuera de `LoadManager`. Después, cuando el juego haga su `LoadManager.LoadAsset` + `WaitForCompletion`, el bundle ya estará cargado y la espera será corta. Si se usa `LoadManager.LoadAsset` en el arranque, el servidor se bloquea durante toda la precarga.

**Advertencia:** sostener el handle de Addressables es lo que evita que el bundle se descargue; si se suelta, el bundle se descarga cuando el último handle de entidad se libere y la precarga se pierde. Para Resources, hay que sostener una referencia al `GameObject`/`Transform`.

### 5.4 Puntos seguros de precarga

| Punto | Cuándo | Ventaja | Riesgo |
|---|---|---|---|
| Arranque del servidor, antes de aceptar jugadores | Después de `LoadManager.Init`/`Addressables.InitializeAsync`, antes de la carga del mundo o en paralelo a ella | No compite con el tick ni con spawns; se puede medir y abortar | Bloquea el arranque si se hace síncrono; con Addressables async se solapa, pero hay que esperar antes de la BM |
| Pre-BM, al detectar `BloodMoonActive`/`StartBloodMoon` | Minutos antes de la noche | Carga solo lo que la BM va a usar; no retiene toda la sesión | Poco tiempo; si la BM empieza antes, hay que fallback |
| Carga oportunista en el primer spawn | En el mismo `CreateEntity` | No requiere planificación | **No es segura**: el spawn ya está bloqueado; no elimina el coste actual |
| Dentro de `EntityAsyncManager.Update`/`LoadManager.Update` | Cada frame | — | **No usar**: reintroduce bloqueo en la cola y compite con P0 |

El punto más seguro es el arranque con Addressables async y handles retenidos; el segundo, pre-BM con un presupuesto de tiempo y un fallback que no bloquee el spawn.

---

## 6. Riesgos de memoria y duplicación

### 6.1 Números de memoria

| Conjunto | Tamaño en disco | Comentario |
|---|---:|---|
| 22 bundles de personajes de la BM | 508,0 MiB | 33 mallas; cada bundle agrupa variantes Feral/Radiated del mismo personaje |
| `common.bundle` | 99,4 MiB | Compartido; dependencia no verificada [H] |
| `lootcontainers.bundle` | 575,9 MiB | Un solo bundle para las cuatro mallas de bolsa |
| `animations_assets_animations/zombie.bundle` | 15,1 MiB | Probable dependencia de los `AnimatorController`; no verificada [H] |
| **Zombis + common** | **607,4 MiB** | Sin loot |
| **Todo (zombis + common + loot)** | **1.183,3 MiB** | Sin ítems ni animaciones |

El tamaño en disco **no es** la memoria runtime: un bundle LZ4 puede mantener datos comprimidos y descomprimir assets bajo demanda; las texturas y mallas cargadas pueden ocupar más que el archivo. La cifra sirve para el orden de magnitud y para el presupuesto de P1; la memoria real se mide con el profiler/`pp` y RSS.

En dedicado, `Resources.UnloadUnusedAssets` **no** se ejecuta en el bloque periódico de `GameManager` (ese bloque está en el `else` de `IsDedicatedServer`, `GameManager.cs:1574-1591`); en su lugar se hace `GC.Collect()` cada 120 s (`GameManager.cs:1556-1561`). Ese GC no descarga bundles de Addressables ni assets de Resources por sí solo; la liberación de bundles depende de los handles de Addressables.

### 6.2 Churn de bundles

Addressables lleva un refcount por asset y por bundle; cuando el último handle de un bundle se libera, Unity descarga el bundle y todos sus assets ([E], documentación de Addressables 1.22). En el juego:

- Cada entidad crea su propio `EntityInstanceAssets` y `EModelInstanceAssets`, y por tanto sus propios handles (`EntityFactory.cs:91-94`).
- `Entity.OnDestroy` → `CleanupAssets` → `assets.Release()` (`Entity.cs:2459-2465`) y `EModelBase.OnDestroy` → `assets.Release()` (`EModelBase.cs:516-519`).
- `EntityInstanceAssets.Release` para Resources es un no-op (`EntityInstanceAssets.cs:59-62`); para Addressables, `AddressableRequestTask.Release` llama a `Addressables.Release` (`LoadManager.cs:570-580`).

Consecuencia: si en un momento dado no queda ningún zombi vivo de un personaje, su bundle se descarga; el siguiente spawn de ese personaje lo vuelve a cargar. Durante una BM con tipos que aparecen y desaparecen, esto puede producir **asset churn**: descarga y recarga del mismo bundle. Sostener un handle de precarga evita el churn, pero mantiene el bundle en memoria toda la sesión. Es el trade-off central de P1.

### 6.3 Duplicación

- **No hay duplicación de la malla/textura por instancia:** `Object.Instantiate` clona la jerarquía y los componentes, pero los `SkinnedMeshRenderer` comparten los mismos `Mesh`/`Material`/`Texture` del asset. La memoria por instancia es la jerarquía (90 transforms en Arlene) y los componentes (7 SMR, 11 RB, 12 cápsulas, 10 joints), no una copia de la malla.
- **Sí hay un handle por entidad:** el juego no usa `AssetManagerLifetimed` para las entidades; cada `EntityCreateOperation` crea sus tareas. Addressables comparte la carga subyacente, pero el juego hace N llamadas a `LoadAssetAsync` y N `Release`. Una precarga no elimina esas llamadas; solo evita que el bundle se descargue entre medias.
- **Riesgo de cargar dos copias si se usa otra clave/proveedor:** el catálogo Addressables contiene entradas para `Prefabs/prefabEntityZ` y `Prefabs/prefabEntityBackpack` (además de las claves de bundle). El código de entidades carga esos prefabs por `Resources.Load`, no por Addressables. Si un mod precarga `Prefabs/prefabEntityZ` por Addressables y el proveedor resuelve a una copia distinta, se duplica. Para los prefabs de Resources, usar `Resources.Load`; para las mallas, usar exactamente la clave `@:...` que usa `EntityClass.meshPath`.
- **Riesgo de precache que no dura:** si se carga y se suelta, Addressables descarga el bundle al llegar a refcount 0; en ítems, el `AssetManagerLifetimed` lo mantiene solo 5 s (`AssetManagers.cs:7-11`, `AssetManagerLifetimed.cs:109-135`). Un precache sin handle persistente es solo un calentamiento de primera carga.
- **Riesgo de bloquear el arranque:** si la precarga se hace con `LoadManager.LoadAsset` en dedicado, cada carga es síncrona y el servidor no acepta jugadores hasta terminar. Hay que hacerla con `Addressables.LoadAssetAsync` directo o en un punto controlado (antes de la BM), y con un presupuesto/tiempo máximo.

### 6.4 Interacción con P0

P0 arregla la cola FIFO del cliente (`EntityAsyncManager.Update`). P1 no debe reintroducir trabajo bloqueante en esa cola ni en `LoadManager.Update`:

- No precargar dentro de `EntityAsyncManager.Update`.
- No usar `LoadManager.LoadAsset` síncrono en el tick del servidor.
- Si se calienta con Addressables directo, hacerlo en un `async` controlado y no bloquear el `Update` de la entidad.
- Medir que la precarga no cambia el orden de creación ni los ids; no debe tocar `requestQueue`/`requestIdMap`.

---

## 7. Correcciones y precisiones a `docs/investigacion-tecnica.md`

1. **«711 cargas síncronas» es un mínimo, no el total.** Las 711 líneas de la ventana son `ResourceRequestTask` (Resources). `AddressableRequestTask.CompleteNow` no loguea (`LoadManager.cs:548-560`), así que las esperas de mallas Addressables no se cuentan. Cada línea `prefabEntityZ` implica además un `WaitForComplete` del `EModelInstanceAssets` de esa entidad. [C]
2. **En dedicado no hay cola FIFO de assets.** `LoadManager.AddTask` fuerza `LoadSync` (`LoadManager.cs:1232-1240`) y los spawns de BM/loot/ítems/falling usan `EntityFactory.CreateEntity` síncrono. El bug de cola es del cliente; el dedicado tiene un problema distinto: carga + instanciación dentro del tick de la IA. [C]
3. **`prefabEntityZ` no es el asset caro.** Es un prefab de 3 GameObjects. El coste está en la malla Addressables del personaje (10–42 MB por bundle) y en el `Instantiate` de la jerarquía (90 transforms en Arlene). Precargar solo `prefabEntityZ` no elimina el pico. [C]
4. **La BM no fue solo de zombis.** En la ventana: 408 zombis pendientes, 238 loot containers, 127 falling blocks y 6 ítems. Los loot containers son el 238/780 = 30,5 % de los pendientes y su bundle es el más grande (576 MiB). [C]
5. **El recuento de tipos de zombi era bajo.** La ventana tiene 47 clases de zombi y 33 mallas, no ~30. El total de `entityclasses.xml` es mayor (153 clases usan `Prefab=Z`), pero la BM observada usa 47. [C]
6. **El `inst` alto no se explica por `EntityAsyncManager`.** `TryComplete` elimina el handle de `requestIdMap` en `finally` (`EntityAsyncManager.cs:48-59`); `EnsureEntity` también lo elimina (`:133`). Si `inst` queda alto, hay que buscar en otra parte (entidades retenidas, `Entity.InstanceCount`, pooling, mods). No se ha investigado en este ticket. [H]

---

## 8. Preguntas que debe decidir P1

### D1. Alcance: ¿dedicado, host o cliente?

La ruta cambia según `GameManager.IsDedicatedServer`:

- **Dedicado:** todo síncrono; el coste está en el tick de la IA y en el arranque.
- **Host con jugador local (`IsDedicatedServer=false`):** los spawns de BM también usan `EntityFactory.CreateEntity` síncrono, pero los paquetes de red de otros clientes usan la cola async.
- **Cliente:** cola FIFO + `EnsureEntity` forzando sync.

P1 debe decir si la precarga es solo para el proceso servidor, para todos, o si se activa por rol. Si se activa en el cliente, hay que coordinarla con P0 para no bloquear la cola.

### D2. Conjunto de assets

Opciones, de menos a más memoria:

1. Solo prefabs de Resources (zombi, loot, falling, ítem): barato, pero no elimina la carga de mallas.
2. Prefabs + bundles de los personajes de zombi del grupo de BM actual (22 bundles, ~508 MiB + common).
3. + `lootcontainers.bundle` (~576 MiB): elimina el primer golpe de las bolsas, pero duplica el presupuesto.
4. + modelos de ítems comunes: muchos tipos, cache de 5 s, beneficio dudoso.

P1 debe decidir si el conjunto se calcula desde `gamestages.xml`/`entitygroups.xml` (data-driven, incluye vultures/spiders/mods) o desde una lista observada en el log (más simple, pero se queda corta si cambia la etapa o los mods).

### D3. Presupuesto de memoria

¿Cuánto puede crecer el RSS del dedicado? Los 22 bundles + common son ~607 MiB en disco; con loot, ~1,18 GiB; el runtime puede ser mayor. Si el servidor tiene 4–8 GB, precargar todo el set de zombis puede ser aceptable, pero el loot bundle es el que más riesgo tiene. P1 debe fijar un presupuesto y una política de "si no cabe, no precargar y seguir".

### D4. ¿Sostener handles o solo calentar?

- **Sostener:** evita el churn y garantiza que el spawn no espere; retiene memoria toda la sesión.
- **Soltar tras calentar:** solo mejora la primera carga; Addressables puede descargar el bundle en cuanto las entidades liberen sus handles; el siguiente spawn vuelve a cargar.

Para Resources, sostener una referencia es barato; para Addressables, el handle es lo que decide. P1 debe elegir por tipo de asset y definir el ciclo de vida (sesión, mundo, BM).

### D5. Momento

- **Arranque del servidor:** máxima certeza, pero bloquea el arranque si se hace síncrono; con Addressables async se puede solapar con la carga del mundo.
- **Antes de la BM:** `AIDirectorBloodMoonComponent.BloodMoonActive`/`StartBloodMoon`/`IsBloodMoonTime` (`AIDirectorBloodMoonComponent.cs:51,202,301`) dan un punto de enganche; hay poco tiempo y el servidor ya está en juego.
- **Primera petición / carga oportunista:** no elimina el primer golpe; solo ayuda a los siguientes.
- **Bajo demanda por tipo:** más complejo; puede dejar tipos sin calentar.

P1 debe elegir y definir qué pasa si la BM empieza antes de terminar la precarga.

### D6. Loot containers: ¿precargar o atacar en P2?

El bundle de loot es 576 MiB y se carga con la primera bolsa. Precargarlo cuesta memoria; no precargarlo deja un posible golpe grande en la primera muerte de la BM. P2 (limitar/mergear loot) puede reducir el número de bolsas, pero no el coste del primer bundle. P1 debe decidir si el loot entra en el presupuesto de P1 o se deja para P2.

### D7. Ítems: ¿precargar modelos?

Los modelos de ítems se cargan por tipo, con `AssetManagerLifetimed` de 5 s y muchos tipos posibles. Precargar "todos" no es viable; precargar los drops comunes del grupo de BM puede ayudar, pero el beneficio es menor que el de los zombis. P1 debe decidir si entra o se excluye.

### D8. Texturas en headless

El servidor no renderiza, pero el código carga las texturas/materiales con la malla. ¿Se acepta ese coste o se investiga un recorte (build de servidor, mips, assets sin textura)? Cualquier recorte de assets es P6 y tiene riesgo de shaders; P1 debe decidir si lo deja fuera del alcance.

### D9. Fallback y errores

¿Qué hace la precarga si un bundle no existe, falla o tarda más que el presupuesto? Debe fallar en silencio y dejar que `EntityFactory` siga su ruta normal; no debe bloquear spawns ni dejar handles a medias. P1 debe definir el timeout, el log y la métrica.

### D10. Métricas de acierto

¿Cómo se sabe que la precarga sirve? Opciones:

- Tiempo de `EntityFactory.CreateEntity`/`CompleteEntity` por tipo, primer spawn vs siguientes.
- Número de cargas de bundle (Addressables profiler/eventos) durante la BM.
- `loaded again sync` en cliente (solo Resources; las mallas no se ven).
- RSS del dedicado antes/después de la precarga y al final de la BM.
- Tick time del servidor (`AIDirectorBloodMoonParty.Tick`, `World.TickEntities`).
- `Zom`, `Ent`, `inst`, `requestQueue.Count`, `requestIdMap.Count` en cliente.

P1 debe fijar el criterio de éxito (por ejemplo: el primer spawn de cada tipo baja de X ms a Y ms, sin que el RSS supere Z, y la BM no pierde zombis).

### D11. Compatibilidad con mods

Los 26 mods pueden añadir clases, bundles y grupos. La precarga debe leer `EntityClass`/`EntityGroups` en runtime, no hardcodear las 33 mallas. También debe tolerar claves de mods (`#bundle?asset`) y no asumir que todo es `@:...`. P1 debe decidir si se limita a vanilla o si se prueba con los 26 mods desde el principio.

### D12. Interacción con P0

P1 no debe:
- añadir trabajo a `EntityAsyncManager.Update`;
- hacer `LoadManager.LoadAsset` síncrono en el tick;
- cambiar el orden de `requestQueue`/`requestIdMap`;
- retener handles que impidan el `Cleanup` del mundo.

P1 debe definir cómo se libera la precarga al cambiar de mundo/servidor y cómo se coordina con el fix de P0.

---

## 9. Medición propuesta

Para cerrar P1 con datos, no con la teoría:

1. **Instrumentar el spawn en dedicado:** `Stopwatch` alrededor de `EntityFactory.CreateEntity` y `CompleteEntity`, separando primera carga de bundle, `Instantiate` y `Init`. Volcar por clase y por tick.
2. **Contar cargas de bundle:** Addressables profiler o eventos de `AssetBundleProvider`; registrar load/unload por bundle durante la BM. Sin esto no se puede saber si hay churn.
3. **Memoria:** RSS y `Profiler.GetTotalAllocatedMemoryLong` antes/después de la precarga y al final de la BM; comparar con el presupuesto.
4. **Cliente:** `pp` + conteo de `loaded again sync` por tipo, `Zom`, `Ent`, `inst`, `requestQueue.Count`, `requestIdMap.Count`; distinguir Resources de Addressables (instrumentar `AddressableRequestTask.CompleteNow` si se quiere ver lo que el log no muestra).
5. **Repeticiones:** misma BM, mismo save, 4 y 8 jugadores; con y sin precarga; vanilla y con los 26 mods.
6. **Criterio de éxito:** el primer spawn de cada tipo deja de ser un pico; el tick del servidor no supera el presupuesto; el RSS se mantiene dentro del límite; no aparecen excepciones ni entidades perdidas; `Zom` no vuelve a 0.

---

## 10. Anexo A: claves de malla de los 33 zombis de la ventana

```
@:Entities/Zombies/Arlene/ZArlene.prefab
@:Entities/Zombies/BigMama/ZBigMama.prefab
@:Entities/Zombies/BigMama/ZBigMamaFeral.prefab
@:Entities/Zombies/BigMama/ZBigMamaRadiated.prefab
@:Entities/Zombies/Boe/ZBoeFeral.prefab
@:Entities/Zombies/Boe/ZBoeRadiated.prefab
@:Entities/Zombies/Burnt/ZBurntRadiated.prefab
@:Entities/Zombies/CocktailWaitress/ZCocktailWaitress.prefab
@:Entities/Zombies/CocktailWaitress/ZCocktailWaitressFeral.prefab
@:Entities/Zombies/CocktailWaitress/ZCocktailWaitressRadiated.prefab
@:Entities/Zombies/Cop/ZCopFeral.prefab
@:Entities/Zombies/Darlene/ZDarlene.prefab
@:Entities/Zombies/Darlene/ZDarleneRadiated.prefab
@:Entities/Zombies/Hawaiian/ZHawaiian.prefab
@:Entities/Zombies/Hawaiian/ZHawaiianFeral.prefab
@:Entities/Zombies/Hawaiian/ZHawaiianRadiated.prefab
@:Entities/Zombies/Hazmat/ZHazmatRadiated.prefab
@:Entities/Zombies/Joe/ZJoe.prefab
@:Entities/Zombies/Lab/ZLabRadiated.prefab
@:Entities/Zombies/Marlene/ZMarlene.prefab
@:Entities/Zombies/Marlene/ZMarleneRadiated.prefab
@:Entities/Zombies/Mechanic/ZMechanic.prefab
@:Entities/Zombies/Moe/ZMoeFeral.prefab
@:Entities/Zombies/Mutated/ZMutatedRadiated.prefab
@:Entities/Zombies/Nurse/ZNurse.prefab
@:Entities/Zombies/Soldier/ZSoldier.prefab
@:Entities/Zombies/Steve/ZSteve.prefab
@:Entities/Zombies/Steve/ZSteveRadiated.prefab
@:Entities/Zombies/Suit/ZSuit.prefab
@:Entities/Zombies/Thug/ZThug.prefab
@:Entities/Zombies/TomClark/ZTomClark.prefab
@:Entities/Zombies/Yo/ZYo.prefab
@:Entities/Zombies/Yo/ZYoRadiated.prefab
```

## 11. Anexo B: evidencia del log (ventana 23:33:11–00:17:13)

| Métrica | Valor |
|---|---:|
| `loaded again sync` totales | 711 |
| `Prefabs/prefabEntityZ` | 339 |
| `Prefabs/prefabEntityBackpack` | 238 |
| `Prefabs/prefabEntityFallingBlock` | 127 |
| `Prefabs/prefabEntityItem` | 6 |
| `Prefabs/prefabEntityPlayer` | 1 |
| `force spawning pending entity` totales | 780 |
| Zombis pendientes | 408 (47 clases) |
| Loot containers pendientes | 238 (6 clases) |
| Falling blocks pendientes | 127 |
| Ítems pendientes | 6 |
| Jugador/otros pendientes | 1 |

### Loot containers por clase

| Clase | Pendientes | Malla |
|---|---:|---|
| `EntityLootContainerStrong` | 131 | `zpackBluePrefab.prefab` |
| `EntityLootContainerRegular` | 87 | `zpackPrefab.prefab` |
| `EntityLootContainerSoldier` | 9 | `zpackPrefab.prefab` |
| `EntityLootContainerThug` | 8 | `zpackPrefab.prefab` |
| `EntityLootContainerBoss` | 2 | `zpackRedPrefab.prefab` |
| `EntityLootContainerNurse` | 1 | `zpackPrefab.prefab` |

## 12. Referencias de código

| Tema | Archivo:línea / método |
|---|---|
| `EntityFactory.CreateEntity` síncrono | `EntityFactory.cs:466-471` |
| `CreateEntityAsync` | `EntityFactory.cs:473-476` |
| `CreateEntityOperation.LoadAssets` | `EntityFactory.cs:74-95` |
| `CreateEntityOperation.CompleteEntity` | `EntityFactory.cs:103-284` |
| `EntityInstanceAssets.Load` / `Release` | `EntityInstanceAssets.cs:33-62` |
| `EModelInstanceAssets.Load` / `WaitForComplete` / `Release` | `EModelInstanceAssets.cs:54-122` |
| `LoadManager.AddTask` (dedicado → `LoadSync`) | `LoadManager.cs:1232-1240` |
| `ResourceRequestTask.LoadSync` / `CompleteNow` | `LoadManager.cs:258-300` |
| `AddressableRequestTask.LoadSync` / `CompleteNow` / `Release` | `LoadManager.cs:498-580` |
| `GameManager.IsDedicatedServer` | `GameManager.cs:482-499` |
| `startserver.sh` (`-nographics -dedicated`) | `startserver.sh:32` |
| `EntityClass.Init` (prefab/mesh/meshFP) | `EntityClass.cs:686-727` |
| `DataLoader.IsInResources` / `ParseDataPathIdentifier` | `DataLoader.cs:44-80` |
| `Entity.Init` / `InitEModel` / `CleanupAssets` | `Entity.cs:1074-1126,2459-2465` |
| `EModelBase.Init` (dummy vs real) | `EModelBase.cs:368-401` |
| `EModelBase.createModel` (instancia malla) | `EModelBase.cs:1894-1910` |
| `EModelBase.OnDestroy` (release) | `EModelBase.cs:516-519` |
| `ServerHelper.SetupForServer` | `ServerHelper.cs:5-13` |
| `EntityAlive.InitPostCommon` / `PostInit` | `EntityAlive.cs:2094-2099,2130-2142` |
| `EntityFallingBlock.Update` (omite malla en dedicado) | `EntityFallingBlock.cs:199-204` |
| `EntityItem.OnUpdateEntity` / `createMesh` | `EntityItem.cs:258-263,335-410` |
| `ItemClass.CloneModel` / `AcquireAsset` | `ItemClass.cs:1193-1218`, `AssetManagement/AssetManager.cs:9-17` |
| `AssetManagerLifetimed` (timeout 5 s) | `AssetManagers.cs:7-11`, `AssetManagement/AssetManagerLifetimed.cs:109-135` |
| `EntityContainerAbs` (colliders, `createMesh` vacío) | `EntityContainerAbs.cs:35-49,107` |
| `AIDirectorBloodMoonParty.SpawnZombie` | `AIDirectorBloodMoonParty.cs:290-334` |
| `AIDirectorBloodMoonComponent` (hook BM) | `AIDirectorBloodMoonComponent.cs:51,202,301` |
| `EntityAsyncManager.Update` / `EnsureEntity` | `EntityAsyncManager.cs:99-135` |
| `World.GetEntity` | `World.cs:2819-2824` |
| `NetPackageEntitySpawn.ProcessPackage` | `NetPackageEntitySpawn.cs:28-54` |
| `GameManager.Update` (entityAsyncManager.Update) | `GameManager.cs:1476` |
| `Resources.UnloadUnusedAssets` (solo cliente; en dedicado no) | `GameManager.cs:1556-1591` |

## 13. Referencias externas

- Unity Addressables 1.22, *Memory management overview*: refcount por asset y bundle; el bundle se descarga cuando su refcount llega a cero; riesgo de asset churn. <https://docs.unity3d.com/Packages/com.unity.addressables@1.22/manual/MemoryManagement.html>
- Unity, *Dedicated Server* (comportamiento de assets en servidores headless): los builds de servidor pueden contener texturas/mallas que el proceso no usa; el renderizado no existe, pero la carga de assets sigue siendo responsabilidad del juego. <https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/dedicated-server/introduction>
- `docs/investigacion-tecnica.md` §13 (mecanismo de la cola y evidencia del log del cliente).

---

**Conclusión en una frase:** en el dedicado, la precarga puede eliminar la primera carga de bundles y el churn de Addressables, pero no el coste por entidad de `Instantiate`/`Init`; el loot container (576 MiB) y el presupuesto de memoria son las decisiones que P1 no puede dejar implícitas.
