# Investigación técnica: rendimiento de la Luna de Sangre en 7 Days to Die

**Versión del juego:** 7 Days to Die V3.4.0 (b10), LinuxPlayer 64-bit  
**Motor:** Unity 2022.3.62f2, backend Mono  
**Fecha:** 30 de noviembre de 2026  
**Estado:** Fase 1 — investigación cerrada; sin implementación de mod

---

## 0. Resumen para decidir

1. **No hay evidencia de que el número de zombis sea el problema principal en esta partida.** Con `BloodMoonEnemyCount = 12`, el límite efectivo es de 12 zombis simultáneos. El tick de entidad y la IA, medidos por terceros en órdenes de magnitud similares, no explican por sí solos un frame de 16,7 ms.
2. **El `maxAlive="8"` que se repite en guías y comentarios no es el límite de las etapas altas.** Es el ejemplo comentado al principio de `gamestages.xml`; las etapas altas reales usan `maxAlive="256"`. El límite práctico es `min(maxAlive, BloodMoonEnemyCount) = 12`.
3. **La causa real de las caídas no está identificada.** No se ha capturado todavía un frame de Luna de Sangre con datos de CPU/GPU. Cualquier propuesta que afirme saberlo sin medir es una hipótesis.
4. **Los sospechosos con evidencia de código son otros:** animación/skinning forzados a `AlwaysAnimate`, LODs poco agresivos, malla dinámica y daño a bloques, ragdolls, parches de los 26 mods y picos de GC. Hay que medirlos en este equipo.
5. **El juego ya trae un capturador de rendimiento (`pp`)** con frame time, 1% low, picos, atribución a GC y conteos de entidades. Es la primera herramienta; no requiere escribir código.
6. **Orden de trabajo:** medir → descartar → parchear solo lo confirmado. La optimización de assets (mallas, huesos, texturas) es la última opción por coste y riesgo, no la primera.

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
| Luna de Sangre | `BloodMoonEnemyCount = 12`, frecuencia 30 días, rango 0 |
| Gráficos | Calidad 5; sombras, SSAO, SSR, oclusión y hierba desactivados; Dynamic Mesh activo, solo en land claim, distancia 1000; sin impostores |

**Consecuencia inmediata:** el equipo es CPU-bound en 1080p según la guía de Tier1Settings citada por la comunidad [E], pero eso es una tendencia general, no una medición de esta partida. La RX 6600 y el Ryzen 5600G pueden perfectamente estar limitados por CPU de un solo hilo en un juego Unity con PhysX y animación en el hilo principal.

**Dato que cambia el diagnóstico:** la partida tiene `BloodMoonEnemyCount = 12` y `GameStat.BloodMoonDay = 120`. En las etapas altas de `gamestages.xml`, `maxAlive` es 256; por tanto el límite efectivo es 12. No son 8 (el ejemplo comentado) ni 64 (el tope global `MaxSpawnedZombies`). [C]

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

`AvatarController.ResetAnimations()` [C] fuerza `animator.cullingMode = AnimatorCullingMode.AlwaysAnimate`; `BodyAnimator` también establece `AlwaysAnimate` por defecto. El prefab viene con `CullUpdateTransforms` (valor 1), pero el runtime lo sobrescribe. `AlwaysAnimate` hace que Unity evalúe la animación aunque el renderer esté fuera de pantalla. [C][E]

`AvatarZombieController.Update()` [C] retorna pronto si `!isVisible` y no hay root motion remoto, pero `LateUpdate()` sigue ejecutándose si el Animator está activo: llama a `UpdateLayerStateInfo()` (4 × `GetCurrentAnimatorStateInfo`) y actualiza partículas de las manos. [C]

`EModelBase` [C] cambia a `SkinQuality.Bone2` solo los SkinnedMeshRenderer que están en `Auto` (el LOD0 del prefab viene con `Bone4`), desactiva sombras de los ojos y reasigna el root bone. `AvatarHumanController.SetVisible()` [C] obtiene todos los renderers con `GetComponentsInChildren<Renderer>(true)` y los activa/desactiva; se llama al cruzar el umbral de fade, no cada frame.

### 3.5 Físicas

