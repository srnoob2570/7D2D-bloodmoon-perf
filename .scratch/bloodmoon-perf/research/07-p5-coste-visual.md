# P5 — Coste visual en el cliente durante una Luna de Sangre

**Ticket:** `.scratch/bloodmoon-perf/issues/07-p5-coste-visual.md`  
**Juego:** 7 Days to Die V3.4.0 (b10), Unity 2022.3.62f2, Mono, LinuxPlayer 64-bit, cliente + servidor dedicado  
**Fecha:** 30 de noviembre de 2026  
**Fuente principal:** decompilación de `Assembly-CSharp.dll` en `/tmp/opencode/7dtd-src` (3.378 archivos `.cs`) y bundles reales de la instalación. Las referencias `Archivo.cs:línea` corresponden a esa decompilación.  
**Estado:** investigación cerrada; no se implementa nada.

**Niveles de evidencia**

| Nivel | Significado |
|---|---|
| **[C]** | Verificado en código, XML, bundle, configuración o log. |
| **[H]** | Hipótesis o inferencia; requiere medición. |
| **[M]** | Magnitud que exige medición en una BM real o en un banco controlado. |

---

## 0. Respuesta corta

1. **P5 no explica la BM de 5,9 FPS.** Esa sesión tuvo `Zom: 0` en todas las lecturas; el cliente estaba atascado instanciando entidades, no animando zombis. En esa BM, P5 solo se puede medir después de que P0-P3 hagan que los zombis existan; para el coste por zombi hay un banco alternativo (1 cliente + 30 zombis). [C]
2. **El techo práctico de un cliente no son 96 zombis, sino ~30 vivos.** Las parties de BM se fusionan por proximidad (80 m) y `enemyActiveMax = min(30, BloodMoonEnemyCount × miembros)`. Con 8 jugadores en una base hay una party de 30, no ocho parties de 12. El 96 es el total del servidor con 8 parties separadas. [C]
3. **Por zombi vivo y frame de render** el cliente ejecuta 6 callbacks `MonoBehaviour` (más `OnAnimatorMove`), ~14-15 llamadas nativas al `Animator` y, en LOD2, 2 draw calls (~3.400 triángulos, ~5.400 vértices, 2 huesos por vértice). Con 30 zombis: ~420-450 llamadas nativas/frame, ~60 draw calls y ~102.000 triángulos. Los milisegundos de eso no se pueden deducir del código. [C]/[M]
4. **El prefab NO está en `AlwaysAnimate`.** El `Animator` de `ZArlene` viene con `CullUpdateTransforms` (valor 1) y el runtime no lo cambia al spawn. `AlwaysAnimate` aparece solo después de un knockdown superado: `DisableRagdoll` → `ResetAnimations` lo fija y lo deja así para el resto de la vida del zombi. `BodyAnimator`, que también usa `AlwaysAnimate` por defecto, es solo del jugador local, no de zombis. [C]
5. **La palanca real no es “quitar AlwaysAnimate”, sino saltarse los callbacks del juego y/o usar `CullCompletely` en zombis remotos fuera de cámara.** `CullUpdateTransforms` ya evita retarget/IK/escritura de transforms cuando el renderer no es visible; lo que queda es la evaluación del grafo (marcada como multi-hilo en `ZController`) y, sobre todo, los callbacks por frame que no dependen del culling de Unity. `CullCompletely` no detiene `AvatarZombieController.LateUpdate`: `anim.enabled` sigue en `true`. [C]
6. **Ragdolls: 11 rigidbodies, 10 `CharacterJoint` y 12 cápsulas por zombi**, no 30/40; esas cifras del bundle son el total de las tres variantes y los gibs. El cliente simula el ragdoll localmente. En BM el cadáver dura 10 s (`timeStayAfterDeath /= 3`), no 30 s. Varias muertes seguidas son el candidato más claro a pico de PhysX. [C]/[M]
7. **`CopyChunksToUnity` tiene 2.500 µs/frame, pero no es un techo duro.** Una sola llamada puede vaciar hasta 9 chunks sucios del entorno del jugador (lista 3×3 de regeneración por cambio de bloque) antes de volver a comprobar el presupuesto. El daño a bloques de la BM es justo el desencadenante. [C]/[M]
8. **GC: no se ha encontrado una allocación gestionada por zombi y frame en los caminos calientes.** Lo concreto es el `Sort(Comparison<T>)` de `EntityActivityUpdate` a 20 Hz (una por jugador), los clones de material de `SetFade` al aparecer y el array de `SetVisible` al cambiar visibilidad. `pp` decide si eso pesa. [C]/[M]

---

## 1. Alcance, fuentes y límites

### 1.1 Fuentes

- Código decompilado de V3.4.0 b10: `/tmp/opencode/7dtd-src/` (`Assembly-CSharp`).
- Assets reales: `Data/Addressables/Standalone/zombies_assets_entities/zombies/arlene.bundle` y `common.bundle` (UnityPy 1.25.4).
- Config: `Data/Config/entityclasses.xml`, `gamestages.xml`.
- Log cliente BM 8 jugadores: `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-29__21-23-00.txt`.
- Log cliente solo con 12 zombis: `...__2026-11-29__20-21-48.txt`.
- `docs/investigacion-tecnica.md` §3.4, §3.5, §3.6 y §13.
- Documentación Unity 2022.3: `AnimatorCullingMode`, `SkinnedMeshRenderer.updateWhenOffscreen`, `LODGroup`.

### 1.2 Límites

- No se ha ejecutado una BM con zombis vivos en esta máquina. No hay `pp`, ni Profiler, ni captura de `perf`.
- No hay log del servidor dedicado de la BM; las cifras de parties y `Zom` son del cliente.
- No se ha inspeccionado el `AnimatorController` en runtime, solo el asset `ZController`.
- Las cifras de milisegundos de este informe no existen: solo hay conteos, umbrales y presupuestos de código.

---

## 2. Escala real: cuántos zombis ve un cliente

### 2.1 Hechos

| Hecho | Evidencia |
|---|---|
| El servidor solo envía un `EntityEnemy` a un cliente si está a **80 m** o menos de ese jugador. | `NetEntityDistribution.cs:54-71` (`new SEnts(typeof(EntityEnemy), 80, 3, ...)`); `NetEntityDistributionEntry.cs:111-145` (`trackingDistanceThreshold`). |
| Los jugadores a **80 m** o menos de cualquier miembro de una party se unen a esa party. | `AIDirectorBloodMoonParty.cs:26-29` (`cPartyJoinDistance = 80f`, `cPartyJoinDistanceSq = 6400f`), `257-268` (`TryAddPlayer`). |
| El cupo de vivos de una party es `min(30, BloodMoonEnemyCount × partyMembers.Count)`. | `AIDirectorBloodMoonParty.cs:277-287` (`InitParty`), `196-197` (`num3 = min(maxAlive, enemyActiveMax)`). |
| Con 8 jugadores juntos y `BloodMoonEnemyCount = 12`, el cupo es **30**, no 96. | `min(30, 12 × 8) = 30`; el `maxAlive` de etapa alta (256) no limita. |
| Con 8 jugadores separados (>80 m), cada party tiene 12 y el total del servidor es 96; cada cliente solo recibe los de su propia party (12) salvo que otra party se acerque a menos de 80 m. | `TryAddPlayer` + `NetEntityDistributionEntry`; `enemyActiveMax` por party. |
| Los zombis de BM llevan `bIsChunkObserver = true`. | `AIDirectorBloodMoonParty.cs:311-314`. |
| En el cliente, un zombi remoto **no** actualiza el `movableChunkObserver`; el observador es del servidor. | `Entity.cs:802-809`: `if (bIsChunkObserver && !isEntityRemote)`. |
| Los zombis de BM ven reducido `timeStayAfterDeath` a **1/3**: 30 s → 10 s. | `AIDirectorBloodMoonParty.cs:314` (`entityEnemy.timeStayAfterDeath /= 3`); `AIDirectorBloodMoonComponent.cs:218`; `entityclasses.xml:709` (30 s); `EntityAlive.cs:2261-2263` (×20 ticks/s). |
| La BM de 5,9 FPS tenía `Zom: 0`, `Ply: 7`, `Ent: 264 (1168)`. | Log `21-23-00`, línea 6400: `FPS: 5.87 ... Ply: 7 Zom: 0 Ent: 264 (1168)`. |
| La sesión de solo con 12 zombis leyó un mínimo de 54,15 FPS; no era BM y no prueba causalidad. | Log `20-21-48`, línea 2891: `FPS: 54.15 ... Ply: 1 Zom: 12`. |

