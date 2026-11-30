# Investigación técnica: rendimiento de la Luna de Sangre en 7 Days to Die

**Versión del juego:** 7 Days to Die V3.4.0 (b10), LinuxPlayer 64-bit  
**Motor:** Unity 2022.3.62f2, backend Mono  
**Fecha:** 30 de noviembre de 2026  
**Estado:** Fase 1 — investigación cerrada; sin implementación de mod

---

## 0. Resumen para decidir

1. **La primera pasada se quedó corta y esta segunda la corrige.** El límite de `BloodMoonEnemyCount = 12` es **por jugador**, no total. En la sesión de Luna de Sangre del 29/11 con 7-8 jugadores, el cliente se quedó en **5,9 FPS con 0 zombis vivos**, 780 spawns forzados y 711 cargas de assets síncronas.
2. **El cuello principal de esa sesión no era la IA: era la instanciación de entidades.** `EntityAsyncManager.Update` solo procesa la cabeza de la cola; si esa carga no termina, las demás esperan. Cuando llega un paquete de red de una entidad posterior, `World.GetEntity` fuerza `WaitForComplete` y el cliente cae a `Resources.Load` síncrono en el hilo principal. Los zombis de la BM nunca llegaron a aparecer (`Zom: 0`).
3. **La BM no era solo zombis:** en la misma ventana había 235 `EntityLootContainer` y 127 `fallingBlock` pendientes, más ítems. Reducir únicamente el número de zombis no habría resuelto el pico. El límite de 12 es por jugador; con 8 jugadores juntos (parties fusionadas a 80 m) el cupo por cliente es 30, y separados son 96 en total. El `maxAlive="256"` de las etapas altas no es el límite.
4. **La dirección revisada es:** arreglar la cola FIFO y la carga síncrona, precargar assets de entidades y limitar el storm de loot/falling blocks; después medir IA, animación y render. La evidencia está en la sección 13. [C]
5. **El juego ya trae un capturador de rendimiento (`pp`)** con frame time, 1% low, picos, atribución a GC y conteos de entidades. Es la primera herramienta; no requiere escribir código.
6. **Orden de trabajo:** reproducir y medir el storm de instanciación → arreglar la cola → precargar/limitar → volver a medir IA y render. La optimización de assets (mallas, huesos, texturas) sigue siendo la última opción por coste y riesgo.

---

## 1. Alcance, método y niveles de evidencia

### 1.1 Alcance

Esta fase responde a cuatro preguntas:

- ¿Cómo funciona por dentro el sistema de entidades, IA, animación, físicas y actualización de 7D2D?
- ¿Qué opciones de optimización existen en Unity 2022.3 y cuáles son compatibles con la arquitectura del juego?
- ¿Qué se puede modificar realmente con XML, Harmony o assets, y qué requeriría intervención de TFP?
- ¿Qué técnicas tienen sentido para mantener muchos zombis sin degradar la experiencia?

No incluye: escribir el mod, diseñar el mapa, elegir la arquitectura final del proyecto ni usar Wayfinder. Eso es Fase 2.

### 1.2 Niveles de evidencia

| Nivel | Significado |
|---|---|
| **[C] Código/config** | Verificado en el código decompilado de V3.4 o en los XML instalados. |
| **[E] Externo** | Documentación, mods o mediciones de terceros. No reproducido en este equipo. |
| **[H] Hipótesis** | Explicación plausible pendiente de medición. No se presenta como conclusión. |

### 1.3 Fuentes principales

- `Assembly-CSharp.dll` de V3.4.0 decompilado con `ilspycmd` 8.2.0 (≈3.378 archivos `.cs`). Las referencias a archivos y métodos corresponden a esa decompilación.
- `Data/Config/*.xml` del juego instalado (configuración real, no supuestos).
- Logs del cliente en `~/.local/share/7DaysToDie/logs/`.
- Documentación de Unity 2022.3 y mods de terceros citados en la sección 10.

---

## 2. El equipo y la partida que se está investigando

| Elemento | Valor |
|---|---|
| CPU | AMD Ryzen 5 5600G, 6 núcleos / 12 hilos, hasta 4,46 GHz |
| GPU | AMD Radeon RX 6600, 8 GB |
| RAM | 45 GB |
| SO / API | Linux, Mesa 26.0.8, OpenGL Core 4.6 |
| Pantalla | 1920×1080, 100 Hz, VSync off |
| Límite de FPS | 60 |
| Juego | V3.4.0 (b10), Unity 2022.3.62f2, Mono |
| Mods | 26, incluidos `0_TFP_Harmony`, `Quartz`, `ZZZ_BEPoolLogger`, `Combat_Sandbox_FLTR`, `SilentTasks`, `IGP_Resources` (≈5 GB) y packs de assets |
| Luna de Sangre | `BloodMoonEnemyCount = 12` **por jugador**; en la BM analizada, 7-8 jugadores; `BloodMoonDay = 120`, frecuencia 30, rango 0 |
| Gráficos | Calidad 5; sombras, SSAO, SSR, oclusión y hierba desactivados; Dynamic Mesh activo, solo en land claim, distancia 1000; sin impostores |
| Sesión BM analizada | Cliente con 7-8 jugadores; 5,9 FPS mínimos; `Zom: 0`; 780 spawns forzados y 711 cargas síncronas en 44 minutos |

**Consecuencia inmediata:** el equipo es CPU-bound en 1080p según la guía de Tier1Settings citada por la comunidad [E], pero eso es una tendencia general, no una medición de esta partida. La RX 6600 y el Ryzen 5600G pueden perfectamente estar limitados por CPU de un solo hilo en un juego Unity con PhysX y animación en el hilo principal.

**Dato que cambia el diagnóstico:** la partida tiene `BloodMoonEnemyCount = 12` **por jugador** y `BloodMoonDay = 120`. En la sesión de BM del 29/11 había 7-8 jugadores; el cupo por cliente es `min(30, 12 × miembros de la party)`. Juntos (parties fusionadas a 80 m) son 30 vivos por cliente; separados, 12 por cliente y 96 en total. El `maxAlive="8"` es solo el ejemplo comentado de `gamestages.xml`; las etapas altas usan `maxAlive="256"`, y el límite práctico lo pone el cupo por jugador y la party. En esa sesión, además, **no llegó a haber ni un zombi vivo**: el cliente se quedó atascado instanciando entidades. [C]

---

## 3. Arquitectura relevante

### 3.1 Vista general del bucle

7D2D separa dos relojes:

- **Tick de simulación: 20 Hz (50 ms).** Ejecuta la lógica de mundo, spawns, IA directora, buffs y actualización de entidades.
- **Frame de render: el que permita el equipo (aquí, máximo 60 FPS).** Ejecuta `MonoBehaviour.Update`/`LateUpdate`, animación, skinning, físicas de Unity, render y UI.

En `GameManager.UpdateTick()` [C]:

1. Si no ha pasado un tick de simulación, se llama a `World.TickEntitiesSlice()` para repartir el trabajo pendiente de entidades y se sale de `UpdateTick` (el resto del frame continúa).
2. Si ha pasado un tick, se hace `TickEntitiesFlush()`, se ejecuta `World.OnUpdateTick(...)`, se llama a `World.TickEntities(...)`, se dejan caer bloques y se actualiza la visibilidad de entidades.
3. Después del bloque de tick se copian chunks a Unity con un presupuesto de **2.500 µs por frame** en cliente (25.000 µs en servidor dedicado), se actualizan prefabs, partículas, agua, etc.

`World.OnUpdateTick` [C] ejecuta, entre otras cosas: callbacks de chunks, eventos de mundo, `DecoManager`, `MultiBlockManager`, `DynamicMeshConductor`, `worldBlockTicker`, spawns de bioma y `aiDirector.Tick()`. La IA directora (incluida la Luna de Sangre) corre a 20 Hz, no por frame.

### 3.2 Entidades: quién actualiza qué y cuándo

`World.TickEntities(float)` [C] construye una lista con todas las entidades menos el jugador principal, ticks al jugador, llama a `EntityActivityUpdate()` y calcula cuántas entidades repartir por frame según el promedio de frames por tick.

- A 60 FPS hay ~3 frames por tick de 20 Hz. `tickEntityFrameCountAverage ≈ 3`, `num2 ≈ 2`; los `OnUpdateEntity` pendientes se reparten entre los frames intermedios y se vacían en el frame del tick.
- A 20 FPS, `num2 = 0` y se hace `TickEntitiesFlush()`: todas las entidades se actualizan de golpe en el frame del tick.
- **Cada entidad recibe aproximadamente un `OnUpdateEntity` por tick de 20 Hz, no uno por frame de render.** El reparto evita picos, no multiplica la frecuencia. [C]

`World.EntityActivityUpdate()` [C] se ejecuta en cada tick de 20 Hz y, por cada entidad viva:

- Llama a `GetClosestPlayer` y calcula `aiClosestPlayerDistSq`.
- Añade la entidad a la lista `aiClosest` del jugador.
- Ordena la lista por distancia y asigna `aiActiveScale`:
  - `1.0` si está entre las `FastClamp(60 / jugadores, 4, 20)` más cercanas, o a menos de 8 m.
  - `0.3` si está a menos de 15 m.
  - `0.1` en el resto.