- Las entidades que no son jugador **no usan `CharacterController` de Unity**. `Entity.AddCharacterController()` crea un `CharacterControllerKinematic` que envuelve el plugin **Kinematic Character Controller**: `AutoSimulation = false`, `Interpolate = false`, `KinematicCharacterMotor`, `StepHandling = Extra`, `InteractiveRigidbodyHandling = false`, `LedgeAndDenivelationHandling = false`. [C]
- Cada `Move()` usa consultas de PhysX en el hilo principal: `OverlapCapsuleNonAlloc`, `CapsuleCastNonAlloc`, `ComputePenetration` y `Physics.SyncTransforms()`. Son NonAlloc, pero siguen siendo consultas main-thread. [C]
- PhysX arranca con 12 workers en este equipo según el log. [C]
- Los ragdolls usan `CharacterJoint` + `Rigidbody` y se activan con la animación de muerte (`HasDeathAnim = true`). Varias muertes simultáneas pueden generar un pico de simulación física y de creación de ragdolls. [C][H]

### 3.6 Chunks, malla dinámica y daño a bloques

- La generación de malla dinámica está en hilos de prioridad `Lowest` (`DymeshThread`), con colas concurrentes. [C]
- El consumo en el hilo principal existe igualmente: `GameManager` copia chunks a Unity con un presupuesto de **2.500 µs por frame** en cliente. [C] Es un límite duro, no un coste fijo; si hay muchos chunks regenerándose, se puede consumir entero.
- `Chunk.SetBlock` actualiza bloques, agua, estabilidad (`MultiBlockManager.SetOversizedStabilityDirty`), callbacks y triggers. [C]
- `BlockDamageAIBM = 100` en esta partida: los zombis de Luna de Sangre hacen daño completo a bloques. Cada impacto puede disparar regeneración de malla y recálculo de estabilidad. [C][H]
- `DynamicMesh` está activo, limitado a land claim, con distancia 1000. Si la base está en land claim, el daño a bloques de la base sí provoca regeneración. [C][H]

### 3.7 Luna de Sangre: qué se spawnnea y cuánto

`AIDirectorBloodMoonComponent` crea una `AIDirectorBloodMoonParty` por jugador y las tickea por turnos (`delay = 1 / parties.Count`). [C]

`AIDirectorBloodMoonParty` [C]:

- Spawn a 40 m del jugador, ángulo de 90°, distancia mínima 30 m, radio aleatorio máximo 10.
- `cPartyEnemyMax = 30`.
- `InitParty()` calcula `enemyActiveMax = min(30, BloodMoonEnemyCount * partyMembers.Count)`.
- En cada intento de spawn: `num3 = min(partySpawner.maxAlive, enemyActiveMax)` y solo spawnnea si `zombies.Count < num3`.
- `partySpawner.maxAlive` sale del `spawnGroup` de `gamestages.xml`.

Con `BloodMoonEnemyCount = 12` y un jugador: `enemyActiveMax = 12`. En una etapa alta, `maxAlive = 256`, así que `num3 = 12`. **El límite real es 12 zombis vivos a la vez.** [C]

Matiz importante: el comentario de ejemplo al inicio de `gamestages.xml` dice `maxAlive="8"` y se ha repetido como si fuera el valor real. Las etapas altas del spawner `BloodMoonHorde` usan `maxAlive="256"`, y el límite práctico lo pone `BloodMoonEnemyCount`. En una etapa baja, `maxAlive` sí puede ser menor; en día 120 la etapa es alta. [C]

El total de spawns por etapa es mucho mayor que 12: los grupos de etapa alta usan `num="500"` o `num="999"` y `duration="2"`. El límite de 12 es de vivos simultáneos, no de totales. Por eso una Luna de Sangre puede durar mucho tiempo aunque solo veas 12 zombis a la vez. [C]

Cada zombi de Luna de Sangre se marca con `bIsChunkObserver = true`, es decir, mantiene chunks cargados a su alrededor. [C] Esto es relevante para el coste de streaming y para el mod TMO Performance PLUS, que ataca precisamente la observación de chunks por zombis. [E]

### 3.8 Red: por qué el bug de prioridad no explica esta partida