### 2.2 Implicaciones

- **El presupuesto de P5 se mide contra ~30 zombis vivos, no 96.** Cualquier cálculo de “96 animadores en el cliente” sobreestima el trabajo por un factor de ~3.
- **La BM de 8 jugadores es una prueba de integración, no el banco de P5.** Para medir el coste por zombi hay un banco mucho más simple: servidor dedicado + 1 cliente + `BloodMoonEnemyCount = 30` + etapa alta. Un solo jugador ya genera una party con cupo 30.
- **P5 no puede ser la causa del mínimo de 5,9 FPS**: en ese frame no había ningún zombi vivo. La causa medida es la cola de instanciación (P0/P1/P2).
- **El techo de 30 no incluye cadáveres.** Un cliente puede tener 30 vivos y, además, los cadáveres de los últimos 10 s. En una defensa con muertes rápidas, 5-15 cadáveres extra es plausible; en un pico de muerte masiva, hasta 30.

---

## 3. Trabajo por frame y por zombi

### 3.1 Callbacks `MonoBehaviour` por zombi

| Callback | Frecuencia | Condición | Qué hace |
|---|---|---|---|
| `EntityAlive.Update` → `Entity.Update` | Cada frame | Siempre | `updateTransform()` (lerp de posición/rotación, `PhysicsTransform` en remotos), `Progression.Update`, `FastTags.CombineTags`, fade de render, `MinEventContext`. `Entity.cs:790-832`, `835-886`; `EntityAlive.cs:3818-3864`. |
| `EntityAlive.LateUpdate` | Cada frame | Siempre | Copia `entityStats` a `startOfFrameStats`. `EntityAlive.cs:3867-3870`. |
| `EModelBase.Update` | Cada frame | Siempre | `FrameUpdateRagdoll()` (early return si no hay ragdoll) y `UpdateHeadState()`. `EModelBase.cs:713-720`, `2102-2135`. |
| `EModelBase.LateUpdate` | Cada frame | Siempre | `CrouchUpdate` si `crouchType > 0` (zombis: 1) y `LookAtUpdate` si `lookAtEnabled` (zombis: `LookAtAngle=60`); si el blend es > 0, escribe cabeza/cuello. `EModelBase.cs:723-740`, `611-619`, `649-705`; `entityclasses.xml:698`. |
| `AvatarZombieController.Update` | Cada frame | `!isVisible && RootMotion && isEntityRemote` → return; en cliente todos los zombis están a <80 m y por tanto `isVisible` es `true` | 10 llamadas nativas al Animator (ver 3.2). `AvatarZombieController.cs:202-263`. |
| `AvatarZombieController.LateUpdate` | Cada frame | `anim.enabled` (no depende de `isVisible`) | 5 llamadas nativas; detección de fin de animación de muerte → `DoRagdoll`. `AvatarZombieController.cs:266-316`. |
| `AvatarRootMotion.OnAnimatorMove` | Cada frame | Si `RootMotion` (zombis) | Acumula `animator.deltaPosition` en `accumulatedRootMotion`. En remoto se descarta. `AvatarRootMotion.cs:21-27`; `EntityAlive.cs:3890-3893`, `4006-4032`. |

En un cliente, **todos los zombis que existen están dentro de 80 m**, y el corte de visibilidad de `EntityAlive.VisiblityCheck` es 90 m (120 m apuntando). Por tanto, el `isVisible` que usa `AvatarZombieController.Update` es `true` para todos: el early return no ahorra nada en la práctica. [C]

`VisiblityCheck` solo se aplica a entidades con `EntityFlags.AIHearing` (`0xE`: zombi, animal, bandido), y los zombis la tienen. `EntityAlive.cs:2538-2555`; `EntityFlags.cs:14`. La llamada es a 20 Hz desde `World.SetEntitiesVisibleNearToLocalPlayer` (`World.cs:2463-2480`; `GameManager.cs:1636-1639`), no por frame. [C]

### 3.2 Animator: qué culling hay realmente

#### El prefab y el runtime

- `ZArlene`, `ZArleneFeral` y `ZArleneRadiated` tienen **7 `SkinnedMeshRenderer`**, **1 `Animator`**, **1 `LODGroup`**, **11 `Rigidbody`**, **10 `CharacterJoint`**, **12 `CapsuleCollider`** y **90 transforms**. Los 4 LODs de cuerpo, 2 de pelo y 1 ojo. [C] (inspección UnityPy de `arlene.bundle`).
- El `Animator` del prefab tiene `m_ApplyRootMotion = true`, `m_Enabled = 1` y **`m_CullingMode = 1` (`CullUpdateTransforms`)**. [C]
- `AvatarController.ResetAnimations()` pone `cullingMode = AlwaysAnimate` y `enabled = true`, pero **en vanilla solo se llama desde `EModelBase.DisableRagdoll()`** (`EModelBase.cs:1183`). No se llama al spawn, ni en `SwitchModelAndView`, ni en `SetVisible`. [C]
- `BodyAnimator.initBodyAnimator()` fija `defaultCullingMode = AlwaysAnimate` (`BodyAnimator.cs:126-139`), pero `BodyAnimator` solo lo usan `AvatarLocalPlayerController` y `AvatarCharacterController`; no `AvatarZombieController`. [C]
- `StartRagdoll()` pone `ragdollAnimator.cullingMode = AlwaysAnimate` y luego **desactiva** el animador (`EModelBase.cs:1075-1077`). Al levantarse de un knockdown, `DisableRagdoll()` llama a `ResetAnimations()` y el animador queda `AlwaysAnimate` + `enabled` para siempre. [C] (`EModelBase.cs:1135-1199`, `1396-1511`; `AvatarController.cs:785-792`).

**Conclusión:** el `AlwaysAnimate` universal que sugiere el doc no es cierto en V3.4. Un zombi recién spawneado está en `CullUpdateTransforms`; uno que sobrevive a un knockdown pasa a `AlwaysAnimate`. La fracción de zombis en cada modo durante una BM es un dato de runtime, no de código. [C]/[M]

#### El controlador

`ZController`, el controlador que referencia el `Animator` de Arlene (mismo `pathID`), tiene:

| Dato | Valor |
|---|---|
| Capas | **4** |
| Clips | **251** |
| Tamaño serializado | 120.482 bytes |
| `m_MultiThreadedStateMachine` | **true** |

[C] (inspección UnityPy de `common.bundle`, `ZController`). El `Animator` del prefab añade `m_ApplyRootMotion = true` y `m_CullingMode = 1` (`CullUpdateTransforms`). Que el estado esté marcado como multi-hilo **no demuestra** que la evaluación se reparta en workers en este build; hay que verlo con el Profiler o `perf`. Lo que sí es main-thread son las llamadas de la API (`GetCurrentAnimatorStateInfo`, `SetFloat`, `SetLayerWeight`, etc.). [C]/[H]/[M]