- Llama a `emodel.JiggleOn(...)` y `ClothSimOn(...)`.

**Con un solo jugador y solo 12 entidades vivas, las 12 están entre las 20 más cercanas y todas reciben `aiActiveScale = 1.0`.** Si hay animales u otras entidades que compiten por esas 20 posiciones, alguna puede quedar fuera. El throttle por distancia de vanilla no ayuda a 12; solo empieza a repartir cuando hay más de 20 entidades vivas o cuando una entidad queda fuera de las 20 más cercanas. [C]

`EntityAlive.updateTasks()` [C] resta `aiActiveScale` a `aiActiveDelay`; cuando llega a 0, resetea a 1 y ejecuta `aiManager.Update()` o `UAIBase.Update`. Después, en cada tick, ejecuta:

- `PathFinderThread.Instance.GetPath(...)`
- `navigator.SetPath(...)`
- `navigator.UpdateNavigation()`
- `moveHelper.UpdateMoveHelper()`
- `lookHelper.onUpdateLook()`

Por tanto la decisión de IA ocurre a **20 Hz, 6 Hz o 2 Hz** según la escala, mientras navegación y movimiento se actualizan en cada tick. [C]

`EntityAlive.OnUpdateEntity()` [C] (20 Hz) ejecuta buffs, `OnUpdateLive()`, ahogamiento, enfermedades, sonidos, radiación cada 20 ticks y timers de aturdimiento. `EntityAlive.Update()` [C] (cada frame de render) ejecuta root motion, tags de MinEvents, progresión, fade de render y `SetVisible`.

### 3.3 IA, percepción y pathfinding

- La IA de zombis es `EAIManager` (o `UAIBase` si el entity class usa AIPackages). `EAIManager.Update()` mueve `interestDistance`, actualiza tareas y solo construye el nombre de depuración si el menú de debug está activo. [C]
- **El pathfinding no está en el hilo principal.** `AstarManager` arranca workers (`ASPPathFinderThread.StartWorkerThreads`) y `PathFinderThread` usa un hilo dedicado llamado `"Pathfinder"`. Las peticiones se encolan y los resultados se recogen en el tick. [C] Esto contradice la afirmación habitual de que «el pathfinding es single-thread»; lo que es single-thread es la decisión de IA y parte del movimiento/navegación.
- `EntityAlive.CanEntityBeSeen()` [C] hace una comprobación de distancia y cono de visión, mueve **todo el modelo** a la capa `Ignore Raycast` con `SetModelLayer(2)` → `Utils.SetLayerRecursively(...)`, lanza `Voxel.Raycast(...)`, y restaura la capa. Son dos recorridos de toda la jerarquía del modelo por comprobación de visión; el bundle de Arlene contiene 549 transforms entre variantes y gibs, y el modelo activo es un subconjunto. `EntitySeeCache` cachea el resultado, pero el raycast y el cambio de capas se ejecutan cuando la caché expira. [C]
- Los zombis usan `RootMotion = true` en `entityclasses.xml`; `AvatarRootMotion.OnAnimatorMove` acumula `animator.deltaPosition` y el movimiento se aplica con root motion. Cualquier intento de desactivar el Animator en la distancia debe preservar este comportamiento o sustituirlo. [C]

### 3.4 Animación, modelos y LOD

Datos del bundle real `arlene.bundle` (UnityPy 1.25.4) [C]:

| Elemento | Dato |
|---|---|
| Prefab | `ZArlene`, más variantes `ZArleneFeral`, `ZArleneRadiated` y gibs |
| Huesos | 74 en el Avatar |
| SMR por variante | 7 (cuerpo LOD0–LOD3, pelo, ojos) |
| LOD0 | 8.845 vértices, 47.508 índices (≈15.836 triángulos) |
| LOD1 | 11.875 vértices, 24.030 índices (≈8.010 triángulos) |
| LOD2 | 5.281 vértices, 9.597 índices (≈3.199 triángulos) |
| LOD3 | 3.466 vértices, 5.979 índices (≈1.993 triángulos) |
| LODGroup | 4 niveles; umbrales 0.60 / 0.30 / 0.10 / 0.0187 |
| `UpdateWhenOffscreen` | `false` en todos los SMR (ya es el valor correcto) |
| Texturas | albedo 2048×1024, normal 4096×2048, varias máscaras; compartidas entre zombis |
| Ragdoll | 30 `CharacterJoint` y 40 `Rigidbody` en el bundle |

`EntityAlive.PostInit()` [C] busca el `LODGroup` y **cambia el último umbral a `0.003`**. Con un zombi de ≈1,86 m de alto y un FOV vertical típico, los umbrales equivalen aproximadamente a:

| LOD | Umbral | Distancia aproximada |
|---|---|---|
| LOD0 → LOD1 | 0.60 | ≈2,7 m |
| LOD1 → LOD2 | 0.30 | ≈5,4 m |
| LOD2 → LOD3 | 0.10 | ≈16 m |
| LOD3 (tras PostInit) | 0.003 | ≈500 m |

La visibilidad de zombis se corta a 90 m (120 m apuntando). Por tanto **LOD3 no se usa en la práctica**: LOD2 cubre desde ~16 m hasta el corte de render. LOD1 tiene más vértices que LOD0, aunque menos triángulos. [C]

El prefab de zombi viene con `CullUpdateTransforms` (`m_CullingMode = 1`), no con `AlwaysAnimate`. `AvatarController.ResetAnimations()` —que sí fuerza `AlwaysAnimate`— solo se llama desde `EModelBase.DisableRagdoll()` al levantarse de un knockdown, y deja ese modo para el resto de la vida del zombi. `BodyAnimator` es del jugador local, no de los zombis. Por tanto `AlwaysAnimate` es un estado que se acumula tras los knockdowns, no el estado inicial. [C]

`AvatarZombieController.Update()` [C] retorna pronto si `!isVisible` y no hay root motion remoto, pero `LateUpdate()` sigue ejecutándose si el Animator está activo: llama a `UpdateLayerStateInfo()` (4 × `GetCurrentAnimatorStateInfo`) y actualiza partículas de las manos. [C]

`EModelBase` [C] cambia a `SkinQuality.Bone2` solo los SkinnedMeshRenderer que están en `Auto` (el LOD0 del prefab viene con `Bone4`), desactiva sombras de los ojos y reasigna el root bone. `AvatarHumanController.SetVisible()` [C] obtiene todos los renderers con `GetComponentsInChildren<Renderer>(true)` y los activa/desactiva; se llama al cruzar el umbral de fade, no cada frame.

### 3.5 Físicas

- Las entidades que no son jugador **no usan `CharacterController` de Unity**. `Entity.AddCharacterController()` crea un `CharacterControllerKinematic` que envuelve el plugin **Kinematic Character Controller**: `AutoSimulation = false`, `Interpolate = false`, `KinematicCharacterMotor`, `StepHandling = Extra`, `InteractiveRigidbodyHandling = false`, `LedgeAndDenivelationHandling = false`. [C]
- Cada `Move()` usa consultas de PhysX en el hilo principal: `OverlapCapsuleNonAlloc`, `CapsuleCastNonAlloc`, `ComputePenetration` y `Physics.SyncTransforms()`. Son NonAlloc, pero siguen siendo consultas main-thread. [C]
- PhysX arranca con 12 workers en este equipo según el log. [C]
- Cada zombi lleva **11 `Rigidbody`, 10 `CharacterJoint` y 12 `CapsuleCollider`** para el ragdoll; los 40 RB/30 joints del bundle son el total de variantes y gibs. En vida son kinemáticos; el cliente simula el ragdoll local al morir. En Luna de Sangre `timeStayAfterDeath` se divide por 3, así que el cadáver permanece unos **10 s**, no 30. Varias muertes seguidas son el candidato más claro a pico de PhysX. [C][H]

### 3.6 Chunks, malla dinámica y daño a bloques

- La generación de malla dinámica está en hilos de prioridad `Lowest` (`DymeshThread`), con colas concurrentes. [C]
- El consumo en el hilo principal existe igualmente: `GameManager` copia chunks a Unity cada frame. Los 2.500 µs no son un techo duro: una llamada puede vaciar hasta **9 chunks sucios** de la lista 3×3 del jugador antes de comprobar el tiempo (`ChunkManager.cs:604-613`; `ChunkCluster.cs:1133-1159`). [C]
- `Chunk.SetBlock` actualiza bloques, agua, estabilidad (`MultiBlockManager.SetOversizedStabilityDirty`), callbacks y triggers. [C]
- `BlockDamageAIBM = 100` en esta partida: los zombis de Luna de Sangre hacen daño completo a bloques. Cada impacto puede disparar regeneración de malla y recálculo de estabilidad. [C][H]
- `DynamicMesh` está activo, con distancia 1000. `DynamicMeshLandClaimOnly` está en las preferencias, pero **no se lee en código gestionado**: su efecto real no está verificado. El camino síncrono `CreateOpaqueMeshSync` ignora el presupuesto de 2 ms de la corrutina. [C][H]

### 3.7 Luna de Sangre: qué se spawnnea y cuánto

`AIDirectorBloodMoonComponent` crea una `AIDirectorBloodMoonParty` por jugador y las tickea por turnos (`delay = 1 / parties.Count`). [C]

