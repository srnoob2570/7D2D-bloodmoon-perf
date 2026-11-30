# Medir el coste visual de P5

Type: research
Status: resolved
Blocked by: —

## Question

¿Qué coste tiene P5 en el cliente durante la Luna de Sangre y qué optimizaciones tienen headroom real?

Investigar, con el código de V3.4, los assets y los datos disponibles:

- Estado real del `Animator` (el prefab usa `CullUpdateTransforms`; `ResetAnimations()` lo pasa a `AlwaysAnimate` tras un knockdown); coste de `AvatarZombieController.LateUpdate` y de los estados de animación.
- LODs: umbrales actuales, uso real de LOD2/LOD3 y coste de los SMR cosméticos (pelo, ojos).
- Ragdolls: joints, rigidbodies, picos al morir y coste de PhysX.
- Dynamic Mesh y `CopyChunksToUnity`: presupuesto de 2.500 µs/frame y correlación con daño a bloques.
- GC y allocaciones por frame en los bucles de entidades.
- Qué se puede medir en una BM de 8 jugadores con CPU limitada y qué se puede medir solo con código/docs.

Entregar: hipótesis priorizadas, métodos de medida, riesgos de root motion/gameplay y preguntas para P5. No implementar.

## Answer

**Estado: resuelto.** Informe completo: [`research/07-p5-coste-visual.md`](../research/07-p5-coste-visual.md).

Hallazgos que corrigen el documento:

- **P5 no explica la BM de 5,9 FPS:** `Zom: 0`; el cuello era la instanciación. P5 se mide después de P0-P3.
- **Techo real por cliente ≈30, no 96.** Las parties se fusionan a 80 m (`TryAddPlayer`, `cPartyJoinDistance=80`); cupo `min(30, 12 × miembros)`. Con 8 juntos: 30 por cliente; separados: 12 por cliente y 96 total del servidor.
- **El prefab no está en `AlwaysAnimate`.** `ZArlene` trae `CullUpdateTransforms` (m_CullingMode=1); `ResetAnimations()` solo se llama desde `EModelBase.DisableRagdoll()` al levantarse de un knockdown, y deja `AlwaysAnimate` para el resto de la vida. `BodyAnimator` es del jugador local.
- **Por zombi/frame:** 6 callbacks `MonoBehaviour` + `OnAnimatorMove`; ~14-15 llamadas nativas al Animator (4+4 `GetCurrentAnimatorStateInfo`, 2 `SetLayerWeight`, setters, `IsInTransition`). En LOD2: 2 draw calls, ~3.400 tris, ~5.400 vértices. Con 30: ~420-450 llamadas/frame, ~60 draw calls, ~102.000 tris. GPU skinning activo.
- **LOD:** LOD2 desde ~16,1 m; LOD3 nunca dentro de 90 m; el pelo solo se ve <5,4 m (desactivarlo a distancia es no-op); el ojo es un SMR fuera del LODGroup, 1 draw call extra a todas las distancias. LOD1 tiene más vértices que LOD0 pero Bone2 vs Bone4.
- **Ragdoll por zombi:** 11 `Rigidbody`, 10 `CharacterJoint`, 12 `CapsuleCollider`. Los 40 RB/30 joints del bundle son totales de variantes+gibs. En BM `timeStayAfterDeath /= 3` → ~10 s. Varias muertes seguidas son el pico de PhysX más plausible.
- **`CopyChunksToUnity`:** 2.500 µs/frame no es techo duro; puede vaciar hasta 9 chunks sucios de la lista 3×3 antes de comprobar tiempo (`ChunkManager.cs:604-613`; `ChunkCluster.cs:1133-1159`). `GameManager` copia cada frame, también sin tick. `OnDisplayBlockEntities` instancia block entities en main thread.
- **Dynamic Mesh:** `DynamicMeshManager` tiene su propio `Update()`; `dmsConductor` es Dynamic Music System. El presupuesto de 2 ms es de la corrutina; `CreateOpaqueMeshSync` lo ignora. `DynamicMeshLandClaimOnly` no se lee en código gestionado; efecto real sin verificar.
- **GC:** no hay allocación gestionada por zombi/frame. Sí: `Sort(Comparison<T>)` en `EntityActivityUpdate` (20 Hz), clones de material en `SetFade` al aparecer (~1 s), array de `GetComponentsInChildren` en `SetVisible`. `ALLOC_TEMP_MAIN` es allocator nativo.
- **Cifras corregidas:** los 86 ParticleSystem están en gibs/desmembramiento, no en el zombi vivo; el esqueleto tiene 83 nodos, no 74 huesos; el cliente remoto no actualiza `movableChunkObserver`.

Hipótesis priorizadas: H1 Animator + callbacks de ~30 zombis; H2 ragdolls agrupados; H3 `AlwaysAnimate` acumulado tras knockdowns; H4 daño a bloques → `CopyChunksToUnity`; H5 LOD/SMR con poco recorrido; H6 GC no principal; H7 cliente CPU-bound.

Riesgos para P5: el servidor/host necesita el Animator para root motion; `CullCompletely` puede romper muerte/ragdoll; `CullUpdateTransforms` es más seguro; `ResetAnimations` revierte el culling tras knockdown; `SetVisible(true)` reactiva todos los renderers; `SetFade` clona materiales.

Preguntas para el ticket 08: alcance cliente/host/SP, escala 30 vs 12, presupuesto visual, `CullCompletely` vs `CullUpdateTransforms`, umbral por distancia/visibilidad, política de ragdolls, LOD/SMR, CopyChunks/Dynamic Mesh, GC, criterio de aceptación, mods e instrumentación.