#### Llamadas nativas por zombi y frame

Con 4 capas, `UpdateLayerStateInfo()` (`AvatarZombieController.cs:319-328`) hace 4 `GetCurrentAnimatorStateInfo` (capas 0, 1, 2 y 3 porque `anim.layerCount > 3`). Contando el resto:

| Momento | Llamada nativa | Nº |
|---|---|---|
| `Update` | `GetCurrentAnimatorStateInfo(0..3)` | 4 |
| `Update` | `SetLayerWeight(1)`, `SetLayerWeight(2)` | 2 |
| `Update` | `IsInTransition(2)` | 1 (solo si `isSuppressPain`) |
| `Update` | `SetFloat(Forward)`, `SetInteger(MovementState)`, `SetBool(IsClimbing)` | 3 |
| `LateUpdate` | `GetCurrentAnimatorStateInfo(0..3)` | 4 |
| `LateUpdate` | `IsInTransition(0)` | 1 |
| **Total** | | **14-15** |

Fuente: `AvatarZombieController.cs:202-336`; los `_setFloat/_setInt/_setBool` con `_netsync:false` llaman a `anim.SetFloat/SetInteger/SetBool` sin comparar (`AvatarController.cs:1419-1484`). `UpdateNozzleParticlesPosAndRot` es un virtual vacío en `ItemAction` (`ItemAction.cs:332-334`) y no tiene override en las acciones cuerpo a cuerpo, así que las dos llamadas de `LateUpdate` son virtuales sin trabajo. `base.Update()` puede añadir un `SetLayerWeight` de la capa de hit cuando cambia el peso; no se cuenta porque es condicional (`AvatarController.cs:1246-1288`). [C]

**A 30 zombis: ~420-450 llamadas nativas al Animator por frame de render**, 25.200-27.000/s a 60 FPS. El coste por llamada no está documentado y varía con la plataforma; hay que medirlo. [C]/[M]

#### Lo que hace y no hace el culling de Unity

Documentación de Unity 2022.3:

- `AlwaysAnimate`: “Always animate the entire character. Object is animated even when offscreen.”
- `CullUpdateTransforms`: “Retarget, IK and write of Transforms are disabled when renderers are not visible.”
- `CullCompletely`: “Animation is completely disabled when renderers are not visible.”

Consecuencias para P5:

- `CullUpdateTransforms` **no** detiene el grafo de estados; solo evita retarget/IK/escritura de transforms. El estado sigue avanzando, y por eso la detección de fin de animación de muerte de `AvatarZombieController.LateUpdate` sigue funcionando. [C]
- `CullCompletely` sí detiene el grafo cuando el renderer no es visible. Eso puede romper la detección local de fin de muerte (el estado no llega a `normalizedTime >= 1`), la sincronización de pose al volver a cámara y, en un host/servidor, el root motion. [H]
- **Ninguno de los dos modos detiene los callbacks del juego.** `AvatarZombieController.LateUpdate` solo comprueba `anim.enabled`, no `isVisible` ni el culling de Unity. `EModelBase.LateUpdate` (look-at/crouch) tampoco. `EntityAlive.Update` tampoco. Si el objetivo es ahorrar las 14-15 llamadas nativas, hay que parchear/gatear los callbacks, no solo cambiar `cullingMode`. [C]
- `SkinnedMeshRenderer.updateWhenOffscreen` ya es `false` en los 7 SMR del prefab. La doc de Unity dice: “If disabled, this also disables updating animations.” La interacción exacta con `Animator.cullingMode` no está clara y no se puede afirmar sin medir; puede que el skinning/animación del renderer ya se esté saltando fuera de pantalla. [C]/[M]

### 3.3 LOD y SMR cosméticos

Datos del `LODGroup` de `ZArlene` (`arlene.bundle`, UnityPy):

| LOD | `screenRelativeHeight` | Distancia aprox. (FOV 60, altura 1,861 m) | Renderers activos | Triángulos |
|---|---|---|---|---|
| LOD0 | 0,60 | ~2,7 m | LOD0 + hairLOD0 + ojo | ~15.836 + ~367 + ojo |
| LOD1 | 0,30 | ~5,4 m | LOD1 + hairLOD1 + ojo | ~8.010 + ~219 + ojo |
| LOD2 | 0,10 | ~16,1 m | LOD2 + ojo | ~3.199 + ojo |
| LOD3 | 0,0187 → **0,003** tras `PostInit` | ~537 m | LOD3 + ojo | ~1.993 + ojo |

Fuentes: `arlene.bundle`; `EntityAlive.PostInit()` (`EntityAlive.cs:2130-2143`) cambia solo el último umbral a `0.003`. [C]

Hechos:

- **LOD3 no se usa en la práctica**: los zombis se cortan a 90 m (120 m apuntando) y el umbral 0,003 lo lleva a ~500 m. [C]
- **LOD2 cubre desde ~16 m hasta el corte**. En una BM con spawn a 40 m, muchos zombis están en LOD2; los que se acercan a la base bajan a LOD1 y LOD0. [C]
- **El pelo solo existe en LOD0/LOD1**, es decir, a menos de ~5,4 m. Desactivar “el pelo a distancia” no ahorra nada en la BM: el `LODGroup` ya lo desactiva. [C]
- **El ojo es un SMR independiente que no está en el `LODGroup`**: se renderiza a todas las distancias. Tiene 67-148 vértices y 114-240 triángulos, y `EModelBase.SwitchModelAndView` le quita las sombras (`shadowCastingMode = Off`). Desactivarlo a distancia ahorra **1 draw call por zombi** (30 en total), nada de geometría relevante. [C]
- **LOD1 tiene más vértices que LOD0** (11.875 vs 8.845), aunque menos triángulos (8.010 vs 15.836). La calidad de skinning es `Bone4` en LOD0 y `Bone2` en LOD1-3 (solo los `SkinQuality.Auto` pasan a `Bone2`; LOD0 ya viene en `Bone4`). Por huesos por vértice, LOD1 es más barato que LOD0 pese a tener más vértices. [C] (`EModelBase.cs:1698-1722`; `arlene.bundle`).
- **A 30 zombis en LOD2**: ~60 draw calls (cuerpo + ojo), ~102.000 triángulos, ~162.000 vértices, 2 huesos por vértice. El juego compila con GPU skinning (`gpuSkinning = true` en `data.unity3d`, doc §13.3), así que el skinning de vértices no está en CPU; es una carga de geometría modesta para una RX 6600. El límite, si existe, es más probable que sea CPU (animación, callbacks, PhysX), fill rate u otro contenido de la escena, no los triángulos de los zombis. [C]/[H]

**Conclusión:** el LOD es una palanca fácil pero de techo bajo. Forzar LOD2 antes de 16 m ahorra ~4.800 triángulos y ~6.600 vértices por zombi en la banda 8-16 m; desactivar ojos ahorra 1 draw call; desactivar pelo a distancia es un no-op. No es la primera bala de P5. [C]/[H]

### 3.4 Ragdolls