`AIDirectorBloodMoonParty` [C]:

- Spawn a 40 m del jugador, ángulo de 90°, distancia mínima 30 m, radio aleatorio máximo 10.
- `cPartyEnemyMax = 30`.
- `InitParty()` calcula `enemyActiveMax = min(30, BloodMoonEnemyCount * partyMembers.Count)`.
- En cada intento de spawn: `num3 = min(partySpawner.maxAlive, enemyActiveMax)` y solo spawnnea si `zombies.Count < num3`.
- `partySpawner.maxAlive` sale del `spawnGroup` de `gamestages.xml`.

Con `BloodMoonEnemyCount = 12` y un jugador: `enemyActiveMax = 12`. Con 8 jugadores, las parties se fusionan si están a menos de 80 m (`TryAddPlayer`), y el cupo por cliente es `min(30, 12 × miembros)`: **30 vivos si están juntos**, 12 por cliente y **96 en total si están separados**. El `maxAlive` de etapa alta (256) no es el límite práctico; el cupo por jugador y la fusión de parties sí. [C]

Matiz importante: el comentario de ejemplo al inicio de `gamestages.xml` dice `maxAlive="8"` y se ha repetido como si fuera el valor real. Las etapas altas del spawner `BloodMoonHorde` usan `maxAlive="256"`, y el límite práctico lo pone `BloodMoonEnemyCount` por jugador. En una etapa baja, `maxAlive` sí puede ser menor; en día 120 la etapa es alta. [C]

El total de spawns por etapa es mucho mayor que el cupo simultáneo: los grupos de etapa alta usan `num="500"` o `num="999"` y `duration="2"`. El cupo es de vivos, no de totales. Por eso una Luna de Sangre puede durar mucho tiempo aunque solo veas una fracción de los zombis a la vez. [C]

**Lo que pasó en la sesión de 8 jugadores:** el cupo no se alcanzó porque el cliente no podía instanciar. Durante 44 minutos de BM, el log registra 780 `force spawning pending entity` y 711 `loaded again sync`, con `Zom: 0` en todas las lecturas. El cliente estaba cargando e instanciando entidades en el hilo principal, no ejecutando IA de zombis. El detalle está en la sección 13. [C]

Cada zombi de Luna de Sangre se marca con `bIsChunkObserver = true`, es decir, mantiene chunks cargados a su alrededor. [C] Esto es relevante para el coste de streaming y para el mod TMO Performance PLUS, que ataca precisamente la observación de chunks por zombis. [E]

### 3.8 Red: por qué el bug de prioridad no explica esta partida

`NetEntityDistribution.OnUpdateEntities` tiene un typo confirmado en V3.4: calcula la distancia como `x*x + z + z` en vez de `x*x + z*z`. Solo se ejecuta en el servidor cuando `GameManager.enableNetworkdPrioritization` está activo. Afecta a la prioridad de actualización de entidades enviadas a clientes en multijugador. [C]

En single-player no hay clientes remotos que reciban esas posiciones, así que **no es la causa de las caídas de FPS en solitario**. En la sesión de 8 jugadores tampoco explica el pico de 5,9 FPS: el cliente no tenía zombis vivos que priorizar; el cuello era la instanciación. Sigue siendo un bug real y un candidato para una futura versión multijugador. [C]

---

## 4. Qué está confirmado, qué se ha descartado y qué queda abierto

### 4.1 Confirmado por código o configuración

| Hecho | Evidencia |
|---|---|
| El límite de `BloodMoonEnemyCount = 12` es **por jugador**. Con 8 jugadores juntos (parties fusionadas a 80 m) el cupo por cliente es 30; separados, 12 por cliente y 96 en total. | `enemyActiveMax = min(30, 12 * partyMembers)`; `TryAddPlayer`; `cPartyJoinDistance = 80`; `Ply: 8` en el log. |
| En la BM del 29/11 el cliente cayó a 5,9 FPS con **0 zombis vivos**, 780 spawns forzados y 711 cargas síncronas de Resources (mínimo: las de Addressables no se registran). | Log 21:23, ventana 23:33-00:17; `Zom: 0`; `force spawning pending entity`; `loaded again sync`. |
| En el cliente, `EntityAsyncManager.Update` solo procesa la cabeza de la cola; si la primera carga no termina, las demás esperan. | `EntityAsyncManager.cs`: `TryPeek` + `break`. |
| `World.GetEntity` fuerza `EnsureEntity`; si la entidad está pendiente, `WaitForComplete` cae a carga síncrona. | `World.cs:2821`; `EntityAsyncManager.EnsureEntity`; `LoadManager.cs:293`. |
| En la BM analizada, 235 loot containers y 127 falling blocks también estaban pendientes; no era solo un problema de zombis. | Conteo de `force spawning pending entity` por tipo en la ventana de BM. |
| `boot.config` ya tiene `gc-max-time-slice=3`, `gfx-enable-gfx-jobs=1` y `gfx-enable-native-gfx-jobs=1`. | `7DaysToDie_Data/boot.config`. |
| El juego compila con GPU skinning activo; el coste de CPU por zombi es animación/estado/instanciación, no skinning de vértices en CPU. | `PlayerSettings.gpuSkinning = true` en `data.unity3d`. |
| Las entidades se actualizan a ~20 Hz, repartidas entre frames; no una vez por frame. | `TickEntities`, `TickEntitiesSlice`, `TickEntitiesFlush`. |
| Con 12 entidades vivas y un jugador, todas reciben IA a escala 1.0 (20 Hz). | `FastClamp(60/1, 4, 20) = 20`. |
| El pathfinding tiene un hilo dedicado; la decisión de IA y el movimiento no. | `ASPPathFinderThread`, `PathFinderThread`. |
| El prefab de zombi usa `CullUpdateTransforms`; `ResetAnimations()` lo pasa a `AlwaysAnimate` solo tras un knockdown y lo deja así. `BodyAnimator` es del jugador local. | Bundle de Arlene (`m_CullingMode=1`); `EModelBase.DisableRagdoll()`. |
| `UpdateWhenOffscreen` ya está desactivado en los SMR. | Bundle de Arlene; `m_UpdateWhenOffscreen = false`. |
| LOD3 queda prácticamente inutilizado por el umbral 0.003. | `EntityAlive.PostInit`, LODGroup del prefab. |
| Las físicas de entidades son consultas PhysX en el hilo principal. | `CharacterControllerKinematic`, KCC. |
| La malla dinámica se genera en hilos; la copia a Unity ocurre cada frame y puede vaciar hasta 9 chunks antes de mirar el tiempo. | `GameManager`, `ChunkManager`, `ChunkCluster`. |
| El bug de prioridad de red es exclusivo del servidor multijugador y no explica el storm de instanciación. | `NetEntityDistribution.OnUpdateEntities`. |
| `Resources.UnloadUnusedAssets` tardó 0 ms en las seis ejecuciones del log. | Log del 29/11. |

### 4.2 Descartado como causa principal (con la evidencia disponible)

- **«Hay demasiados zombis»:** en la BM de 8 jugadores no había ninguno vivo; el problema era la cola de instanciación. En la sesión de solo del 20:21, en cambio, 12 zombis coincidieron con una lectura de 54 FPS, así que el coste por zombi no es despreciable; simplemente no era el cuello de la BM de 5,9 FPS.
- **«El pathfinding bloquea el hilo principal»:** hay hilo dedicado; lo que queda en el hilo principal es la decisión, la navegación y el movimiento.
- **«El bug de red causa los tirones en single-player»:** solo afecta a la distribución a clientes remotos.
- **«`UpdateWhenOffscreen` está mal configurado»:** ya está en `false`.
- **«Las sombras son el problema»:** `ShadowQuality = 0` y `ShadowDistance = 0`; no hay sombras dinámicas que recortar.
- **«`UnloadUnusedAssets` provoca picos»:** 0 ms en las ejecuciones registradas.
- **«La IA es el cuello de la BM de 5,9 FPS»:** no había zombis vivos; la IA no podía ser el coste principal de esa sesión.

### 4.3 Abierto: hipótesis que hay que medir