`NetEntityDistribution.OnUpdateEntities` tiene un typo confirmado en V3.4: calcula la distancia como `x*x + z + z` en vez de `x*x + z*z`. Solo se ejecuta en el servidor cuando `GameManager.enableNetworkdPrioritization` está activo. Afecta a la prioridad de actualización de entidades enviadas a clientes en multijugador. [C]

En single-player no hay clientes remotos que reciban esas posiciones, así que **no es la causa de las caídas de FPS de esta partida**. Sigue siendo un bug real y un candidato para una futura versión multijugador. [C]

---

## 4. Qué está confirmado, qué se ha descartado y qué queda abierto

### 4.1 Confirmado por código o configuración

| Hecho | Evidencia |
|---|---|
| El límite de zombis de Luna de Sangre en esta partida es 12, no 8 (ejemplo) ni 64 (tope global). | `BloodMoonEnemyCount = 12`; `maxAlive` alto = 256; `num3 = min(256, 12)`. |
| Las entidades se actualizan a ~20 Hz, repartidas entre frames; no una vez por frame. | `TickEntities`, `TickEntitiesSlice`, `TickEntitiesFlush`. |
| Con 12 zombis y un jugador, todos reciben IA a escala 1.0 (20 Hz). | `FastClamp(60/1, 4, 20) = 20`; hay 12 entidades. |
| El pathfinding tiene un hilo dedicado; la decisión de IA y el movimiento no. | `ASPPathFinderThread`, `PathFinderThread`. |
| La animación de zombis se fuerza a `AlwaysAnimate`. | `AvatarController.ResetAnimations`, `BodyAnimator`. |
| `UpdateWhenOffscreen` ya está desactivado en los SMR. | Bundle de Arlene; `m_UpdateWhenOffscreen = false`. |
| LOD3 queda prácticamente inutilizado por el umbral 0.003. | `EntityAlive.PostInit`, LODGroup del prefab. |
| Las físicas de entidades son consultas PhysX en el hilo principal. | `CharacterControllerKinematic`, KCC. |
| La malla dinámica se genera en hilos, pero se copia a Unity con 2.500 µs/frame de presupuesto. | `GameManager`, `DynamicMesh*`. |
| El bug de prioridad de red es exclusivo del servidor multijugador. | `NetEntityDistribution.OnUpdateEntities`. |
| `Resources.UnloadUnusedAssets` tardó 0 ms en las seis ejecuciones del log. | Log del 29/11. |
| El log no contiene líneas `BloodMoonParty`, así que no hay evidencia de que esa sesión haya ejecutado la Luna de Sangre. | `grep` sobre el log. |

### 4.2 Descartado como causa principal (con la evidencia disponible)

- **«Hay demasiados zombis»:** 12 vivos; 64 es el tope global `MaxSpawnedZombies`, no lo que se alcanza en esta Luna de Sangre. El coste de tick es real pero pequeño a esa escala.
- **«El pathfinding bloquea el hilo principal»:** hay hilo dedicado; lo que queda en el hilo principal es la decisión, la navegación y el movimiento.
- **«El bug de red causa los tirones en single-player»:** solo afecta a la distribución a clientes remotos.
- **«`UpdateWhenOffscreen` está mal configurado»:** ya está en `false`.
- **«Las sombras son el problema»:** `ShadowQuality = 0` y `ShadowDistance = 0`; no hay sombras dinámicas que recortar.
- **«`UnloadUnusedAssets` provoca picos»:** 0 ms en las ejecuciones registradas.

### 4.3 Abierto: hipótesis que hay que medir