| Hecho | Evidencia |
|---|---|
| Por zombi: **11 `Rigidbody`, 10 `CharacterJoint`, 12 `CapsuleCollider`**. | `arlene.bundle`: `ZArlene`, `ZArleneFeral`, `ZArleneRadiated` tienen cada uno 11/10/12. Los 40 `Rigidbody` del bundle son 3×11 + 7 de gibs; los 30 `CharacterJoint` son 3×10. El layout `zombieStandard` decide qué cápsulas se activan en `Ragdoll` (`PhysicsBodyCapsuleCollider.cs:47-75`). |
| En vida, los rigidbodies están **kinemáticos**; el `PhysicsBodyInstance` los crea con `enableRigidBody(false)` y solo los habilita al pasar a `Ragdoll`. | `PhysicsBodyColliderBase.cs:34-70`; `PhysicsBodyCapsuleCollider.cs:47-75`; `PhysicsBodyInstance.cs:39-50`. |
| Los joints tienen `enablePreprocessing = false` y `enableProjection = true`, lo que evita trabajo de preprocesado mientras el ragdoll está inactivo. | `PhysicsBodyInstance.cs:91-96`. |
| Al morir con `HasDeathAnim = true`, la animación de muerte termina y `AvatarZombieController.LateUpdate` llama a `DoRagdoll`. | `AvatarZombieController.cs:292-310`; `entityclasses.xml:552`. |
| En cliente, el ragdoll se simula localmente al recibir `NetPackageEntityRagdoll` (`isRemote: true`). | `NetPackageEntityRagdoll.cs:129`; `EModelBase.cs:887-958`. |
| En BM, el cadáver dura **10 s**; fuera de BM, 30 s. | `AIDirectorBloodMoonParty.cs:314`; `entityclasses.xml:709`. |
| Al morir, `SetRagdollDead()` limita `maxDepenetrationVelocity = 2` y `maxAngularVelocity = 1` para reducir el jitter. | `EModelBase.cs:1121-1133`. |

**Coste:** cada cadáver añade 11 cuerpos no kinemáticos, 10 joints y 12 cápsulas a PhysX durante 10 s. Con 10 cadáveres concurrentes son 110 cuerpos; con una muerte masiva de 30, 330. Los cuerpos se duermen cuando paran, así que el coste sostenido baja, pero **el pico de activación y el solve inicial de un grupo de muertes simultáneas** es el candidato más claro a spike de PhysX. [C]/[M]

Un cadáver sigue pagando `EntityAlive.Update`, `EntityAlive.LateUpdate`, `EModelBase.Update` y `EModelBase.LateUpdate` (este último con early return por `IsRagdollActive`), pero no el Animator ni `AvatarZombieController.Update/LateUpdate` (el animador está deshabilitado). [C]

**Matiz:** el doc habla de “30 joints y 40 rigidbodies”; eso es el total del bundle, no lo que se activa por zombi. El número correcto por instancia es 10/11. [C]

### 3.5 `CopyChunksToUnity` y Dynamic Mesh

#### Presupuesto de copia

`GameManager.Update()` copia chunks **cada frame**:

```csharp
int num = (IsDedicatedServer ? 25000 : 2500);
swCopyChunks.ResetAndRestart();
while (m_World.m_ChunkManager.CopyChunksToUnity() && swCopyChunks.ElapsedMicroseconds < num)
{
}
```

`GameManager.cs:1504-1508`. El presupuesto es 2.500 µs en cliente y 25.000 µs en dedicado. 2.500 µs es ~15% de un frame de 16,7 ms; 25.000 µs supera un frame de 60 FPS, pero el dedicado no tiene presupuesto de render. [C]

`UpdateTick()` devuelve `true` también en los frames sin tick (hace `TickEntitiesSlice()` y sale), así que la copia corre en todos los frames de render, no solo en los 20 Hz. [C] (`GameManager.cs:1618-1625`).

#### Por qué el presupuesto no es un techo duro

- `CopyChunksToUnity()` hace un `do/while` interno mientras `ChunksToCopyInOneFrame.Count > 0 && currentCopiedChunk != null`, así que **una sola llamada puede procesar varios chunks** antes de que el `while` exterior compruebe el tiempo. [C] (`ChunkManager.cs:604-613`).
- `ChunksToCopyInOneFrame` se llena en `ChunkCluster` con los chunks afectados por un cambio de bloque, **solo si están dentro de las 3×3 chunks del jugador principal**: hasta 9 chunks. [C] (`ChunkCluster.cs:1133-1159`, `971-1130`).
- Por tanto, un golpe de zombi en un bloque del borde de un chunk puede marcar varios chunks; si están cerca del jugador, la siguiente llamada a `CopyChunksToUnity` puede copiarlos todos sin respetar los 2.500 µs. [C]/[M]
- Además, `Chunk.OnDisplayBlockEntities()` instancia block entities (loot containers, etc.) con `GameObjectPool.Instance.GetObjectForType(...)`; lo hace de forma incremental (máximo `max(50, count/3+8)` block entities por llamada), pero sigue siendo trabajo de main thread dentro del camino de copia. [C] (`Chunk.cs:3393-3417`).

En el log de solo hay un stack de crash dentro de `ChunkManager:doCopyChunksToUnity → Chunk:OnDisplayBlockEntities → GameObjectPool:GetObjectForType → Object.Instantiate` (`output_log_client__2026-11-29__20-21-48.txt`, líneas 2925-2940). El crash puede ser de un mod o de un asset corrupto (el log tiene “The file 'none' is corrupted”); no se usa como prueba de coste, solo como evidencia de que la copia de chunks también instancia block entities en main thread. [C] con salvedad.

#### Dynamic Mesh

- `DynamicMeshManager` es un `MonoBehaviour` (`DynamicMeshManager.cs:12`) y su `Update()` corre cada frame (`1664-1772`). No lo llama `World.OnUpdateTick`; el `dmsConductor` de `World.cs:120` es el **Dynamic Music System**, no Dynamic Mesh. [C]
- El presupuesto de 2 ms por frame (`DynamicMeshSettings.MaxRegionLoadMsPerFrame = 2`, `DynamicMeshSettings.cs:43`) se aplica al camino de corrutina (`DyMeshRegionLoadRequest.CreateOpaqueMesh/CreateTerrainGo`), que comprueba el tiempo entre `SetVertices`, `SetUVs`, etc. [C] (`DyMeshRegionLoadRequest.cs:52-126`).
- **El camino síncrono `CreateOpaqueMeshSync`/`CreateTerrainGoSync` ignora `maxMsPerFrame`**: hace `SetVertices`, `SetUVs`, `SetColors`, `SetTriangles`, `SetNormals`, `SetTangents` y `UploadMeshData` de golpe. [C] (`DyMeshRegionLoadRequest.cs:105-126`, `225-273`). Se usa en `ForceLoadDataAroundPosition`, que es carga de mundo, no steady-state de BM. [C] (`DynamicMeshManager.cs:741-779`, `915`).
- `DynamicMeshLandClaimOnly` y `DynamicMeshLandClaimBuffer` están declarados en `GamePrefs.cs:300-301` y `EnumGamePrefs.cs:208-209`, pero **no se leen en ningún sitio del código gestionado** (grep sobre `Assembly-CSharp`). El log confirma que el cliente tiene `DynamicMeshLandClaimOnly = True` (log `21-23-00`, líneas 573-579), pero el efecto real (si lo hay) está en código nativo o no existe. No se puede afirmar que Dynamic Mesh esté limitado a land claim solo por el pref. [C]/[H]
- El `DynamicMeshManager.Update()` tiene trabajo por frame (dequeues, `CheckFallingObservers`, `ShowOrHidePrefabs` cada 3 s, corrutinas de carga de región). El coste real durante un asedio a la base no está medido. [C]/[M]

#### Correlación con daño a bloques

`BlockDamageAI = 100` y `BlockDamageAIBM = 100` en el log (`21-23-00`, líneas 536-537). Cada impacto de zombi puede cambiar un bloque; si el bloque está en el borde de un chunk o en la base, marca regeneración y, si está en las 3×3 del jugador, entra en la lista de copia inmediata. Es la vía más plausible para que el asedio produzca picos intermitentes de `CopyChunksToUnity` en lugar de una caída constante. [C]/[H]/[M]