| Hipótesis | Por qué es plausible | Cómo se comprueba |
|---|---|---|
| El equipo está limitado por GPU, no por CPU. | 1080p con RX 6600 y sombras off; el coste de skinning y overdraw puede pesar. | Bajar resolución a 720p y repetir; si los FPS no suben, es CPU. |
| El Animator y los callbacks de ~30 zombis son el coste sostenido dominante en cliente. | 6 callbacks + `OnAnimatorMove` y ~14-15 llamadas nativas al Animator por zombi/frame. | Perfilar `Animator`, `SkinnedMeshRenderer`, `AvatarZombieController.LateUpdate`; comparar `CullUpdateTransforms` vs `CullCompletely` en un prototipo. |
| Los ragdolls de las muertes producen picos. | 11 RB, 10 joints y 12 cápsulas por zombi; el cadáver dura ~10 s en BM. | Capturar picos de frame time al matar grupos; probar límite de ragdolls. |
| La malla dinámica y la estabilidad de bloques cuestan durante el asedio. | Hasta 9 chunks sucios por llamada antes de mirar el tiempo; `BlockDamageAIBM=100`; Dynamic Mesh activo. | `pp` con y sin Dynamic Mesh; cronometrar `CopyChunksToUnity` y estabilidad. |
| Algún mod añade parches por frame sobre entidades. | 26 mods, varios con Harmony; el caso ShockShader de Kitsune costaba 25 µs/zombi/frame. | `kperf` o un profiler de parches; bisección con copia del save. |
| Hay picos de GC. | `ALLOC_TEMP_MAIN` con 26.934 overflows acumulados en el log; allocaciones en bucles de entidades. | `pp` atribuye picos a GC; `mem gc` y `mem log`. |
| El cuello está en un solo hilo de Unity/PhysX. | El juego es CPU-bound en un hilo principal; PhysX y animación comparten frame. | `perf record` + `pp`; comparar CPU total vs frame time. |
| Tras arreglar la cola, la IA/render serán el siguiente cuello. | La BM de 5,9 FPS no llegó a tener zombis; una vez instanciados, vuelven el tick, la animación y el render. | Repetir la misma BM con la cola corregida y `pp`; comparar `Zom` y 1% low. |
| El contador de instancias queda alto tras la BM (1.298 con 12 entidades en el mundo); puede haber retención/leak de handles. | `inst` no baja al terminar la BM; `EntityAsyncManager` retiene handles y entidades. | Instrumentar `requestQueue.Count`/`requestIdMap.Count` y forzar GC; comprobar si baja. |

---

## 5. Posibilidades reales de modificación

### 5.1 XML: qué se puede cambiar sin código

| Sistema | Archivos | Se puede | No se puede |
|---|---|---|---|
| Spawns de Luna de Sangre | `gamestages.xml`, `spawning.xml`, `entitygroups.xml` | `maxAlive`, `num`, `duration`, `interval`, composición de grupos | Cambiar el algoritmo de reparto por frames ni la IA |
| Zombis | `entityclasses.xml`, `entitygroups.xml` | Vida, velocidad, buffs, `RootMotion`, `HasDeathAnim`, tamaño, loot, AIPackages | Cambiar el Animator, el LODGroup o el tick de entidades |
| Bloques y estabilidad | `blocks.xml`, `materials.xml`, `physicsbodies.xml` | Resistencia, daño, materiales, cuerpos físicos | Saltarse el recálculo de estabilidad o la regeneración de malla |
| Spawns de bioma | `biomes.xml` | Ratios y grupos | Prioridad de actualización de entidades |
| Opciones de partida | `serverconfig.xml`, sandbox | `MaxSpawnedZombies`, `BloodMoonEnemyCount`, `BlockDamageAI`, `BlockDamageAIBM` | Frecuencia de tick, culling, GC |
| UI | `XUi` | Paneles, avisos, debug | Rendimiento del render 3D |

### 5.2 Harmony: qué se puede cambiar con código

Harmony está disponible en `Mods/0_TFP_Harmony` y el backend es Mono, así que se puede parchear casi cualquier método administrado (con las salvedades habituales de métodos inlined o genéricos problemáticos). [C] Se puede:

- Cambiar la frecuencia o el presupuesto de IA (`EntityActivityUpdate`, `updateTasks`).
- Evitar el cambio de capas de `CanEntityBeSeen` o reducirlo a colliders.
- Ajustar `LODGroup` y `Animator.cullingMode` en runtime.
- Saltar o limitar ragdolls, partículas y renderers cosméticos.
- Limitar la copia de mallas dinámicas o la estabilidad durante la Luna de Sangre.
- Instrumentar tiempos por método (un `kperf` propio) y volcar contadores.

Límites y riesgos:

- Un parche por frame en un método caliente puede costar más que el problema que intenta resolver.
- Los transpilers son frágiles ante actualizaciones del juego; los prefix/postfix con `Prepare` y comprobaciones de nulidad son más seguros.
- En multijugador hay que separar cliente y servidor: un parche visual no debe ejecutarse en el servidor dedicado, y un parche de spawns debe ejecutarse en el servidor.
- El juego usa EAC; como cualquier mod de código, requiere EAC desactivado.
- Los mods de terceros pueden parchear los mismos métodos. Hay que probar con los 26 mods instalados, no solo con vanilla.

### 5.3 Assets: qué se puede cambiar y a qué coste

Se puede inspeccionar y, en teoría, reemplazar mallas, texturas, materiales, LODs y animaciones en los bundles de Addressables. [C] Pero:

- Hace falta **idealmente exactamente Unity 2022.3.62f2** (o una versión compatible) para construir bundles que el juego cargue sin romper shaders y referencias.
- Los shaders de 7D2D son personalizados; reemplazar materiales sin ellos produce objetos rosas o errores.
- Reducir huesos obliga a rehacer bind poses, animaciones y ragdoll; no es un simple decimado.
- El juego actualiza bundles con cada versión; un mod de assets puede quedar inservible tras un parche.
- El beneficio es real (menos vértices, menos memoria, menos skinning), pero el coste y el riesgo son los más altos de la lista.

**Recomendación:** no empezar por aquí. Primero medir; después probar cambios en runtime (LOD thresholds, culling, SMR cosméticos), que no requieren reconstruir bundles. Los assets quedan para Fase 3, solo si las medidas demuestran que el render/skinning es el cuello.

---

## 6. Técnicas aplicables, clasificadas

La tabla ordena por **impacto esperado / esfuerzo / riesgo**, no por preferencia. «Impacto» es una estimación cualitativa basada en la arquitectura; solo la medición lo confirma. La segunda pasada (sección 13) añade tres prioridades P0 que no estaban en la primera tabla.

| # | Técnica | Qué ataca | Impacto esperado | Esfuerzo | Riesgo | Fase |
|---|---|---|---|---|---|---|
| 0.1 | Arreglar la cola FIFO de `EntityAsyncManager.Update` (procesar todos los handles listos, no solo la cabeza) | Instanciación de entidades en cliente | Alto | Bajo–Medio | Bajo | 2 |
| 0.2 | Precargar assets de entidades de BM (`prefabEntityZ`, loot, falling block) | Cargas síncronas en main thread | Alto | Medio | Bajo | 2 |
| 0.3 | Limitar/mergear loot containers y falling blocks pendientes | Storm de entidades no-zombi | Medio–Alto | Medio | Medio | 2 |
| 1 | Captura `pp` + auditoría de mods | Diagnóstico | Alto (decisión) | Bajo | Ninguno | 1 |
| 2 | `CanEntityBeSeen`: mover solo colliders a Ignore Raycast | Coste de visión por IA | Medio | Bajo | Medio en host con render | 2 |
| 3 | Ajustar umbrales LOD / forzar LOD2 antes | Vértices y draw calls | Bajo–Medio | Bajo | Bajo (visual) | 2 |
| 4 | Desactivar SMR cosméticos (pelo, ojos) a distancia | Draw calls/skinning | Bajo–Medio | Bajo | Bajo | 2 |
| 5 | Culling de Animator para zombis lejanos | Animación/skinning | Medio–Alto | Medio | Alto (root motion) | 2 |
| 6 | Limitar ragdolls simultáneos o desactivarlos a distancia | Picos de PhysX | Medio | Medio | Medio (visual) | 2 |
| 7 | Throttle de IA para zombis lejanos | Decisiones de IA | Bajo a 12; alto a 45+ | Bajo | Medio (gameplay) | 2–3 |
| 8 | Suavizar estabilidad / limitar regeneración de malla en BM | Picos de chunks/física | Medio | Medio | Bajo–Medio | 2 |
| 9 | Reducir allocaciones y revisar GC incremental | Picos de GC | Bajo–Medio | Medio | Bajo | 2 |
| 10 | Reducir el anillo de spawn de 40 m | Pathfinding y chunks | Bajo–Medio | Bajo | Bajo | 2 |
| 11 | Desactivar `bIsChunkObserver` en zombis BM | Chunks mantenidos | Medio | Bajo | Alto (pathing/render) | 3 |
| 12 | Reemplazar mallas/texturas/huesos | Render y memoria | Alto | Muy alto | Alto | 3 |
| 13 | Arreglar prioridad de red | Multijugador | 0 en SP; relevante en MP | Bajo | Bajo | Futuro MP |

### 6.1 Por qué el throttle de IA no es la primera bala

Con 12 zombis (y sin otras entidades compitiendo por las 20 posiciones), todos reciben escala 1.0. Un throttle adicional solo actuaría bajando la frecuencia de todos o de los que estén lejos, lo que cambia comportamiento (tardan más en detectar, reaccionar o llegar). El coste medido por Kitsune con ~45 zombis bajó de 73 a 55 µs por tick y la IA de 9,0 a 4,8 ms/s [E], pero ese escenario tiene más entidades y una distribución de distancias distinta. A 12, el beneficio esperado no compensa el riesgo de gameplay. Si en el futuro el objetivo es 30–60 zombis, cambia el cálculo.

**Orden de magnitud:** 12 zombis × 20 ticks/s × 73 µs ≈ 17,5 ms de CPU por segundo, unos 0,3 ms por frame a 60 FPS. Incluso si la cifra se queda corta, no es el grueso de un frame de 16,7 ms. Es una estimación externa, no una medición de este equipo, pero basta para no empezar por la IA.