| Hipótesis | Por qué es plausible | Cómo se comprueba |
|---|---|---|
| El equipo está limitado por GPU, no por CPU. | 1080p con RX 6600 y sombras off; el coste de skinning y overdraw puede pesar. | Bajar resolución a 720p y repetir; si los FPS no suben, es CPU. |
| La animación/skinning de 12 zombis con `AlwaysAnimate` consume CPU de forma apreciable. | 74 huesos, hasta 3 SMR activos por zombi según LOD, animator siempre activo. | Perfilar `Animator`, `SkinnedMeshRenderer`, `AvatarZombieController.LateUpdate`; probar culling en un prototipo. |
| Los ragdolls de las muertes producen picos. | 30 joints y 40 rigidbodies en el bundle; varias muertes a la vez. | Capturar picos de frame time al matar grupos; probar límite de ragdolls. |
| La malla dinámica y la estabilidad de bloques cuestan durante el asedio. | 2.500 µs/frame de presupuesto; `BlockDamageAIBM=100`; base en land claim. | `pp` con y sin Dynamic Mesh; cronometrar `CopyChunksToUnity` y estabilidad. |
| Algún mod añade parches por frame sobre entidades. | 26 mods, varios con Harmony; el caso ShockShader de Kitsune costaba 25 µs/zombi/frame. | `kperf` o un profiler de parches; bisección con copia del save. |
| Hay picos de GC. | `ALLOC_TEMP_MAIN` con 26.934 overflows acumulados en el log; allocaciones en bucles de entidades. | `pp` atribuye picos a GC; `mem gc` y `mem log`. |
| El cuello está en un solo hilo de Unity/PhysX. | El juego es CPU-bound en un hilo principal; PhysX y animación comparten frame. | `perf record` + `pp`; comparar CPU total vs frame time. |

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

La tabla ordena por **impacto esperado / esfuerzo / riesgo**, no por preferencia. «Impacto» es una estimación cualitativa basada en la arquitectura; solo la medición lo confirma.

| # | Técnica | Qué ataca | Impacto esperado | Esfuerzo | Riesgo | Fase |
|---|---|---|---|---|---|---|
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

- Mantener `AlwaysAnimate` para zombis con root motion y aplicar culling solo a cadáveres o a zombis ya inmóviles.
- Sustituir el root motion por movimiento de código en la distancia; es un cambio profundo y arriesgado.
- Bajar la frecuencia de actualización del Animator sin cambiar el culling; Unity no expone un «update rate» por Animator, así que requeriría desactivar/reactivar o un sistema propio.
- Medir primero cuánto cuesta realmente el Animator; si es pequeño, no merece la pena.

### 6.3 Por qué el LOD es una palanca fácil pero limitada

Cambiar los umbrales del `LODGroup` en `PostInit` es barato y no requiere assets. Pero LOD2 ya se usa desde ~16 m y LOD3 no se usa; el ahorro de pasar antes a LOD2/LOD3 es de unos miles de vértices por zombi. Con 12 zombis y una RX 6600, probablemente no sea el cuello, pero es una prueba de bajo riesgo para descartar. [C]

### 6.4 Malla dinámica y estabilidad: el sospechoso específico de la Luna de Sangre

La Luna de Sangre combina tres cosas que no ocurren en una noche normal:

- 12 zombis golpeando bloques con `BlockDamageAIBM = 100`.
- Una base en land claim, donde Dynamic Mesh sí regenera.
- Ragdolls y partículas de muerte.

El presupuesto de 2.500 µs/frame para copiar chunks a Unity [C] es una fracción significativa de un frame de 16,7 ms. Si el asedio genera regeneraciones cada pocos frames, el coste puede aparecer como tirones intermitentes, no como una caída constante. La solución de SteadyFrame (suavizar estabilidad) [E] apunta a este mismo sistema. Es una hipótesis fuerte, pero necesita medición: `pp` con Dynamic Mesh on/off y correlación de picos con `CopyChunksToUnity`.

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
| Dynamic Mesh off / on | Malla y chunks | Correlación de picos con regeneración. |
| Solo `0_TFP_Harmony` (copia del save) | Mods | Coste agregado de los 26 mods. |
| `BloodMoonEnemyCount = 12` vs 24 | Entidades | Escalado real; a 12 vs 24 se ve la pendiente. |
| Noche normal vs Luna de Sangre | Sistemas BM | Aísla spawns, IA directora, música, block damage. |
| Mirar al suelo vs mirar a la horda | Render/skinning | Si mirar a la horda cae y al suelo no, el coste es de render. |

**Precaución:** quitar mods que añaden bloques, ítems o entidades puede corromper o alterar un save. Usa una copia desechable y no la partida principal.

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

**Objetivo:** saber si el frame está limitado por CPU o GPU y qué sistema se lleva el tiempo.

Entregables:

- 3 capturas `pp` de referencia (pre-BM, BM, post-BM) en CSV.
- Una captura con resolución reducida y otra con Dynamic Mesh off.
- Un informe de 1 página con: FPS medio, 1% low, picos, GC atribuido, enemigos y conclusión CPU/GPU.