### 3.6 GC y allocaciones

No se ha encontrado una allocación gestionada **por zombi y por frame** en los caminos calientes:

| Lugar | Allocación | Frecuencia | Comentario |
|---|---|---|---|
| `World.EntityActivityUpdate` → `aiClosest.Sort(lambda)` | `Comparison<T>`/`FunctorComparer<T>` (Mono) | 20 Hz, una por jugador | 8 jugadores → ~160 allocaciones/s pequeñas. No es por zombi. `World.cs:2626-2684`, `2670`. |
| `EModelBase.SetFade` | `renderer.material` por renderer; `GetComponentsInChildren(rendererList)` reutiliza la lista | Solo mientras `renderFade != renderFadeTarget` | El fade dura ~1 s al aparecer (`renderFadeMax = 1`, `MoveTowards` a 1/s). Instancia ~7 materiales por zombi. `EModelBase.cs:1854-1878`; `EntityAlive.cs:1219`, `3854-3863`. |
| `AvatarHumanController.SetVisible` | `GetComponentsInChildren<Renderer>(true)` (array) | Al cruzar el umbral de fade | ~1 array por zombi al aparecer (y, si hay fade-out, al desaparecer). En cliente el servidor suele retirar la entidad a 80 m antes de que llegue al corte de 90 m. `AvatarHumanController.cs:112-129`. |
| `Entity.Update` | `new List<StopAnimatorAudioType>()` | Solo si `animatorAudioMonitoringDictionary.Count > 0` | Normalmente vacío en zombis. `Entity.cs:815-831`. |
| `EntityAlive.Update` → `FastTags.CombineTags(..., ref MinEventContext.Tags)` | Reutiliza el array si la longitud no cambia | Cada frame | Sin allocación tras el primer frame estable. `FastTags.cs:259-300`; `EntityAlive.cs:3849`. |
| `Progression.Update` → `Buffs.SetCustomVar("_expdeficit", ...)` | Diccionario con clave string literal | Cada frame | Sin allocación; `TryGetValue`/set. `Progression.cs:190-202`; `EntityBuffs.cs:504-521`. |

`ALLOC_TEMP_MAIN` con 26.934 overflows en el log es el allocator temporal nativo, no el heap gestionado; no se debe usar como prueba de GC. `pp` atribuye un pico a GC solo si el heap baja más de 0,5 MB en la ventana (`PerformanceProfiler.cs:552-580`). [C]

**Conclusión:** la hipótesis “GC por 30-96 entidades” no tiene una fuente clara en el código de P5. El `Sort` a 20 Hz y los materiales de spawn son reales pero pequeños; `pp` debe decidir si aparecen. [C]/[H]/[M]

---

## 4. Qué se puede afirmar con código/docs y qué exige medición

| Pregunta | Respuesta con código/docs | ¿Exige medición? |
|---|---|---|
| ¿Cuántos zombis ve un cliente? | ~30 vivos en una party de 8; 12 si cada jugador está en una party separada; 96 es el total del servidor. [C] | Confirmar el número real en la BM de 8 jugadores (`Zom`, `Ply`, party logs del servidor). |
| ¿Cuántos callbacks por zombi y frame? | 6 `MonoBehaviour` + `OnAnimatorMove` + Animator. [C] | Coste en µs de cada uno. |
| ¿Cuántas llamadas nativas al Animator? | ~14-15 por zombi visible y frame. [C] | µs por llamada; quién ejecuta el grafo (main vs workers). |
| ¿Está todo en `AlwaysAnimate`? | No: prefab `CullUpdateTransforms`; `AlwaysAnimate` solo tras knockdown. [C] | Fracción de zombis en cada modo durante la BM. |
| ¿El Animator evalúa fuera de pantalla? | `CullUpdateTransforms` no escribe transforms; el grafo sigue. `CullCompletely` lo para. [C] | Cuánto cuesta el grafo y cuánto ahorra `CullCompletely`. |
| ¿Los SMR cosméticos cuestan? | Pelo solo <5,4 m; ojo siempre, 1 draw call y ~100 vértices. [C] | Impacto en frame time de desactivar ojos; el pelo es no-op. |
| ¿LOD2/LOD3 se usan? | LOD2 desde ~16 m; LOD3 nunca dentro de 90 m. [C] | Coste de bajar el umbral de LOD2 a 8-12 m. |
| ¿Cuántos cuerpos por ragdoll? | 11 RB, 10 joints, 12 cápsulas; 10 s en BM. [C] | Pico de PhysX por muertes simultáneas. |
| ¿`CopyChunksToUnity` cuesta 2,5 ms? | Es un presupuesto, no un coste fijo; puede excederse con la lista 3×3. [C] | Tiempo real por frame y correlación con daño a bloques. |
| ¿Dynamic Mesh está limitado a land claim? | El pref está a `True`, pero no se lee en código gestionado. [C]/[H] | Comportamiento real y coste de región durante el asedio. |
| ¿Hay GC por frame? | No se ha encontrado allocación por zombi/frame; sitios concretos son pequeños. [C] | `pp` con atribución a GC y `mem log`. |
| ¿CPU o GPU? | La geometría de 30 zombis en LOD2 es modesta; no lo decide el código. [H] | Test de resolución 720p vs 1080p y `perf`. |

---

## 5. Hipótesis priorizadas

| # | Hipótesis | Evidencia | Predicción falsable | Cómo se mide |
|---|---|---|---|---|
| **H1** | El coste sostenido dominante de P5 es el Animator + los callbacks de ~30 zombis vivos, no los assets ni el GC. | 14-15 llamadas nativas/zombi/frame; 6 callbacks; 30 zombis; `CullUpdateTransforms` solo ahorra transforms. [C] | El frame time cae de forma aproximadamente lineal al bajar `Zom` de 30 a 12; mirar a la horda empeora más que mirar al suelo; `CullCompletely` + skip de callbacks mejora el 1% low. Si no hay pendiente con `Zom`, H1 es falsa. | Banco 30/24/12 zombis con `pp`; A/B de culling y de callbacks; `perf record`; test mirar arriba/abajo. |
| **H2** | Los picos de P5 son ragdolls de muertes agrupadas, no el coste sostenido. | 11 RB/10 joints/12 cápsulas por cadáver; 10 s de cadáver; el cliente simula el ragdoll. [C] | `pp` muestra picos coincidentes con multi-kills, no con `Zom`; limitar ragdolls o desactivarlos en remotos elimina los picos. | `pp` con timestamps de muertes; A/B de ragdoll cap/disable; PhysX en `perf`/Profiler. |
| **H3** | `AlwaysAnimate` acumulado tras knockdowns agrava H1. | `DisableRagdoll` → `ResetAnimations` deja `AlwaysAnimate`; una fracción de zombis sobrevive a stuns. [C] | Un contador de `cullingMode` muestra una fracción creciente de `AlwaysAnimate`; resetear a `CullUpdateTransforms` tras levantarse mejora el frame time. Si la fracción es ~0, H3 no aporta. | Contador runtime por zombi (prototipo); A/B de `ResetAnimations`. |
| **H4** | El daño a bloques de la BM produce picos intermitentes de `CopyChunksToUnity` que no se ven en un frame medio. | 2.500 µs/frame; lista 3×3 que puede exceder el presupuesto; `BlockDamageAIBM=100`. [C] | Los picos de `pp` coinciden con eventos de daño/regeneración; `BlockDamageAIBM=0` o Dynamic Mesh off reduce los picos. Si no hay correlación, H4 es falsa. | `pp` + contador de bloques dañados; A/B de `BlockDamageAIBM` y Dynamic Mesh; cronómetro Harmony en `CopyChunksToUnity`. |
| **H5** | LOD y SMR cosméticos tienen poco recorrido en BM. | LOD2 desde ~16 m; LOD3 nunca; pelo solo <5,4 m; ojo 1 draw call. [C] | Bajar LOD2 a 8 m y desactivar ojos cambia poco el frame time; desactivar pelo no cambia nada. Si el test de resolución muestra GPU-bound, H5 sube. | A/B de umbrales LOD, ojos y pelo; resolución 720p/1080p; conteo de draw calls/triángulos. |
| **H6** | El GC no es el coste principal de P5. | Sin allocación por zombi/frame; `Sort` a 20 Hz; materiales solo al spawn. [C] | `pp` atribuye pocos picos a GC; corregir el `Sort` no mueve el 1% low. Si `pp` atribuye >20-30% de picos a GC, H6 es falsa. | `pp` con `gcAttributedSpikePercent`; `mem gc`, `mem log`; `perf`. |
| **H7** | El cliente está limitado por CPU, no por GPU, en la BM. | 30 zombis LOD2 ≈ 102k triángulos y 60 draw calls; geometría modesta. [H] | Bajar a 720p no mejora los FPS; `taskset -c 0-3` empeora; `perf` muestra main thread saturado. Si 720p mejora mucho, H7 es falsa. | 720p vs 1080p; `taskset`; `perf stat`; `LimitFpsInGame=0`. |