### 6.2 Por qué el culling de Animator no es trivial

`RootMotion = true` significa que el desplazamiento de los zombis sale de la animación. `CullUpdateTransforms` desactiva retargeting, IK y escritura de transforms cuando el renderer no es visible; `CullCompletely` detiene todo. Si se aplica sin más, los zombis lejanos pueden dejar de avanzar o de sincronizar su posición. Opciones a prototipar:

- No forzar `AlwaysAnimate`: el prefab ya usa `CullUpdateTransforms`. Hay que evitar que `ResetAnimations()` deje a los zombis en `AlwaysAnimate` tras un knockdown, y probar `CullUpdateTransforms`/`CullCompletely` solo en cliente remoto, nunca en el servidor que necesita el root motion.
- Sustituir el root motion por movimiento de código en la distancia; es un cambio profundo y arriesgado.
- Bajar la frecuencia de actualización del Animator sin cambiar el culling; Unity no expone un «update rate» por Animator, así que requeriría desactivar/reactivar o un sistema propio.
- Medir primero cuánto cuesta realmente el Animator; si es pequeño, no merece la pena.

### 6.3 Por qué el LOD es una palanca fácil pero limitada

Cambiar los umbrales del `LODGroup` en `PostInit` es barato y no requiere assets. Pero LOD2 ya se usa desde ~16 m y LOD3 no se usa; el ahorro de pasar antes a LOD2/LOD3 es de unos miles de vértices por zombi. Con 12 zombis en solo y una RX 6600, probablemente no sea el cuello, pero es una prueba de bajo riesgo para descartar. [C]

### 6.4 Malla dinámica y estabilidad: el sospechoso específico de la Luna de Sangre

La Luna de Sangre combina tres cosas que no ocurren en una noche normal:

- 12 zombis por jugador (hasta 96 con 8 jugadores) golpeando bloques con `BlockDamageAIBM = 100`.
- Una base en land claim, donde Dynamic Mesh sí regenera.
- Ragdolls y partículas de muerte.

La copia de chunks a Unity ocurre cada frame y puede vaciar hasta 9 chunks sucios de la lista 3×3 antes de comprobar el tiempo, así que los 2.500 µs no son un techo duro. Si el asedio genera regeneraciones cada pocos frames, el coste puede aparecer como tirones intermitentes, no como una caída constante. La solución de SteadyFrame (suavizar estabilidad) [E] apunta a este mismo sistema. Es una hipótesis fuerte, pero necesita medición: `pp` con Dynamic Mesh on/off y correlación de picos con `CopyChunksToUnity`.

### 6.5 GC y allocaciones

`pp` atribuye un pico a GC si el heap baja más de 0,5 MB en la ventana del pico. Es la forma más directa de saber si los tirones son de GC. En el código hay allocaciones evitables en bucles calientes, por ejemplo el `List.Sort(Comparison<T>)` de `EntityActivityUpdate` (puede crear un `ComparisonComparer<T>` por llamada) y `GetComponentsInChildren` en `SetVisible` (solo al cambiar visibilidad). No son la causa probable a 12 zombis, pero un perfil lo dirá. [C]

---

## 7. Medición: el plan concreto

### 7.1 Herramienta incluida en el juego: `pp`

`PerformanceProfiler` [C] captura, por frame:

- Frame time (ms), FPS medio, 1% low, 0,1% low, 5% low.
- Desviación estándar y coeficiente de variación.
- Violaciones de frame pacing (>20% y >50%).
- Picos: duración, frame time máximo, múltiplo sobre la línea base, atribución a GC y caída del heap.
- Memoria: heap GC, RSS, memoria de texturas, streaming.
- Conteos: chunks, GameObjects de chunks mostrados, enemigos, entidades, instancias, ítems.
- Tiempo desde la carga del nivel.

Se controla con `pp start [fps]`, `pp stop` o `pp` para alternar; el argumento de `start` es el FPS objetivo de la captura, no su duración. Guarda CSV en `PerformanceCaptures/<fecha>/` dentro de la ruta de datos del juego; el log imprime la ruta exacta. [C]

**Protocolo mínimo:**

1. Copia el save a un slot de prueba. No experimentes sobre la partida principal.
2. Anota mods, ajustes gráficos, resolución, `BloodMoonEnemyCount`, día y gamestage.
3. Haz una captura por fase: 10 minutos antes de la Luna, desde el inicio hasta el pico, y 5 minutos después. Para cada fase, `pp start 60` y `pp stop`.
4. Repite 3 veces la misma fase (misma posición, misma hora) para separar ruido de señal.
5. Guarda los CSV y un `medicion.md` con la hipótesis de cada prueba.

### 7.2 Matriz de pruebas para separar CPU, GPU y sistemas

| Prueba | Qué cambia | Qué demuestra |
|---|---|---|
| Resolución 1280×720 vs 1920×1080 | Carga de GPU | Si los FPS no suben, el límite es CPU. |
| `LimitFpsInGame = 0` | Techo de 60 FPS | Muestra el coste real; a 60 fps el frame time está recortado. |
| `taskset -c 0-3` vs todos los hilos | Menos núcleos para el cliente | Si el pico empeora, el cuello escala con CPU disponible. |
| Bajar la frecuencia máxima (`cpupower frequency-set -u 3.0GHz`, con permisos) | Menos MHz | Aísla el efecto de la frecuencia por núcleo. |
| `perf stat -p <pid>` durante la BM | IPC, cache misses, context switches | Confirma si el main thread está limitado por cómputo, memoria o bloqueo. |
| Dynamic Mesh off / on | Malla y chunks | Correlación de picos con regeneración. |
| Solo `0_TFP_Harmony` (copia del save) | Mods | Coste agregado de los 26 mods. |
| `BloodMoonEnemyCount = 12` vs 24 | Entidades | Escalado real; a 12 vs 24 se ve la pendiente. |
| Noche normal vs Luna de Sangre | Sistemas BM | Aísla spawns, IA directora, música, block damage. |
| Mirar al suelo vs mirar a la horda | Render/skinning | Si mirar a la horda cae y al suelo no, el coste es de render. |

**Precaución:** quitar mods que añaden bloques, ítems o entidades puede corromper o alterar un save. Usa una copia desechable y no la partida principal.

**Para probar la hipótesis de CPU débil sin otra máquina:** limita el cliente a 4 hilos con `taskset -c 0-3` y repite la misma BM; después limita la frecuencia con `cpupower` si tienes permisos. Si el mínimo de 5,9 FPS empeora y los `loaded again sync` aumentan, el cuello escala con CPU. `perf stat` puede confirmar si el main thread está bloqueado en cargas o en cómputo. No cambies el servidor y el cliente a la vez si quieres aislar cuál se degrada.

### 7.3 Profiling por método

`pp` dice *cuándo* y *cuánto*, no *qué método*. Para atribuir coste:

- **KitsuneServerPerf `kperf`** [E]: perfilador Harmony que mide `World.TickEntities`, `EntityBuffs.Tick`, `EffectManager.GetValue` y los parches de todos los mods. Es server-side; en single-player el servidor corre en el mismo proceso, así que puede ser útil, pero no está verificado en V3.4 ni con estos 26 mods.
- **Mod propio de cronómetros Harmony** (Fase 2): prefijos/postfijos con `Stopwatch` alrededor de los métodos candidatos, volcado cada N segundos. Es la opción controlada y compatible; no se implementa en Fase 1.
- **`perf record -F 99 -g -p <pid>`** [E]: muestreo nativo. Mono JIT puede no resolver nombres administrados, pero sí Unity, PhysX, Mesa y las funciones nativas; sirve para ver si el tiempo está en el hilo principal, en workers o en el driver.
- **`profiling 300`** [C]: activa el Profiler de Unity durante 300 frames y escribe un log binario. En builds de release puede no contener datos; hay que probarlo, no asumirlo.
- **`mem gc`, `mem log`** [C]: estado del GC, modo incremental, nº de colecciones y log periódico de memoria.

### 7.4 Señales que ya aparecen en los logs

- `UnloadUnusedAssets` a 0 ms en seis ocasiones: descarta esa causa. [C]
- `ALLOC_TEMP_MAIN` con 26.934 overflows acumulados y picos de 8 MB: indica churn de allocator temporal, pero es un acumulado de toda la sesión; no prueba un pico concreto. [C]
- Solo 10 errores, casi todos `Transform 'Attachments' not found` en prefabs de armas de mods: ruido cosmético, no spam de excepciones. [C]
- No hay líneas `BloodMoonParty` en el log analizado: **no se ha capturado una Luna de Sangre real**. Cualquier conclusión sobre el pico de BM es todavía una hipótesis. [C]

---

## 8. Herramientas y tecnologías necesarias