**Criterio de salida:** una hipótesis principal y una secundaria, con datos. Sin eso, no se parchea.

### 9.2 Fase 2 — prototipos de bajo riesgo

Orden propuesto, condicionado a la medición:

1. **Perfilador propio de métodos** (Harmony + `Stopwatch`): `TickEntities`, `OnUpdateEntity`, `AvatarZombieController.LateUpdate`, `CopyChunksToUnity`, `StabilityCalculator`, `DoRagdoll`. Sin cambios de gameplay.
2. **Sight check sin recorrer la jerarquía:** mover solo colliders o usar una máscara de capas. Probar en single-player y verificar que la visión no atraviesa paredes ni ve a través de bloques.
3. **LOD y SMR cosméticos:** umbrales más agresivos y desactivar pelo/ojos a distancia. Verificar popping y sombras.
4. **Ragdoll cap:** limitar ragdolls simultáneos o desactivarlos a distancia; verificar que los cadáveres no desaparecen de forma evidente.
5. **Dynamic Mesh / estabilidad:** limitar la regeneración o suavizar la estabilidad durante BM; verificar que la base sigue siendo destruible y que no hay bloques flotantes.
6. **GC/allocaciones:** cachear comparadores, evitar `GetComponentsInChildren` repetidos y revisar el modo incremental.

Cada prototipo debe tener:

- Una medida antes/después con el mismo save y la misma BM.
- Un interruptor en XML para desactivarlo.
- Un límite claro de comportamiento: qué zombis cambian y a partir de qué distancia.
- Compatibilidad probada con los 26 mods, no solo con vanilla.

### 9.3 Fase 3 — objetivos mayores

- **Assets:** mallas LOD más agresivas, texturas más pequeñas, menos huesos o animaciones simplificadas. Solo si la medición demuestra que render/skinning es el cuello y después de resolver el pipeline de bundles con Unity 2022.3.62f2.
- **Chunk observers:** evaluar desactivar `bIsChunkObserver` en zombis BM; alto riesgo de pathing y carga de chunks.
- **Multijugador:** arreglar la prioridad de red y separar parches cliente/servidor. No es el objetivo de esta partida, pero el bug está confirmado.

### 9.4 Criterios de aceptación del mod (para Fase 2)

- Mejora medible en **1% low** y en picos, no solo en FPS medio.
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
- `Assembly-CSharp.dll` decompilado (V3.4.0). Métodos citados: `World.TickEntities`, `World.EntityActivityUpdate`, `World.SetEntitiesVisibleNearToLocalPlayer`, `EntityAlive.updateTasks`, `EntityAlive.OnUpdateEntity`, `EntityAlive.CanEntityBeSeen`, `EntityAlive.VisiblityCheck`, `EntityAlive.PostInit`, `AvatarController.ResetAnimations`, `AvatarZombieController.LateUpdate`, `Entity.AddCharacterController`, `AIDirectorBloodMoonParty`, `AIDirectorGameStagePartySpawner`, `PerformanceProfiler`.
- Logs: `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-29__21-23-00.txt` y `...2026-11-30__00-43-18.txt`.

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

---

## 12. Conclusión

La hipótesis inicial —«los modelos, la cantidad de entidades y la IA saturan la CPU»— es razonable, pero en esta partida el límite es de 12 zombis y el tick de entidades está repartido a 20 Hz. La arquitectura real ya incluye varias optimizaciones (slicing de entidades, throttle de IA por distancia, pathfinding en hilo aparte, LODs, `UpdateWhenOffscreen=false`). Eso no significa que no haya margen: significa que **el margen está en otro sitio** y hay que encontrarlo con datos.

El orden correcto es:

1. Capturar `pp` en una BM real, con y sin Dynamic Mesh, y a dos resoluciones.
2. Auditar los mods y el coste por método.
3. Parchear solo lo que la medición señale, empezando por lo reversible y de bajo riesgo.
4. Dejar los assets para el final.

El juego incluye la herramienta de medición; el siguiente paso no es escribir el mod, es usarla. La Fase 2 solo debe empezar cuando exista una captura de referencia y una hipótesis principal sostenida por datos.