Orden recomendado para P5: **H1/H2 primero** (son los que pueden mover el 1% low), H3 como refinamiento de H1, H4 en paralelo si los picos no cuadran con muertes, H5/H6 solo si H1/H2 no explican el frame. H7 es una pregunta de diagnóstico, no una optimización.

---

## 6. Métodos de medida

### 6.1 Banco P5: servidor dedicado + 1 cliente + 30 zombis

Es el banco que reproduce el techo real del cliente sin necesitar 8 jugadores:

1. Servidor dedicado en otra máquina (o en el mismo equipo con `taskset` separado).
2. Copia desechable del save, día alto (etapa alta), misma base y misma hora.
3. `BloodMoonEnemyCount = 30` en la copia del servidor (un jugador → `min(30, 30×1) = 30`) y `MaxSpawnedZombies` ≥ 30; el `maxAlive` de etapa alta (256) no limita.
4. Cliente en la base, `LimitFpsInGame = 0`, `pp start 60`.
5. Repetir 3 veces con 12, 24 y 30 (`BloodMoonEnemyCount` 12/24/30). La pendiente `frame time` vs `Zom` es el coste marginal por zombi.
6. Anotar `Zom`, `Ent`, `inst`, `Ply`, posición, mods y resolución en cada captura.

Ventajas: llega al techo de 30, elimina el ruido de red de 8 clientes y permite repetir la misma BM. Limitación: no reproduce el storm de instanciación de 8 jugadores; para eso está la prueba de integración.

### 6.2 A/B sin escribir código

| Prueba | Qué cambia | Qué demuestra |
|---|---|---|
| Mirar a la horda vs mirar al suelo | Frustum culling de renderers y escritura de transforms | Si mirar al suelo sube los FPS, el coste es de render/animator por frame; si no, es lógica/PhysX. |
| 1280×720 vs 1920×1080 | Carga de GPU | Si 720p no mejora, el límite es CPU. |
| `taskset -c 0-3` solo al cliente | Menos núcleos | Si el pico empeora, el coste escala con CPU disponible (main thread y workers compitiendo). |
| `LimitFpsInGame = 0` | Techo de 60 FPS | Mide el coste real, no el frame recortado. |
| Dynamic Mesh off / on | Malla dinámica y chunks | Correlación de picos con regeneración. |
| `BlockDamageAIBM = 0` en copia desechable | Daño a bloques | Si desaparecen los picos de copia de chunks, H4 gana. No es un cambio de default. |
| Solo `0_TFP_Harmony` vs 26 mods | Parches de terceros | Coste agregado de mods; algunos pueden estar tocando Animator/LOD. |
| Noche normal vs BM | Spawns, IA directora, música, daño | Aísla los sistemas de BM. |
| 12 vs 24 vs 30 zombis | Entidades | Pendiente real por zombi. |

### 6.3 A/B con prototipo Harmony (Fase 2, no ahora)

Un mod de diagnóstico con interruptores por consola/XML:

1. **Contador de estado visual**: por zombi, cada segundo, registrar `live/corpse`, `animator.cullingMode`, LOD actual (`LODGroup.GetCurrentLOD` no existe; usar el índice de `LODGroup` o el renderer habilitado), `anim.enabled`, `isVisible`.
2. **Culling A/B**: para zombis remotos, alternar `AlwaysAnimate` / `CullUpdateTransforms` / `CullCompletely`. Medir frame time y verificar que no se rompe la muerte/ragdoll.
3. **Skip de callbacks**: gatear `AvatarZombieController.Update/LateUpdate` y `EModelBase.LateUpdate` para zombis remotos fuera de cámara o a más de X m. Medir el ahorro de las 14-15 llamadas nativas. Verificar muerte, hit reactions y pose al volver a cámara.
4. **Ragdoll cap**: limitar `DoRagdoll` en remotos a N por segundo o desactivarlo a distancia; medir picos y comprobar que el cadáver no queda flotando.
5. **LOD/SMR**: bajar el umbral LOD2, desactivar ojos/pelo; medir draw calls y frame time.
6. **CopyChunks**: cronómetro alrededor de `ChunkManager.CopyChunksToUnity` y `GameManager` (no cambiar el presupuesto todavía); volcar el tiempo máximo y el número de chunks por llamada.
7. **GC**: contar allocaciones con `GC.GetAllocatedBytesForCurrentThread` en los callbacks, o `pp` + `mem log`.

Cada interruptor debe poder desactivarse por XML y no debe ejecutarse en el servidor dedicado salvo que el prototipo lo declare.

### 6.4 Perfil nativo y del juego

- `pp start 60` / `pp stop`: frame time, 1% low, picos, atribución a GC, `Zom`, `Ent`, `inst`, `Chunks`, `CGO`, `Items`. CSV en `PerformanceCaptures/<fecha>/`.
- `mem gc`, `mem log`: estado del GC, modo incremental, colecciones, memoria.
- `profiling 300`: activa el Profiler de Unity 300 frames; en build release puede no contener datos, hay que probarlo.
- `perf record -F 99 -g -p <pid>` y `perf stat -p <pid>`: muestreo nativo; Mono puede no resolver nombres gestionados, pero sí Unity/PhysX/Mesa. Buscar `Animator`, `PhysX`, `SkinnedMeshRenderer`, `ChunkManager`.
- `kperf` de Kitsune es server-side; en single-player el servidor comparte proceso, pero no está verificado en V3.4. No copiar su código (CC BY-NC-SA).

### 6.5 Matriz mínima para cerrar P5

| # | Prueba | Salida esperada |
|---|---|---|
| 1 | 30/24/12 zombis en banco dedicado, 3 runs | Pendiente de frame time por zombi; coste marginal. |
| 2 | Mirar horda vs suelo | Separa render/animator de lógica. |
| 3 | 720p vs 1080p | CPU vs GPU. |
| 4 | `CullCompletely` + skip callbacks en remotos | Ahorro máximo de H1/H3. |
| 5 | Ragdoll cap/disable | Ahorro de H2. |
| 6 | `BlockDamageAIBM=0` / Dynamic Mesh off | Ahorro de H4. |
| 7 | `pp` GC attribution + `mem log` | H6. |
| 8 | BM 8 jugadores post-P0 | Integración y regresión. |

---

## 7. Riesgos de root motion y gameplay