| Herramienta | Uso | Estado |
|---|---|---|
| .NET SDK 8 | Compilar el mod y ejecutar `ilspycmd` | Instalado (`8.0.104`) |
| `ilspycmd` 8.2.0 | Decompilar `Assembly-CSharp.dll` | Instalado en `/tmp/opencode/tools`; ejecutar con `DOTNET_ROLL_FORWARD=Major` |
| Harmony (`0Harmony.dll`) | Parches en runtime | Incluido en `Mods/0_TFP_Harmony` |
| `mcs` / `dotnet build` | Compilación | `mcs` disponible; el proyecto puede usar csproj |
| UnityPy 1.25.4 | Inspeccionar bundles y prefabs | Instalado en `/tmp/opencode/unitypy-venv` |
| `pp`, `mem`, `profiling` | Medición in-game | Incluidos en el juego |
| `perf` | Muestreo nativo en Linux | Disponible en el sistema |
| Unity 2022.3.62f2 | Reconstruir bundles (solo Fase 3) | No instalado |
| KitsuneServerPerf / `kperf` | Arte previo y perfilador | Externo; CC BY-NC-SA; no copiar código |

**Build del mod (Fase 2):** DLL contra `Assembly-CSharp.dll`, `UnityEngine.*.dll` y `0Harmony.dll`; `ModInfo.xml` con `Name`, `DisplayName`, `Version`, `SkipWithAntiCheat`; carpeta en `Mods/`. Para single-player, el mod puede ser cliente+servidor en el mismo proceso; para multijugador, separar lógica de servidor y de cliente.

---

## 9. Propuestas de solución y hoja de ruta

### 9.1 Fase 1.5 — medir antes de escribir

**Objetivo:** saber si el frame está limitado por CPU o GPU, y cuánto del pico de BM viene de la instanciación de entidades frente a IA/render.

Entregables:

- 3 capturas `pp` de referencia (pre-BM, BM, post-BM) en CSV.
- Una captura con resolución reducida y otra con Dynamic Mesh off.
- Conteo de `force spawning pending entity` / `loaded again sync` por minuto y por tipo de entidad.
- Un informe de 1 página con: FPS medio, 1% low, picos, GC atribuido, `Zom`, `Ent`, `inst`, cola pendiente y conclusión CPU/GPU.

**Criterio de salida:** una hipótesis principal y una secundaria, con datos. Sin eso, no se parchea.

### 9.2 Fase 2 — prototipos de bajo riesgo

Orden revisado tras la segunda pasada:

1. **Perfilador de la cola de entidades** (Harmony + `Stopwatch`): `EntityAsyncManager.Update`, `EnsureEntity`, `ResourceRequestTask.CompleteNow`, `World.GetEntity`, `GameManager.Update`; volcar `requestQueue.Count`, `requestIdMap.Count`, sync loads y `Entity.InstanceCount`. Sin cambios de gameplay.
2. **P0: cola FIFO sin bloqueo de cabeza.** Reimplementar `EntityAsyncManager.Update` para completar cualquier handle listo, no solo el primero. Verificar que no se pierden entidades ni paquetes de red, y que `Zom` sube en la BM.
3. **P1: precarga de assets de BM.** Cargar antes de la BM los prefabs de zombis, loot containers y falling blocks; medir si bajan los `loaded again sync`.
4. **P2: storm no-zombi.** Separar/priorizar la cola de zombis y limitar/mergear loot containers, falling blocks e ítems pendientes; probar `BlockDamageAIBM` como referencia, sin cambiar el default del mod.
5. **Sight check sin recorrer la jerarquía:** mover solo colliders o usar una máscara de capas. Verificar que la visión no atraviesa paredes ni ve a través de bloques.
6. **LOD y SMR cosméticos, ragdoll cap, Dynamic Mesh/estabilidad y GC:** solo después de que la cola esté corregida y se vuelva a medir.

Cada prototipo debe tener:

- Una medida antes/después con el mismo save/servidor y la misma BM.
- Un interruptor en XML para desactivarlo.
- Un límite claro de comportamiento: qué entidades cambian y a partir de qué distancia.
- Compatibilidad probada con los 26 mods, no solo con vanilla.

### 9.3 Fase 3 — objetivos mayores

- **Assets:** mallas LOD más agresivas, texturas más pequeñas, menos huesos o animaciones simplificadas. Solo si la medición demuestra que render/skinning es el cuello y después de resolver el pipeline de bundles con Unity 2022.3.62f2.
- **Chunk observers:** evaluar desactivar `bIsChunkObserver` en zombis BM; alto riesgo de pathing y carga de chunks.
- **Multijugador:** arreglar la prioridad de red y separar parches cliente/servidor. No es el objetivo de esta partida, pero el bug está confirmado.

### 9.4 Criterios de aceptación del mod (para Fase 2)

- Mejora medible en **1% low** y en picos, no solo en FPS medio.
- En la BM de prueba, `Zom` deja de ser 0: los zombis aparecen; no se reduce la cantidad por defecto.
- Los `loaded again sync` bajan de forma clara y `inst` deja de crecer sin límite.
- Mismos zombis vivos y misma cadencia de spawn; no reducir cantidad por defecto.
- Comportamiento intacto para zombis a menos de 15 m: IA, animación, colisión, ataque.
- Sin excepciones nuevas en el log.
- Sin corrupción de save; probado en copia.
- Compatible con los 26 mods instalados y con una partida vanilla.
- Cada optimización se puede desactivar por XML.

---

## 10. Referencias y arte previo

### 10.1 Documentación y código local

- `Data/Config/gamestages.xml`, `spawning.xml`, `entityclasses.xml`, `entitygroups.xml`, `serverconfig.xml`.
- `Assembly-CSharp.dll` decompilado (V3.4.0). Métodos citados: `World.TickEntities`, `World.EntityActivityUpdate`, `World.SetEntitiesVisibleNearToLocalPlayer`, `World.GetEntity`, `EntityAlive.updateTasks`, `EntityAlive.OnUpdateEntity`, `EntityAlive.CanEntityBeSeen`, `EntityAlive.VisiblityCheck`, `EntityAlive.PostInit`, `AvatarController.ResetAnimations`, `AvatarZombieController.LateUpdate`, `Entity.AddCharacterController`, `AIDirectorBloodMoonParty`, `AIDirectorGameStagePartySpawner`, `EntityAsyncManager`, `EntityFactory.CreateEntityOperation`, `LoadManager.ResourceRequestTask`, `PerformanceProfiler`.
- Logs: `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-29__21-23-00.txt` (BM de 7-8 jugadores, 23:33-00:17), `...20-21-48.txt` (sesión de solo con 11-19 zombis), `...20-47-10.txt` (sin zombis) y `...2026-11-30__00-43-18.txt`.

### 10.2 Documentación de Unity