1. **El servidor/host necesita el Animator para moverse.** Los zombis tienen `RootMotion = true` (`entityclasses.xml:541`) y `AvatarRootMotion.OnAnimatorMove` acumula `animator.deltaPosition` (`AvatarRootMotion.cs:21-27`); `EntityAlive.MoveEntityHeaded` usa `accumulatedRootMotion` para el movimiento autoritativo (`EntityAlive.cs:4006-4032`). Desactivar el Animator o usar `CullCompletely` en el servidor/host deja al zombi sin movimiento o con movimiento incorrecto. Cualquier parche debe comprobar `isEntityRemote` y/o `ConnectionManager.IsServer`, y no ejecutarse en dedicado.
2. **En un cliente puro, el root motion remoto ya se descarta.** `MoveEntityHeaded` pone `accumulatedRootMotion = Vector3.zero` y retorna si `isEntityRemote` y el zombi no está aturdido/muerto/en animación de golpe (`EntityAlive.cs:4008-4012`). Por eso culling en remotos no debería mover al zombi de sitio; pero si el zombi está aturdido o en `IsAnimationHitRunning()`, el código cae al camino que sí usa root motion. Hay que probar knockdowns y golpes, no solo caminar.
3. **La muerte se detecta en `LateUpdate` por estado de animación.** `AvatarZombieController.LateUpdate` espera `baseStateInfo.tagHash == deathHash && normalizedTime >= 1` para llamar a `DoRagdoll` (`AvatarZombieController.cs:292-310`). `CullCompletely` congela el estado cuando el renderer no es visible; el ragdoll local puede no dispararse. En MP el servidor manda `NetPackageEntityRagdoll`, pero el timing y la pose pueden cambiar; en SP/host se rompe. Preferir `CullUpdateTransforms` para vivos, o mantener el `LateUpdate` activo aunque se cullen los transforms.
4. **`ResetAnimations` deshace el culling.** Cualquier parche que ponga `CullUpdateTransforms`/`CullCompletely` al spawn se revierte cuando el zombi se levanta de un knockdown (`DisableRagdoll` → `ResetAnimations`). Hay que parchear también `ResetAnimations` o reaplicar el modo tras el ragdoll.
5. **`SetVisible(true)` reactiva todos los renderers.** `AvatarHumanController.SetVisible` hace `GetComponentsInChildren<Renderer>(true)` y pone `enabled = true` a todos (`AvatarHumanController.cs:112-129`). Si P5 desactiva ojos o pelo a distancia, `SetVisible` los vuelve a encender al cruzar el umbral. Hay que reaplicar la política después de `SetVisible` o en el mismo parche.
6. **`SetFade` toca todos los renderers y clona materiales.** Durante el fade de aparición (~1 s), `EModelBase.SetFade()` recorre la jerarquía y llama a `renderer.material` (`EModelBase.cs:1854-1878`). Desactivar renderers cosméticos durante el fade puede dejar materiales o propiedades inconsistentes; hacerlo después de que `renderFade == renderFadeTarget`.
7. **LOD: el último umbral lo fija `PostInit`.** `EntityAlive.PostInit` cambia solo `lODs[^1]` a 0,003 (`EntityAlive.cs:2130-2143`). Un parche que reordene LODs debe preservar ese último umbral y comprobar que el prefab tiene 4 LODs; los mods pueden reemplazar el modelo por uno con otro número.
8. **Ragdoll: desactivarlo deja el cadáver donde murió.** El ragdoll mueve el cuerpo con el pelvis; sin él, el cadáver queda en la pose de muerte, posiblemente en el aire o atravesando geometría, durante 10 s. Si se limita, mejor congelar la pose y la posición actual que dejar el Rigidbody a medias.
9. **Dynamic Mesh / CopyChunks: bajar el presupuesto puede abrir agujeros.** `ChunksToCopyInOneFrame` es la lista de chunks cercanos al jugador; retrasarla puede producir huecos visibles en la base. Además, el camino síncrono de Dynamic Mesh ignora el presupuesto; tocarlo es más profundo que un ajuste de XML.
10. **Mods.** Hay 26 mods con Harmony; algunos pueden tocar `AvatarController`, `LODGroup`, `DoRagdoll` o `CopyChunks` (TMO Performance PLUS ataca chunk observers, Kitsune el sight check). Un parche de P5 debe probarse con los 26 y con vanilla; el orden de parches y las prioridades de Harmony pueden cambiar el resultado.

---

## 8. Preguntas para el ticket P5 (08)

1. **Alcance:** ¿P5 es solo cliente? ¿El host/single-player queda fuera o necesita una variante que no rompa el root motion autoritativo?
2. **Escala objetivo:** ¿se valida con 8 jugadores en una base (30 vivos) o con jugadores separados (12 por cliente)? ¿Se acepta el banco de 1 cliente + `BloodMoonEnemyCount=30` como reproducción del techo?
3. **Presupuesto visual:** ¿qué degradación es aceptable? ¿Animación congelada fuera de cámara? ¿Sin ragdoll a más de X m? ¿LOD2 a 8 m? ¿Ojos apagados a 10 m?
4. **Culling:** ¿se prefiere `CullCompletely` (máximo ahorro, riesgo de pose/muerte) o `CullUpdateTransforms` (seguro, menos ahorro)? ¿Se permite saltar los callbacks del juego (`AvatarZombieController.Update/LateUpdate`, `EModelBase.LateUpdate`) o solo el Animator?
5. **Umbral:** ¿por distancia (30/50/80 m) o por visibilidad de cámara? La distancia es barata y predecible; la visibilidad de cámara necesita `Renderer.isVisible`/planos y puede llegar un frame tarde.
6. **Ragdolls:** ¿límite por cliente, por segundo, o desactivación a distancia? ¿Se acepta que el cadáver quede en la pose de muerte? ¿Se puede reducir `timeStayAfterDeath` en cliente?
7. **LOD/SMR:** ¿se incluyen en la release o se dejan para Fase 3? Si se incluyen, ¿qué umbral y qué cosméticos? Recordar que el pelo ya está culled y el ojo es 1 draw call.
8. **CopyChunks/Dynamic Mesh:** ¿entran en P5 o se separan en otro ticket? Si entran, ¿se permite tocar el presupuesto de 2.500 µs o solo instrumentarlo?
9. **GC:** ¿se corrige el `Sort` de `EntityActivityUpdate` y las allocaciones de spawn aunque `pp` no las marque, o solo lo que mida `pp`?
10. **Criterio de aceptación:** ¿qué mejora mínima de 1% low/picos justifica cada optimización? ¿Cuántas repeticiones y en qué BM? ¿Se exige no reducir `Zom`?
11. **Compatibilidad:** ¿qué mods de los 26 se consideran bloqueantes? ¿Se prueba vanilla y con mods?
12. **Instrumentación:** ¿se permite un mod de diagnóstico (contadores de culling/LOD/ragdoll) en la release, desactivado por defecto, o se queda como herramienta de Fase 2?

---

## 9. Correcciones y matices al documento técnico