- [AnimatorCullingMode](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/AnimatorCullingMode.html): `AlwaysAnimate`, `CullUpdateTransforms`, `CullCompletely`.
- [SkinnedMeshRenderer.updateWhenOffscreen](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/SkinnedMeshRenderer-updateWhenOffscreen.html).
- [LODGroup](https://docs.unity3d.com/2022.3/Documentation/Manual/class-LODGroup.html).
- [Unity Profiler](https://docs.unity3d.com/2022.3/Documentation/Manual/Profiler.html).

### 10.3 Mods y mediciones de terceros

- **KitsuneServerPerf** — <https://github.com/Kitsune-Den/KitsuneServerPerf> [E]. Perfilador `kperf` y parches server-side: bug de prioridad de red, sight check solo colliders, throttle de IA, filtros para mods concretos. Mediciones con ~45 zombis: tick de entidad 73 → 55 µs; IA 9,0 → 4,8 ms/s. Licencia CC BY-NC-SA 4.0: se puede estudiar, no copiar sin respetar la licencia.
- **SteadyFrame** — <https://www.nexusmods.com/7daystodie/mods/11598> [E]. Mod server-side para V3.0.1: presupuesto de IA, suelo de repath, suavizado de estabilidad, anillo de spawn más ajustado y gobernador opcional. Su propia descripción indica que no estaba probado en una Luna de Sangre en vivo en el momento de la ficha. Es el arte previo más cercano, pero ataca el tick del servidor, no específicamente el FPS del cliente.
- **TMO Performance PLUS** — <https://www.nexusmods.com/7daystodie/mods/7170> [E]. Desactiva la observación de chunks por zombis, duplica la estabilidad de bloques y elimina clutter; puede solaparse con otras optimizaciones y no está verificado en V3.4.
- **Tier1Settings** y guías de hosting [E]: el juego suele estar limitado por CPU en 1080p; sombras, SSR, reflejos y SSAO tienen coste; Dynamic Mesh se reporta como fuente de tirones. Son tendencias, no mediciones de este equipo.

### 10.4 Nota sobre las afirmaciones de la comunidad

Las guías de hosting repiten que «el pathfinding es single-thread». El código de V3.4 muestra un hilo dedicado para pathfinding; la decisión de IA y la navegación sí están en el hilo principal. No se deben usar afirmaciones de guías como evidencia de arquitectura sin contrastarlas con el código. [C]

---

## 11. Preguntas abiertas

1. ¿Las caídas son de CPU o de GPU? Sin la prueba de resolución no se puede saber.
2. ¿Ocurren al empezar la BM, durante el asedio, al matar grupos o al regenerar chunks? `pp` con timestamps lo responde.
3. ¿Cuánto cuesta realmente el Animator de 12 zombis en este equipo? No hay medición.
4. ¿Los 26 mods añaden parches por frame? Hay que perfilarlos, no suponerlo.
5. ¿El coste de `CanEntityBeSeen` es relevante a 12 zombis? La caché de visión puede hacerlo pequeño; el perfil lo dirá.
6. ¿Se puede aplicar culling de Animator sin romper el root motion? Requiere prototipo y prueba de movimiento.
7. ¿Merece la pena reemplazar assets o basta con cambios en runtime? Depende del perfil de GPU/skinning.
8. ¿El objetivo futuro es 12, 30 o 60 zombis? El diseño cambia: a 12 se prioriza render y estabilidad; a 60, IA y tick de entidades.
9. ¿La cola FIFO es la causa principal del pico o solo un amplificador? El log muestra que ocurrió; el prototipo P0 lo confirma.
10. ¿Por qué `inst` queda en 1.298 con solo 12 entidades en el mundo tras la BM? Puede ser retención de handles o un leak de entidades; hay que instrumentarlo.
11. ¿Los 26 mods agravan la carga de assets y la cola, o el mecanismo aparece también en vanilla? Probar la misma BM con una instalación limpia.12. ¿La precarga de assets elimina los `loaded again sync` o solo los reduce? Medir con `pp` y con el contador de la cola.

---

## 12. Conclusión

La hipótesis inicial —«los modelos, la cantidad de entidades y la IA saturan la CPU»— era razonable, pero la primera pasada se quedó en el tick de entidades y no miró el log de la BM real. La segunda pasada encuentra un cuello más específico: **la instanciación de entidades en el cliente**. En la BM del 29/11 con 7-8 jugadores, el cliente cayó a 5,9 FPS con **0 zombis vivos**, 780 spawns forzados y 711 cargas síncronas. El juego no estaba simulando una horda: estaba atascado creando entidades.

Eso no invalida el resto del análisis; lo reordena. Cuando los zombis lleguen a existir, el tick, la IA, la animación y el render vuelven a la lista. Pero el primer objetivo del mod debe ser **desatascar la cola de instanciación**, no reducir la IA ni reemplazar modelos.

El orden correcto es:

1. Reproducir la BM de 8 jugadores con `pp` y contar `force spawning pending entity` / `loaded again sync`.
2. Arreglar la cola FIFO y precargar assets; verificar que `Zom` deja de ser 0 y que `inst` deja de crecer.
3. Volver a medir IA, animación y render con los zombis ya presentes.
4. Dejar los assets para el final.

La Fase 2 solo debe empezar cuando exista una captura de referencia y una hipótesis principal sostenida por datos. Ahora hay una: la cola de instanciación.

---

## 13. Anexo: segunda pasada — la tormenta de instanciación

### 13.1 La evidencia del log

Sesión `output_log_client__2026-11-29__21-23-00.txt`, Luna de Sangre del día 120:

| Dato | Valor |
|---|---|
| Jugadores | 7-8 (`Ply: 8` al inicio de la BM, 7 después) |
| Ventana de BM | 23:33:11 → 00:17:13 (44 min) |
| `BloodMoonEnemyCount` | 12 por jugador; potencial 84-96 |
| Zombis vivos durante la BM | **0** (`Zom: 0` en todas las lecturas) |
| FPS mínimo | **5,87** |
| Entidades en el mundo en el mínimo | 264 (`Ent`) |
| Instancias de entidad en el mínimo | 1.168 (`inst`) |
| `force spawning pending entity` | **780** |
| `loaded again sync` | **711** |
| Loot containers pendientes | ~235 (Strong + Regular + Soldier + Thug) |
| Falling blocks pendientes | 127 |
| Zombis pendientes | ~400, repartidos en ~30 tipos |

Secuencia: la BM empieza con 80-90 FPS y 11-14 entidades. A medida que se acumulan los spawns pendientes, `inst` sube de 166 a 1.168 en el mínimo (1.289 al final) y los FPS caen de 90 a 5,9. Los zombis no aparecen: `Zom` se queda en 0. Cuando la BM termina y la cola se vacía, `Ent` baja de 282 a 25 y los FPS se recuperan progresivamente hasta 81. Es una curva de instanciación, no de IA.

Para no sobregeneralizar: en otra sesión de solo (`output_log_client__2026-11-29__20-21-48.txt`) con 11-19 zombis vivos se leyó un mínimo de 54 FPS. No era una BM y no prueba causalidad, pero confirma que 12 zombis sí tienen un coste perceptible en este equipo; el 5,9 de la BM no se explica por ese coste, sino por la cola.

### 13.2 El mecanismo, en código

1. `EntityAsyncManager.Update()` mira **solo la cabeza** de `requestQueue` con `TryPeek`. Si el primer `EntityCreateHandle` no está listo, hace `break` y no procesa los siguientes. Es una cola FIFO con bloqueo de cabeza. [C]
2. `World.GetEntity()` llama a `entityAsyncManager.EnsureEntity(id)` antes de buscar la entidad. Si el handle está pendiente, `EnsureEntity` hace `WaitForComplete()`. [C]
3. `EntityCreateHandle.WaitForComplete()` termina llamando a `ResourceRequestTask.CompleteNow()`. Si la carga asíncrona sigue pendiente, `CompleteNow` **cancela el async y hace `Resources.Load` síncrono** en el hilo principal; el log lo registra como `ResourceRequestTask async WaitForComplete is not supported, asset ... will be loaded again sync`. [C]
4. La creación completa (`EntityFactory.CreateEntityOperation.CompleteEntity`) hace `Object.Instantiate` del prefab, añade componentes, inicializa inventario/modelo y registra la entidad; todo en el hilo principal. [C]
5. En multijugador, los paquetes de red de una entidad se encolan hasta que la creación termina. Si llega un paquete de una entidad posterior mientras la cabeza está bloqueada, `GetEntity` fuerza su carga síncrona. Con 8 jugadores y una BM, la cola crece más rápido de lo que se vacía. [C]
6. La cola no es solo de zombis: loot containers, falling blocks e ítems usan el mismo `EntityAsyncManager`. En esta BM, más de un tercio de los spawns forzados no eran zombis. **Un loot container o un falling block en la cabeza bloquea a todos los zombis que están detrás**, aunque sus assets ya estén listos. [C]

### 13.3 Por qué una CPU más débil cae más

La carga crítica es **main-thread y secuencial**: `Resources.Load` síncrono, `Object.Instantiate`, `AddComponent`, inicialización de modelo y registro de entidad. No se reparte entre núcleos. Una CPU con menos IPC, menos caché o menos frecuencia tarda más en cada una de las 780 operaciones; la cola se vacía más despacio, llegan más paquetes, se fuerzan más cargas síncronas y el frame time sube. Es un bucle de realimentación:

```
más entidades pendientes → más cargas sync → frames más largos
→ la cola se vacía más despacio → más entidades pendientes
```

Además:

- Con 8 jugadores, el cliente recibe spawns de 8 parties; el cupo por jugador multiplica el volumen.
- Si hospedas la partida, el tick del servidor y el cliente compiten por la misma CPU; si solo te conectas, el cuello es tu cliente.
- Los workers de PhysX, pathfinding y malla dinámica compiten por los mismos núcleos; en un 4C/4T o 6C/6T, el hilo principal se queda sin margen.
- Los 26 mods añaden assets y parches; el RSS llega a 9 GB y el `Heap` a 3 GB. La presión de memoria y el I/O también penalizan.
- `boot.config` ya tiene `gc-max-time-slice=3` y los jobs gráficos activados; no es la palanca que falta. [C]
- El juego usa GPU skinning (`gpuSkinning = true`), así que el coste de CPU por zombi no es skinning de vértices; es animación/estado, instanciación y lógica. [C]

### 13.4 Propuestas revisadas

| Prioridad | Cambio | Por qué | Riesgo |
|---|---|---|---|
| P0 | `EntityAsyncManager.Update` procesa todos los handles listos, no solo la cabeza | Elimina el bloqueo de cabeza y permite que la cola drene, incluso si un loot container lento está delante | Bajo; hay que probar que no se pierden paquetes |
| P1 | Precargar `prefabEntityZ`, loot containers y falling blocks antes de la BM | Evita que la primera aparición caiga en `Resources.Load` síncrono | Bajo; memoria extra |
| P2 | Separar o priorizar la cola de zombis frente a loot/falling blocks | Un objeto no-zombi en la cabeza no debe bloquear la horda | Medio; cambia el orden de instanciación |
| P3 | Limitar el número de creaciones pendientes por frame o por tick | Evita que un burst de red sature el hilo principal | Medio; puede retrasar spawns |
| P4 | Reducir `BloodMoonEnemyCount` o jugadores por BM | Baja el volumen total; es la palanca de último recurso | Bajo, pero sacrifica la experiencia |
| P5 | IA, animación, LOD, ragdolls, Dynamic Mesh | Solo después de que los zombis existan y se vuelva a medir | Medio |

La P0 es la más atractiva: es un cambio pequeño, ataca el mecanismo confirmado y no reduce zombis. La P1 la complementa. La P4 no es una solución de ingeniería; es un límite de carga.

### 13.5 Cómo verificar la corrección

1. Reproducir la misma BM con el mismo servidor y número de jugadores; usar una copia del save.
2. Medir con `pp` y contar por minuto: `force spawning pending entity`, `loaded again sync`, `Zom`, `Ent`, `inst`, `requestQueue.Count`, `requestIdMap.Count`.
3. Criterio de éxito: `Zom` deja de ser 0, los `loaded again sync` bajan, `inst` no crece sin límite y el 1% low mejora.
4. Repetir con 4 jugadores y con 8 para ver el escalado; repetir en solo para asegurar que no se rompe.
5. Probar con los 26 mods y con vanilla; el bug puede estar agravado por algún mod, pero el mecanismo es del juego.

### 13.6 Corrección de las conclusiones de la primera pasada

- **«El límite es 12 zombis»:** era solo para un jugador. Con 8 jugadores el potencial es 84-96, y el problema puede aparecer antes de que aparezca el primer zombi.
- **«El tick/IA no explica el frame»:** eso solo cubre el tick, no la instanciación, la carga de assets ni el trabajo por frame de `Entity.Update`/Animator. La BM real demuestra que el pico puede ser de instanciación.
- **«Hay que medir antes de parchear»:** sigue siendo cierto, pero ahora hay una medición concreta en el log; no hace falta esperar a otra BM para saber dónde mirar.
- **«La optimización de assets es lo último»:** se mantiene. La primera palanca es la cola y la carga, no reemplazar mallas.

### 13.7 Trabajo por frame que faltaba en la primera cuenta

La primera pasada midió el *tick* de entidades (20 Hz), pero no el trabajo que corre en **cada frame de render** y que también escala con el número de entidades. Con 12 zombis es pequeño; con 96, o con una CPU débil, es un suelo de frame time que no desaparece. [C]

| Coste | Frecuencia | Evidencia | Comentario |
|---|---|---|---|
| `Entity.Update` (transform, chunk observer, audio) | Cada frame | `Entity.cs:790`; `updateTransform`, `movableChunkObserver.SetPosition` | En servidor, cada zombi actualiza su posición y su observador de chunks; el cliente remoto no actualiza el observador. |
| `EntityAlive.Update` (tags, MinEvents, progresión, fade) | Cada frame | `EntityAlive.cs:3818`; `Progression.Update` en `Progression.cs:190` | `Progression.Update` llama a `Buffs.SetCustomVar("_expdeficit")` cada frame; es un `TryGetValue` por entidad. |
| Animator de zombi | Cada frame | Prefab con `CullUpdateTransforms`; `ResetAnimations()` pasa a `AlwaysAnimate` tras knockdown | El estado se evalúa siempre; tras un knockdown deja de culling hasta que muere. |
| `AvatarZombieController.LateUpdate` | Cada frame | 3-4 × `GetCurrentAnimatorStateInfo`, partículas de manos, muerte | Se ejecuta si el Animator está activo; no retorna por `!isVisible`. |
| `EModelBase.SetFade` | Cada frame mientras hay fade | `EModelBase.cs:1854`: `GetComponentsInChildren`, `renderer.material`, `shader.name.Contains` | `renderer.material` puede instanciar materiales; el fade dura ~1 s al cruzar 90 m. En BM a 40 m no suele activarse. |
| `World.SetEntitiesVisibleNearToLocalPlayer` | 20 Hz | Recorre todas las entidades y llama `VisiblityCheck` | Barato con pocas entidades; escala con el total. |
| `World.EntityActivityUpdate` | 20 Hz | `GetClosestPlayer`, sort por jugador, `JiggleOn`, `ClothSimOn` | Con 12 entidades todas reciben escala 1.0. |
| `GameManager` copia chunks a Unity | Cada frame | `GameManager.cs:1504`; `ChunkManager.cs:604-613` | Puede vaciar hasta 9 chunks sucios de la lista 3×3 antes de comprobar el tiempo; no es un techo duro. |
| KCC / PhysX por entidad | 20 Hz + ragdolls | `CharacterControllerKinematic`, `KinematicCharacterMotor` | Consultas main-thread; los ragdolls añaden joints/rígidos. |
| Partículas de muerte/gibs | Al morir | 86 `ParticleSystem` en gibs/desmembramiento del bundle, no en el zombi vivo | Picos puntuales, no sostenidos. |

**Lectura:** la primera pasada concluyó «12 zombis no son el problema» mirando solo el tick. Eso era incompleto: hay un coste fijo por frame por entidad, y una CPU débil lo paga antes. Pero en la BM de 5,9 FPS ni siquiera había zombis: el coste dominante era la instanciación. El orden correcto es **primero la cola, luego este trabajo por frame**; no al revés.

### 13.8 Corrección de alcance: cliente y dedicado no cargan igual

La investigación de la cadena de assets ([ticket 01](../.scratch/bloodmoon-perf/issues/01-carga-assets-dedicado.md)) corrige una generalización de las secciones anteriores:

- **En servidor dedicado no hay pipeline asíncrono de assets.** `LoadManager.AddTask` ejecuta `LoadSync()` para cualquier tarea (`LoadManager.cs:1232-1240`), y los spawns de BM, loot, ítems y falling blocks usan `EntityFactory.CreateEntity`, que es síncrono (`EntityFactory.cs:466-471`). El problema del dedicado es carga + instanciación dentro del tick, no la cola FIFO.
- **La cola FIFO de `EntityAsyncManager` es del cliente.** Los paquetes de spawn usan `CreateEntityAsync` y `EnsureEntity` puede forzar la carga síncrona. P0 es una corrección de cliente; P1-P3 son del dedicado.
- **El prefab de zombi no es el asset caro.** `Prefabs/prefabEntityZ` tiene 3 GameObjects; la malla del personaje está en bundles de 10–42 MB. La BM observada usó 47 clases, 33 mallas y 22 bundles que suman 508 MiB; loot suma 576 MiB.
- **Las 711 cargas del log son un mínimo.** Solo cuentan las de `ResourceRequestTask`; `AddressableRequestTask.CompleteNow` no escribe warning, así que las esperas de mallas Addressables son silenciosas.
- **Precargar no elimina el coste por instancia:** `Instantiate`, `AddComponent`, `Init`, ragdoll, colliders y `PostInit` siguen ejecutándose por entidad. P1 mueve el pico; no lo quita.

Esto no invalida el diagnóstico del cliente, pero obliga a que el mod tenga dos rutas: P0 en el cliente y P1-P3 en el dedicado.

### 13.9 Corrección P5: qué cuesta un zombi visible

La investigación del paquete visual ([ticket 07](../.scratch/bloodmoon-perf/issues/07-p5-coste-visual.md)) corrige varias afirmaciones de las secciones 3 y 4:

- **El techo por cliente no es 96.** Las parties se fusionan a 80 m y el cupo es `min(30, 12 × miembros)`. Con 8 jugadores juntos, 30 vivos por cliente; separados, 96 en total del servidor.
- **El prefab no está en `AlwaysAnimate`.** `ZArlene` trae `CullUpdateTransforms`; `ResetAnimations()` solo lo pasa a `AlwaysAnimate` tras un knockdown, y así queda el resto de su vida. `BodyAnimator` es del jugador local, no de los zombis.
- **Coste sostenido por zombi:** 6 callbacks `MonoBehaviour` + `OnAnimatorMove` y ~14-15 llamadas nativas al Animator por frame (4+4 `GetCurrentAnimatorStateInfo`, 2 `SetLayerWeight`, setters, `IsInTransition`). En LOD2: 2 draw calls, ~3.400 triángulos, ~5.400 vértices. Con 30 zombis: ~420-450 llamadas nativas/frame, ~60 draw calls y ~102.000 triángulos. El skinning está en GPU.
- **Ragdoll por zombi:** 11 `Rigidbody`, 10 `CharacterJoint`, 12 `CapsuleCollider`; en BM el cadáver dura ~10 s, no 30. Las muertes agrupadas son el pico de PhysX más plausible.
- **`CopyChunksToUnity` no tiene un techo duro de 2.500 µs:** puede vaciar hasta 9 chunks sucios de la lista 3×3 antes de comprobar el tiempo. `DynamicMeshManager` tiene su propio `Update()`; `dmsConductor` es Dynamic Music System, no Dynamic Mesh. El camino síncrono `CreateOpaqueMeshSync` ignora el presupuesto de 2 ms.
- **GC:** no se encontró allocación gestionada por zombi/frame. Las allocaciones conocidas son el `Sort` de `EntityActivityUpdate` (20 Hz), los clones de material de `SetFade` (~1 s al aparecer) y el array de `GetComponentsInChildren` de `SetVisible` (al cambiar visibilidad). `ALLOC_TEMP_MAIN` es allocator nativo, no heap GC.

Hipótesis P5 priorizadas: H1, Animator + callbacks de ~30 zombis como coste sostenido; H2, ragdolls agrupados como picos; H3, `AlwaysAnimate` acumulado tras knockdowns; H4, daño a bloques → `CopyChunksToUnity`; H5, LOD/SMR con poco recorrido; H6, GC no principal; H7, cliente CPU-bound.

Banco propuesto: dedicado + 1 cliente, `BloodMoonEnemyCount = 30` (un jugador → cupo 30), escalones 12/24/30, `pp`, 720p vs 1080p, mirar horda vs suelo, Dynamic Mesh y `BlockDamageAIBM` A/B. El root motion obliga a no culling en el servidor: el servidor necesita el Animator para mover a los zombis; el culling solo puede aplicarse al cliente remoto.