| Afirmación del doc | Corrección |
|---|---|
| “`AvatarController.ResetAnimations()` fuerza `AlwaysAnimate`; el runtime lo sobrescribe.” | El prefab ya viene en `CullUpdateTransforms` (1). `ResetAnimations` solo se llama desde `EModelBase.DisableRagdoll()` (al levantarse de un knockdown), no al spawn. `BodyAnimator` es solo del jugador local. |
| “Ragdoll: 30 `CharacterJoint` y 40 `Rigidbody`.” | Son totales del bundle: 30 joints = 3 variantes × 10; 40 RB = 3 × 11 + 7 de gibs. Por zombi: 10 joints, 11 rigidbodies, 12 cápsulas. |
| “Con 8 jugadores el potencial es 96 zombis.” | Es el total del servidor con 8 parties separadas. Un cliente ve ~30 (party única de 8 jugadores) o 12 (party por jugador), no 96. |
| “`World.OnUpdateTick` ejecuta `DynamicMeshConductor`.” | `dmsConductor` es el Dynamic Music System (`World.cs:120`). `DynamicMeshManager` es un `MonoBehaviour` con `Update()` propio; `World.OnUpdateTick` no lo llama. |
| “Dynamic Mesh está limitado a land claim.” | `DynamicMeshLandClaimOnly = True` en el cliente, pero el pref no se lee en código gestionado. El efecto real está sin verificar. |
| “El cadáver dura 30 s.” | En BM `timeStayAfterDeath /= 3` → 10 s. Fuera de BM, 30 s. |
| “Cada zombi actualiza su observador de chunks aunque no se vea.” | En el cliente, los remotos no actualizan `movableChunkObserver` (`if (bIsChunkObserver && !isEntityRemote)`); lo hace el servidor. |
| “86 `ParticleSystem` en el bundle de Arlene.” | Están en los prefabs de gibs/desmembramiento, no en el zombi vivo. El zombi vivo no lleva partículas activas. |
| “Avatar de 74 huesos.” | El esqueleto serializado tiene 83 nodos; el conteo exacto de huesos deformadores no cambia el análisis. |

---

## 10. Referencias

### Código y assets

- `/tmp/opencode/7dtd-src/AvatarController.cs` — `ResetAnimations` 785-792; setters de parámetros 1419-1484.
- `/tmp/opencode/7dtd-src/AvatarZombieController.cs` — `Update` 202-263; `LateUpdate` 266-316; `UpdateLayerStateInfo` 319-328; `SetLayerWeights` 331-336; `ResetAnimations` 338-343.
- `/tmp/opencode/7dtd-src/BodyAnimator.cs` — 105-106, 126-139.
- `/tmp/opencode/7dtd-src/EModelBase.cs` — `Init` 368-398; `PostInit` 497-499; `SetVisible` 1832-1852; `SetFade` 1854-1878; `DoRagdoll` 887-958; `StartRagdoll` 1045-1118; `SetRagdollDead` 1121-1133; `DisableRagdoll` 1135-1199; `CaptureRagdollBones` 1202-1230; `FrameUpdateRagdoll` 1396-1511; `Update/LateUpdate` 713-740; `LookAtUpdate` 649-705; `CrouchUpdate` 611-619; skin quality 1698-1722.
- `/tmp/opencode/7dtd-src/EntityAlive.cs` — `Init` 2082-2128; `PostInit` 2130-2143; `VisiblityCheck` 2538-2555; `Update` 3818-3864; `LateUpdate` 3867-3870; `NotifyRootMotion` 3890-3893; `MoveEntityHeaded` 4006-4032; `DoRagdoll` 5082-5129; `timeStayAfterDeath` 2261-2263.
- `/tmp/opencode/7dtd-src/Entity.cs` — `Update` 790-832; `updateTransform` 835-886; `ApplyFixedUpdate` 915-942; `bIsChunkObserver` 802-809.
- `/tmp/opencode/7dtd-src/World.cs` — `SetEntitiesVisibleNearToLocalPlayer` 2463-2480; `TickEntities` 2482-2521; `EntityActivityUpdate` 2626-2684.
- `/tmp/opencode/7dtd-src/GameManager.cs` — `Update` 1499-1508; `UpdateTick` 1618-1672; `SetEntitiesVisibleNearToLocalPlayer` 1636-1639.
- `/tmp/opencode/7dtd-src/ChunkManager.cs` — `CopyChunksToUnity` 604-613; `doCopyChunksToUnity` 616-713; `FindNextChunkToCopy` 496-525.
- `/tmp/opencode/7dtd-src/ChunkCluster.cs` — `chunkRegenerateAt` 952-968; lista 3×3 1133-1159.
- `/tmp/opencode/7dtd-src/Chunk.cs` — `OnDisplayBlockEntities` 3393-3417.
- `/tmp/opencode/7dtd-src/DynamicMeshManager.cs` — `Update` 1664-1772; `ForceLoadDataAroundPosition` 741-779.
- `/tmp/opencode/7dtd-src/DynamicMeshSettings.cs` — `MaxRegionLoadMsPerFrame = 2` 43.
- `/tmp/opencode/7dtd-src/DyMeshRegionLoadRequest.cs` — corrutina 52-126; sync 105-126, 225-273.
- `/tmp/opencode/7dtd-src/NetEntityDistribution.cs` — config 54-71; `OnUpdateEntities` 86-188.
- `/tmp/opencode/7dtd-src/NetEntityDistributionEntry.cs` — `updatePlayerEntity` 111-145.
- `/tmp/opencode/7dtd-src/AIDirectorBloodMoonComponent.cs` — `AddPlayerToParty` 265-286; `StartBloodMoon` 202-221.
- `/tmp/opencode/7dtd-src/AIDirectorBloodMoonParty.cs` — `TryAddPlayer` 257-268; `InitParty` 277-287; `SpawnZombie` 295-324; `SeekTarget` 363-413.
- `/tmp/opencode/7dtd-src/PhysicsBodyColliderBase.cs` — 34-70.
- `/tmp/opencode/7dtd-src/PhysicsBodyCapsuleCollider.cs` — 47-75.
- `/tmp/opencode/7dtd-src/PhysicsBodyInstance.cs` — 39-50, 91-96.
- `/tmp/opencode/7dtd-src/ServerHelper.cs` — `SetupForServer` 5-13.
- `/tmp/opencode/7dtd-src/FastTags.cs` — `CombineTags(ref)` 259-300.
- `/tmp/opencode/7dtd-src/Progression.cs` — `Update` 190-202.
- `/tmp/opencode/7dtd-src/EntityBuffs.cs` — `SetCustomVar` 504-521.
- `/tmp/opencode/7dtd-src/ItemAction.cs` — `UpdateNozzleParticlesPosAndRot` 332-334.
- `Data/Addressables/Standalone/zombies_assets_entities/zombies/arlene.bundle` — prefabs `ZArlene`, `ZArleneFeral`, `ZArleneRadiated`; LODGroup; SMR; Rigidbody; CharacterJoint; Animator.
- `Data/Addressables/Standalone/zombies_assets_entities/zombies/common.bundle` — `ZController` (4 capas, 251 clips, `m_MultiThreadedStateMachine=true`).
- `Data/Config/entityclasses.xml` — `zombieTemplateMale` 529-556; `LookAtAngle` 698; `TimeStayAfterDeath` 709; `CrouchType` 545.

### Logs

- `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-29__21-23-00.txt` — BM 8 jugadores; mínimo 5,87 FPS en línea 6400 con `Zom: 0`; prefs de Dynamic Mesh 573-579; `BlockDamageAI/BM` 536-537; `BloodMoonEnemyCount` 539.
- `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-29__20-21-48.txt` — solo con 12 zombis; 54,15 FPS en línea 2891; stack de `CopyChunksToUnity` 2925-2940.

### Documentación Unity

- `AnimatorCullingMode` (2022.3): <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/AnimatorCullingMode.html>
- `SkinnedMeshRenderer.updateWhenOffscreen` (2022.3): <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/SkinnedMeshRenderer-updateWhenOffscreen.html>
- `LODGroup` (2022.3): <https://docs.unity3d.com/2022.3/Documentation/Manual/class-LODGroup.html>
- Unity Profiler: <https://docs.unity3d.com/2022.3/Documentation/Manual/Profiler.html>
