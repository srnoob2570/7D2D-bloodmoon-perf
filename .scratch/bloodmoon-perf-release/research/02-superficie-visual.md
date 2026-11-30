# Research 02 — Superficie visual de P5 (V3.4.0 b10)

**Ticket:** `.scratch/bloodmoon-perf-release/issues/02-superficie-visual.md`
**Juego:** 7 Days to Die V3.4.0 (b10), Unity 2022.3.62f2, Mono, LinuxPlayer 64-bit.
**Fuente primaria:** `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` (23 MB, 799.639 líneas). Las referencias `Assembly-CSharp.cs:línea` son de ese archivo. El IL de respaldo es `/tmp/opencode/b10il/assembly-csharp.il`.
**Assets:** `Data/Addressables/Standalone/zombies_assets_entities/zombies/arlene.bundle` y `common.bundle`, inspeccionados con UnityPy 1.25.4.
**Estado:** investigación cerrada; no se implementa nada.

**Niveles de evidencia**

| Nivel | Significado |
|---|---|
| **[C]** | Verificado en código, IL, asset, XML o documentación oficial. |
| **[H]** | Inferencia razonable; falta medir o probar en runtime. |
| **[M]** | Magnitud que exige banco/BM; no se deduce del código. |

---

## 0. Respuesta corta

1. **La superficie visual real es más pequeña de lo que sugiere el ticket.** El zombi tiene 6 callbacks Unity por frame: `EntityAlive.Update` (que absorbe `Entity.Update` vía `base.Update`), `EntityAlive.LateUpdate`, `EModelBase.Update`, `EModelBase.LateUpdate`, `AvatarZombieController.Update` y `AvatarZombieController.LateUpdate`; más `AvatarRootMotion.OnAnimatorMove`. El Animator añade ~14-15 llamadas nativas/frame. [C]
2. **`CullUpdateTransforms` y `AlwaysAnimate` son valores de `AnimatorCullingMode`, no métodos.** El único sitio que escribe `cullingMode` en un zombi es `AvatarController.ResetAnimations()` (`AlwaysAnimate`) y `EModelBase.StartRagdoll()` (`AlwaysAnimate` + animator deshabilitado). `BodyAnimator` también escribe `AlwaysAnimate`, pero es de jugadores/NPC, no de zombis. [C]
3. **El prefab `ZArlene` ya viene en `CullUpdateTransforms` (1).** `ResetAnimations()` lo pasa a `AlwaysAnimate` solo al levantarse de un knockdown (`DisableRagdoll` → `ResetAnimations`); a partir de ahí el zombi queda en `AlwaysAnimate` el resto de su vida. No se llama al spawn. [C]
4. **`AvatarZombieController.Update` ya tiene un early return para remotos invisibles, pero `isVisible` no es visibilidad de cámara.** Es el fade por distancia de `EntityAlive.VisiblityCheck`: 90 m (120 m apuntando). En un cliente todos los zombis están a ≤80 m (el servidor solo distribuye enemigos a 80 m: `Assembly-CSharp.cs:225865`), así que `isVisible` acaba siendo `true` para todos tras el fade de ~1 s. Una vez completado el fade, el early return no ahorra nada en la práctica. [C]
5. **`AvatarZombieController.LateUpdate` no comprueba visibilidad ni `isVisible`; solo `anim.enabled`.** Hace 5 llamadas nativas/frame y es donde vive la detección de fin de animación de muerte y el `DoRagdoll` de respaldo. No se puede saltar sin romper muerte/levantada. [C]
6. **Saltar `StartRagdoll` en el cliente no equivale a “quitar el ragdoll”: elimina la única representación de muerte.** En un cliente, `EModelBase.OnDeath` no hace nada para un remoto ya spawneado (`IsServer == false` y `IsSpawned() == true`); el ragdoll que llega por `NetPackageEntityRagdoll` es el que sustituye a la animación de muerte. Si se ignora, el zombi muerto se queda en su pose previa (idle/caminar) hasta desaparecer. [C]
7. **El ragdoll de cliente se puede limitar, pero hay que decidir qué se ve.** `StartRagdoll` deshabilita el Animator, pasa los colliders de hueso a `Ragdoll`, pausa el collider principal y desactiva `PhysicsTransform`; `FrameUpdateRagdoll` corre cada frame. Congelar el más antiguo con `physicsBody.SetColliderMode(All, Disabled)` + saltar `FrameUpdateRagdoll` conserva la pose pero deja un cadáver estático; hacerlo solo fuera de cámara evita el artefacto visible. [C]/[H]
8. **Nivel 2 seguro: saltar `AvatarZombieController.Update` en remotos fuera de cámara; mantener `LateUpdate`.** `Update` hace 10 llamadas nativas; `LateUpdate` hace 5 y es necesario para `baseStateInfo`, muerte y get-up. Reafirmar `CullUpdateTransforms` tras `ResetAnimations` es seguro; `CullCompletely` no se usa en la release. [C]
9. **Nivel 3 “cosmético local” no tiene un SMR barato que justifique el nombre.** El ojo (`FeralEye`, tag `E_BP_Eye`) es el único SMR fuera del `LODGroup`: 1 draw call, 67-148 vértices, sombras apagadas. El pelo (`hairLOD0/1`) está dentro del `LODGroup` y ya se apaga en LOD2 (~16,1 m con FOV 60 y altura 1,86 m): apagarlo a distancia es un no-op. El cuerpo LOD0-3 no se toca. La palanca cosmética que sí corre cada frame en local es `EModelBase.LateUpdate` (crouch/look-at); `UpdateHeadState` y `JiggleOn` son marginales o ya están limitados por distancia. [C]
10. **`SetVisible` es el punto que reactiva todo.** `AvatarHumanController.SetVisible` recorre *todos* los `Renderer` del modelo (incluidos ojo y pelo) y los enciende/apaga. `SetFade` clona materiales por renderer durante el fade de aparición. Cualquier política de SMR debe reaplicarse después de un `SetVisible` que realmente cambie de estado y después del fade. [C]
11. **No hay pooling de zombis.** `EntityFactory` hace `Instantiate` y `Entity.OnEntityUnload` hace `Destroy`; `EModelInstanceAssets`/`EModelBase.OnDestroy` liberan los assets por referencia. Un parche no debe retener `Entity`/`EModelBase` después del unload. [C]
12. **Detección de rol:** `GameManager.IsDedicatedServer` (solo dedicado), `ConnectionManager.Instance.IsServer` (SP y host), `entity.isEntityRemote` (`!IsServer`, y el jugador local se fuerza a `false`). En host/SP los zombis son locales (`isEntityRemote == false`): el nivel 2 es inerte allí y el nivel 1 debe conservar el ragdoll local. [C]

---

## 1. Alcance, fuentes y límites

### 1.1 Fuentes

- Código decompilado b10: `Assembly-CSharp.cs`. El IL se usa solo para confirmar accesibilidad/virtualidad.
- Assets reales: `arlene.bundle` (`ZArlene`, `ZArleneFeral`, `ZArleneRadiated`), `common.bundle` (`ZController`). La jerarquía y los tags se inspeccionaron con UnityPy 1.25.4.
- XML: `Data/Config/entityclasses.xml` (`zombieTemplateMale` 529-556, `LookAtAngle` 698, `TimeStayAfterDeath` 709).
- Documentación previa: `docs/investigacion-tecnica.md` §13.9; `.scratch/bloodmoon-perf/research/07-p5-coste-visual.md`; `docs/protocolo-medicion.md` §5.2 y §8.2.
- Documentación Unity 2022.3: `AnimatorCullingMode`, `Renderer.isVisible`, `GeometryUtility.TestPlanesAABB`, `SkinnedMeshRenderer.updateWhenOffscreen`, `Animator.keepAnimatorStateOnDisable`, `LODGroup`.

### 1.2 Límites

- No se ha ejecutado una BM con zombis vivos en esta máquina; no hay `pp`, Profiler ni captura de `perf` para esta investigación.
- No se ha probado en runtime si `Renderer.isVisible` sirve como proxy de “zombi en cámara”, ni si `OnAnimatorMove` se invoca con el Animator culled.
- No se ha probado si congelar un ragdoll con `SetColliderMode(Disabled)` deja la pose estable y sin colliders activos.
- Las cifras de milisegundos no existen; solo conteos y puntos de parche.

---

## 2. Mapa de tipos y estados

| Tipo | Rol en P5 | Métodos/campos clave | Líneas |
|---|---|---|---|
| `EModelBase` | Modelo, ragdoll, visibilidad, fade, LOD/skin | `Init`, `Update`, `LateUpdate`, `OnDeath`, `DoRagdoll`, `StartRagdoll`, `SetRagdollDead`, `DisableRagdoll`, `FrameUpdateRagdoll`, `SetRagdollOff`, `SetVisible`, `SetFade` | 161384-163564 |
| `AvatarController` | Base de animación; setters de parámetros y `ResetAnimations` | `anim`, `entity`, `ResetAnimations`, `Update`, `NotifyAnimatorMove` | 16938-18782 |
| `AvatarHumanController` | Visibilidad de renderers y switch de modelo | `isVisible`, `isVisibleInit`, `bipedT`, `SetVisible`, `SwitchModelAndView` | 18783-18981 |
| `AvatarZombieController` | Callbacks de zombi, capas, muerte, knockdown | `Update`, `LateUpdate`, `UpdateLayerStateInfo`, `SetLayerWeights`, `ResetAnimations`, `StartDeathAnimation` | 20729-22484 |
| `AvatarRootMotion` | Acumula `deltaPosition` para root motion | `OnAnimatorMove` | 20150-20173 |
| `Entity` | Estado remoto, transform, física, unload | `RootMotion`, `HasDeathAnim`, `PhysicsTransform`, `isEntityRemote`, `Update`, `OnUpdateEntity`, `PhysicsPause`, `SetDead`, `OnEntityUnload` | 107699-122306 |
| `EntityAlive` | Vida/muerte, fade por distancia, `emodel` | `emodel` (en `Entity`), `Init`, `PostInit`, `VisiblityCheck`, `CanEntityBeSeen`, `IsDead`, `DoRagdoll`, `MoveEntityHeaded` | 122307-137824 |
| `World` | Tick de entidades y visibilidad por distancia | `Entities`, `EntityAlives`, `SetEntitiesVisibleNearToLocalPlayer`, `TickEntities`, `TickEntity`, `EntityActivityUpdate` | 340500-346730 |
| `GameManager` | Tick 20 Hz y guard de dedicado | `IsDedicatedServer`, `UpdateTick`, llamada a `SetEntitiesVisibleNearToLocalPlayer` | 520049, 521185-521205 |
| `ConnectionManager` | Rol servidor/cliente | `IsServer`, `IsClient` | 221891-221893 |
| `NetPackageEntityRagdoll` | Ragdoll remoto | `Setup`, `ProcessPackage` | 230820-230950 |

---

## 3. `EModelBase`

### 3.1 Lifecycle y pooling

| Hecho | Evidencia |
|---|---|
| `Entity.Init` crea el `EModelBase` con `AddComponent(modelType)` y llama `emodel.Init(world, this, assets)`. | `Assembly-CSharp.cs:108763-108788`. |
| `EModelBase.Init` guarda `assets`, pone `visible = false`, resuelve `modelTransformParent = FindModel(transform)`, llama `createModel`, crea el `AvatarController` y llama `InitCommon`. | `Assembly-CSharp.cs:161741-161775`. |
| `createModel` instancia `assets.Mesh` bajo `modelTransformParent`; el modelo no se reutiliza entre entidades. | `Assembly-CSharp.cs:163267-163320`. |
| `EModelBase.OnDestroy` hace `assets.Release()`; `EModelInstanceAssets.Release` libera los handles de malla y material alternativo. | `Assembly-CSharp.cs:161889-161892`, `107629-107637`. |
| `EModelBase.Detach` destruye los hijos del modelo, el `AvatarController` y el propio `EModelBase`. | `Assembly-CSharp.cs:163431-163441`. |
| `Entity.OnEntityUnload` llama `emodel.OnUnload()` y destruye `RootTransform.gameObject`. No hay devolución a pool. | `Assembly-CSharp.cs:110101-110140`, `110130`. |
| `EntityFactory.CompleteEntity` hace `Object.Instantiate(prefabT, ...)`; no hay pool de zombis. `GameObjectPool` se usa para block entities/ítems, no para `Entity`. | `Assembly-CSharp.cs:138072-138100`; `GameObjectPool` 578633. |
| `EModelBase.OnUnload` es virtual y vacío en la base. | `Assembly-CSharp.cs:161884-161887`. |

**Consecuencia:** no hay “pooling de zombis” que restaurar; el ciclo es `Instantiate` → `Init/PostInit` → `OnEntityUnload`/`Destroy`. Un parche que guarde referencias a `Entity`/`EModelBase` en una lista estática debe limpiarlas en `OnEntityUnload` o `OnDestroy`; si no, retiene objetos destruidos y crece con cada BM. [C]

### 3.2 Visibilidad y fade

| Hecho | Evidencia |
|---|---|
| `EModelBase.visible` es una propiedad auto; `SetVisible` la fija y delega en `avatarController.SetVisible`. | `Assembly-CSharp.cs:161735-161742`, `163205-163225`. |
| `SetVisible(bool, bool _isKeepColliders)`: si `_isKeepColliders`, recorre `modelTransformParent.GetComponentsInChildren(rendererList)` y enciende/apaga; si `_bVisible == false`, retorna antes de llamar al `AvatarController`. | `Assembly-CSharp.cs:163205-163225`. |
| `SetFade` recorre `modelTransformParent.GetComponentsInChildren(rendererList)`, usa `renderer.material` (clona material la primera vez) y escribe `_Fade` en `MaterialPropertyBlock`. | `Assembly-CSharp.cs:163227-163251`. |
| `EntityAlive.InitPostCommon` pone `emodel.SetVisible(false)` y `emodel.SetFade(0)` para entidades con `EntityFlags.AIHearing` (zombis). | `Assembly-CSharp.cs:124390-124421`. |
| `EntityAlive.Update` mueve `renderFade` hacia `renderFadeTarget` y, si `emodel.visible != (renderFade > 0.01f)`, llama `SetVisible`. | `Assembly-CSharp.cs:126147-126157`. |
| `EntityAlive.VisiblityCheck` solo cambia `renderFadeTarget`; no toca renderers ni cámara. | `Assembly-CSharp.cs:124831-124849`. |
| `AvatarHumanController.SetVisible` hace early return si `isVisible == _b && isVisibleInit`; si ejecuta, recorre `bipedT.GetComponentsInChildren<Renderer>(true)` y pone `enabled = _b` a todos. | `Assembly-CSharp.cs:18889-18906`. |
| `bipedT` es `entity.emodel.GetModelTransform()` (el modelo `Graphics/Model`), que contiene los 7 SMR y el esqueleto; no contiene el nodo `Physics`. | `Assembly-CSharp.cs:18865-18882`; bundle. |

**Consecuencia:** `SetVisible(true)` no siempre reenciende un SMR que un parche apagó: si `isVisible` ya era `true`, el early return deja el renderer como estaba. El ciclo real de fade es `false` (spawn) → `true` (fade-in); ahí sí reenciende todo. Una política de SMR debe aplicar después de un `SetVisible` que haya cambiado de estado, no confiar en que `SetVisible(true)` la restaure. [C]

### 3.3 Ragdoll: estados, coste y puntos de parche

`EModelBase.ERagdollState` (`Assembly-CSharp.cs:161400-161410`):

| Estado | Significado | Transición |
|---|---|---|
| `Off` | Sin ragdoll. | `StartRagdoll` → `On`; `SpawnWithRagdoll` → `SpawnWait`. |
| `On` | Ragdoll activo; `FrameUpdateRagdoll` mueve la entidad al pelvis, aplica fuerza al servidor remoto y espera a que baje la velocidad. | `DisableRagdoll(false)` → `BlendOutGround`; `DisableRagdoll(true)`/`SetRagdollOff` → `Off`; muerte → `SetRagdollDead` → `Dead`. |
| `BlendOutGround` | Mezcla de levantada en el suelo (0,25 s). | → `BlendOutStand`. |
| `BlendOutStand` | Mezcla de levantada de pie (0,7 s). | → `Stand`. |
| `Stand` | Reactiva `PhysicsTransform` (0,8 s). | → `StandCollide`. |
| `StandCollide` | Espera 1,7 s y `SetRagdollOff`. | → `Off`. |
| `SpawnWait` | Espera a que el chunk tenga collision mesh. | `StartRagdoll(float.MaxValue)` → `On`. |
| `Dead` | Cadáver; `BlendRagdollZeroBones` y, tras `ragdollDuration`, colliders `RagdollDead`. | Se queda hasta el unload. |

| Hecho | Evidencia |
|---|---|
| `StartRagdoll` exige `HasRagdoll()` y no estar marcado para unload; obtiene `ragdollAnimator = avatarController.GetAnimator()`. | `Assembly-CSharp.cs:162418-162437`. |
| Pone `ragdollState = On`, `entity.OnRagdoll(true)`, `cullingMode = AlwaysAnimate`, `keepAnimatorStateOnDisable = true`, `animator.enabled = false`, `Animation.cullingType = AlwaysAnimate` y `enabled = false`. | `Assembly-CSharp.cs:162441-162462`. |
| Captura huesos (`CaptureRagdollBones`, `CaptureRagdollZeroBones`), pasa los colliders de hueso a `EnumColliderMode.Ragdoll`, llama `entity.PhysicsPause()`, `SetStun(Prone)`, `SetCVar("ragdoll", 1)`. | `Assembly-CSharp.cs:162462-162472`. |
| Para no-jugador desactiva `entity.PhysicsTransform.gameObject`. | `Assembly-CSharp.cs:162473-162476`. |
| Si la entidad ya está muerta, fuerza `stunTime = 0.3f` y llama `SetRagdollDead()`. | `Assembly-CSharp.cs:162456-162461`. |
| `SetRagdollDead` pone `ragdollState = Dead` y limita `maxDepenetrationVelocity = 2`, `maxAngularVelocity = 1` en todos los `ragdollPoses[i].rb`. | `Assembly-CSharp.cs:162494-162506`. |
| `DisableRagdoll(false)` (knockdown) devuelve colliders a `Collision`, destruye `RagdollWhenHit`, llama `avatarController.ResetAnimations()` (→ `AlwaysAnimate`), hace `CrossFadeInFixedTime` a `Knockdown - Chest/Back` y pasa a `BlendOutGround`. | `Assembly-CSharp.cs:162508-162573`. |
| `FrameUpdateRagdoll` corre cada frame mientras `ragdollState != Off`; en `On` mueve la entidad al pelvis, acumula `ragdollTime`, y solo llama `DisableRagdoll` si `ragdollTime >= ragdollDuration` y la velocidad del pelvis es ≤0,5 (o >10 s). | `Assembly-CSharp.cs:162769-162850`. |
| En `Dead`, `FrameUpdateRagdoll` hace `BlendRagdollZeroBones` y, tras `ragdollDuration`, cambia colliders a `RagdollDead` y `ragdollDuration = float.MaxValue`. | `Assembly-CSharp.cs:162850-162865`. |
| `SetRagdollOff` limpia `ragdollPoses`/`ragdollZeroBones`, reactiva `PhysicsTransform`, `ClearStun`, `CheckAnimFreeze`. | `Assembly-CSharp.cs:162888-162902`. |
| `EModelBase.OnDeath` en servidor llama `DoRagdoll(in _dmResponse)`; en cliente, si `IsServer == false` y `!entityAlive.IsSpawned()`, `SpawnWithRagdoll`; para un remoto ya spawneado no hace nada. | `Assembly-CSharp.cs:162204-162246`. |
| `AvatarZombieController.StartDeathAnimation` solo se llama desde `EModelBase.OnDeath` (rama sin ragdoll). | `Assembly-CSharp.cs:162226`, `21335-21360`; no hay otro call site. |
| El cliente recibe el ragdoll por `NetPackageEntityRagdoll.ProcessPackage` → `emodel.DoRagdoll(..., isRemote: true)`. | `Assembly-CSharp.cs:230930-230950`. |
| `Entity.SetDead` desactiva `physicsRBT.gameObject` y llama `emodel.SetDead`; `EModelBase.SetDead` solo pasa a `RagdollDead` si `ragdollState == On`. | `Assembly-CSharp.cs:109765-109800`, `163188-163202`. |
| `PhysicsBodyInstance.SetColliderMode` con `Disabled` apaga colliders y deja los rigidbodies kinemáticos; con `Ragdoll` los activa en `RagdollLayer`, y con `RagdollDead` en capa 17. | `Assembly-CSharp.cs:252409-252420`, `252666-252705`; `PhysicsBodyColliderBase.enableRigidBody` 252512-252540. |

**Lectura para nivel 1:** hay dos familias de parche:

- **Saltar el ragdoll muerto en cliente remoto** (`StartRagdoll` prefix con `entity.IsDead()`): ahorra la activación de PhysX y todo el `FrameUpdateRagdoll`, pero **no hay animación de muerte** en el cliente; el cadáver queda en la pose previa. Es un artefacto visible si ocurre en cámara. Solo es aceptable si se limita a muertes fuera de cámara y se oculta/despawnea el cadáver, o si se sustituye por `StartDeathAnimation`.
- **Capear/congelar ragdolls**: se dejan empezar N y se congelan los más viejos con `physicsBody.SetColliderMode(All, Disabled)` + `FrameUpdateRagdoll` prefix para los congelados. `ragdollPoses` es público (`List<RagdollPose>` con `rb` público), así que el congelado no exige reflexión. `deathUpdateTime` es público (`Assembly-CSharp.cs:123058`) y sirve de edad barata. Esto conserva la caída de los primeros N, pero los congelados quedan estáticos; si se congelan en cámara, se nota. [C]/[H]

**Riesgo de colliders al saltar el ragdoll:** `StartRagdoll` es lo que pasa los colliders de hueso a `Ragdoll` y desactiva `PhysicsTransform`; si se salta, `Entity.SetDead` desactiva `physicsRBT` (el `LargeEntityBlocker`), pero los colliders de hueso creados por `PhysicsBodyInstance` pueden seguir en `Collision`. Hay que verificar en runtime si el cadáver sigue bloqueando/intacto; si sí, el skip debe acompañarse de `SetColliderMode(All, Disabled)`. [C]/[H]

### 3.4 LOD, `skinQuality` y SMR cosméticos

Datos del prefab `ZArlene` (`arlene.bundle`, UnityPy):

| Dato | Valor |
|---|---|
| `SkinnedMeshRenderer` | 7: `FeralEye`, `hairLOD0`, `hairLOD1`, `LOD0`, `LOD1`, `LOD2`, `LOD3`. |
| Tags | `FeralEye` = `E_BP_Eye` (tag 48); `LOD0-3` = `E_Mesh` (tag 45); `hairLOD0/1` sin tag. |
| `LODGroup` | 4 niveles: 0,60 / 0,30 / 0,10 / 0,0187. LOD0 = LOD0+hairLOD0; LOD1 = LOD1+hairLOD1; LOD2 = LOD2; LOD3 = LOD3. El ojo no está en el `LODGroup`. |
| `Animator` | `enabled=1`, `cullingMode=1` (`CullUpdateTransforms`), `applyRootMotion=true`, `keepAnimatorStateOnDisable=false`. |
| `SkinnedMeshRenderer.updateWhenOffscreen` | `false` en los 7. |
| `SkinQuality` | LOD0 = `Bone4` (4); LOD1-3, ojo y pelo = `Auto` (0), que el runtime pasa a `Bone2`. |

| Hecho | Evidencia |
|---|---|
| `EntityAlive.PostInit` busca el `LODGroup` en `emodel.GetModelTransform()` y solo cambia el último umbral a `0.003`. | `Assembly-CSharp.cs:124423-124437`. |
| `EModelBase.SwitchModelAndView` recorre los `SkinnedMeshRenderer` no-jugador: `SkinQuality.Auto` → `Bone2`; para el tag `E_BP_Eye` fija `rootBone = headTransform`, `localBounds` y `shadowCastingMode = Off`; al resto les fija `rootBone = bipedPelvisTransform`. | `Assembly-CSharp.cs:163070-163090`. |
| `SwitchModelAndView` también pone `updateWhenOffscreen = true` a los SMR del arma en la mano derecha, no al cuerpo. | `Assembly-CSharp.cs:163107-163115`. |
| `SetFade` solo escribe `_Fade` a renderers con tag `LOD`, `E_Mesh` o shader `Game/Character`; el ojo puede caer en el shader, pero el pelo/cuerpo sí. | `Assembly-CSharp.cs:163237-163247`. |
| `SetVisible` enciende/apaga todos los renderers, incluidos ojo y pelo. | `Assembly-CSharp.cs:18889-18906`. |

**Lectura para nivel 3:**

- **Pelo:** no es palanca. Está en LOD0/1 y el `LODGroup` ya lo apaga en LOD2 (~16,1 m con FOV 60 y altura 1,86 m). Apagarlo a distancia no ahorra nada. Corrección a la investigación previa: `hairLOD1` está en LOD1, así que el pelo llega hasta ~16,1 m, no solo hasta ~5,4 m. [C]
- **Ojo:** único SMR fuera del `LODGroup`; 1 draw call por zombi, 67-148 vértices, sin sombras. Apagarlo a distancia ahorra como máximo 30 draw calls en 30 zombis. Es seguro visualmente (no afecta al esqueleto ni al Animator), pero el beneficio es pequeño y hay que reaplicar tras `SetVisible`. [C]/[H]
- **Cuerpo LOD0-3:** no tocar. Forzar LOD2 antes de tiempo o desactivar SMR de malla rompe el `LODGroup`, el skinning y las sombras; además el ticket lo excluye. [C]
- **`skinQuality`:** no es una palanca de P5; ya está en `Bone2`/`Bone4` y no cambia en runtime. [C]
- **`updateWhenOffscreen=false`:** la doc de Unity dice que desactivarlo “también desactiva la actualización de animaciones”; la interacción exacta con `Animator.cullingMode` no está clara. No se debe usar como sustituto de medir; puede que el skinning ya se esté saltando fuera de pantalla. [C]/[H]

### 3.5 `Update`, `LateUpdate`, `LookAt`, `Crouch`, `HeadState`

| Método | Qué hace | Coste/cuándo | Línea |
|---|---|---|---|
| `EModelBase.Update` | `FrameUpdateRagdoll()` y `UpdateHeadState()` si `modelTransformParent != headTransform`. | Cada frame; `FrameUpdateRagdoll` sale temprano si `Off`; `UpdateHeadState` es barato salvo `Growing/Shrinking`. | 162086-162094 |
| `EModelBase.LateUpdate` | `BlendRagdoll()` si `ragdollIsBlending`; si `EntityAlive` y `!IsRagdollActive`, `CrouchUpdate` (si `crouchType > 0`) y `LookAtUpdate` (si `lookAtEnabled`). | Cada frame; los zombis tienen `CrouchType=1` y `LookAtAngle=60`, así que ambos corren. | 162096-162114 |
| `CrouchUpdate` | Multiplica `localRotation` de `neckParentTransform` y su padre por un quaternion de 28°. | 2 transform writes si hay crouch. | 161984-161993 |
| `LookAtUpdate` | Calcula blend, `lookAtRot`, y escribe `neckTransform.rotation` y `headTransform.rotation` con `Slerp`. | Varias lecturas/escrituras de Transform y quaternions por frame. | 162022-162079 |
| `UpdateHeadState` | Escala la cabeza en `Growing/Shrinking`; en `Standard/BigHead` solo corrige si el scale no coincide. | Barato en zombis normales. | 163475-163528 |

**Consecuencia:** el “cosmético local” que realmente corre por frame es `EModelBase.LateUpdate` (look-at/crouch), no un SMR. Saltarlo para zombis locales fuera de cámara ahorra escrituras de Transform y cálculo de quaternions, no llamadas al Animator. Si se salta, hay que excluir `IsRagdollActive`/`ragdollIsBlending` para no congelar la mezcla de levantada. [C]

### 3.6 Puntos de parche candidatos en `EModelBase`

| Método | Firma/IL | Virtual | Uso candidato | Precaución |
|---|---|---|---|---|
| `StartRagdoll(float)` | `public bool`; IL 557070 | No | Prefix para saltar ragdoll muerto remoto, o contar/capear. | Es el único trigger cliente del ragdoll de muerte; saltarlo elimina la caída. |
| `DoRagdoll(in DamageResponse, RagdollMode, float)` | `public void`; IL 162344 | No | Alternativa para interceptar la muerte/knockdown antes del cálculo de fuerza. | No distingue por sí mismo cliente/servidor; hay que mirar `entity.isEntityRemote`/`IsServer`. |
| `DoRagdoll(RagdollMode, float, EnumBodyPartHit, Vector3, Vector3, bool)` | `public void`; IL 162260 | No | El overload que recibe `isRemote: true` desde `NetPackageEntityRagdoll`. | Es también el que envía el paquete al servidor cuando se llama desde cliente; no cortar el envío si se quiere sincronizar. |
| `SetRagdollDead()` | `public void`; IL 557265 | No | Postfix para congelar/dormir cuerpos o contar cadáveres. | Se llama al iniciar un ragdoll de muerte y desde `SetDead`; dormir aquí impide la caída. |
| `FrameUpdateRagdoll()` | `public void`; IL 558174 | No | Prefix para saltar el update de un ragdoll congelado. | También actualiza la posición de la entidad; si se salta, hay que fijar la posición antes. |
| `DisableRagdoll(bool)` | `public void`; IL 557313 | No | Postfix para reaplicar culling o contar el fin del ragdoll. | En knockdown llama `ResetAnimations` y deja `AlwaysAnimate`; no saltarlo. |
| `SetRagdollOff()` | `public void`; IL 558511 | No | Postfix para limpiar contadores. | Es privado en el original (publicized); no es API estable. |
| `SetVisible(bool, bool)` | `public virtual`; IL 559631 | Sí | Postfix para reaplicar política de SMR. | El early return de `AvatarHumanController.SetVisible` puede hacer que no se ejecute. |
| `SetFade(float)` | `public void`; IL 559688 | No | No tocar; solo instrumentar si se mide el coste de spawn. | Clona materiales y recorre renderers; no es steady-state. |

**Acceso original:** varios de estos métodos son `private`/`protected` en el ensamblado original y aparecen públicos por el publicizer (`PublicizedFrom`). `StartRagdoll`, `SetRagdollDead`, `FrameUpdateRagdoll` y `SetRagdollOff` llevan `PublicizedFrom(Private)`; `EModelBase.Update/LateUpdate` llevan `PublicizedFrom(Protected)`. Harmony los puede enganchar con `AccessTools.Method`, pero no son API estable y un cambio de build puede romperlos. `StartRagdoll` es `public` en el IL publicizado pero **no virtual**; un prefix que devuelva `false` funciona, un `transpiler` es más frágil. [C]

---

## 4. `AvatarController` y `AvatarZombieController`

### 4.1 Callbacks y coste por frame

| Callback | Frecuencia/condición | Trabajo | Línea |
|---|---|---|---|
| `AvatarZombieController.Update` | Cada frame; early return si `!isVisible && entity.isEntityRemote` (con `RootMotion`) o si falta `bipedT`/`anim`/`anim.avatar`/`anim.enabled`. | `base.Update()` (hit layer), `UpdateLayerStateInfo`, `SetLayerWeights`, `SetFloat(Forward)`, `SetInteger(MovementState)`, `SetBool(IsClimbing)`; condicional `SetTrigger(Electrocute)`. | 20923-20984 |
| `AvatarZombieController.LateUpdate` | Cada frame; early return si falta `entity`/`bipedT`/`anim`/`anim.enabled`. **No mira `isVisible`.** | `UpdateLayerStateInfo`, dos `UpdateNozzleParticlesPosAndRot`, `IsInTransition(0)`, detección de muerte (`isInDeathAnim`), `isCrawler`/`isSuppressPain`. | 20986-21033 |
| `AvatarRootMotion.OnAnimatorMove` | Cuando el Animator actualiza. | `NotifyAnimatorMove` → `EntityAlive.NotifyRootMotion` → `accumulatedRootMotion += animator.deltaPosition`. | 20167-20173; `AvatarController.cs:17701-17704`; `EntityAlive.cs:126183-126186`. |

Llamadas nativas al Animator:

| Momento | Llamada | Nº |
|---|---|---|
| `Update` | `GetCurrentAnimatorStateInfo(0..3)` en `UpdateLayerStateInfo` | 4 (si `layerCount > 3`; `ZController` tiene 4 capas) |
| `Update` | `IsInTransition(2)`, `SetLayerWeight(1)`, `SetLayerWeight(2)` en `SetLayerWeights` | 3 |
| `Update` | `SetFloat(Forward)`, `SetInteger(MovementState)`, `SetBool(IsClimbing)` | 3 |
| **Total `Update`** | | **10** + condicionales (`SetLayerWeight` de hit, `SetTrigger` de electrocute) |
| `LateUpdate` | `GetCurrentAnimatorStateInfo(0..3)` | 4 |
| `LateUpdate` | `IsInTransition(0)` | 1 |
| **Total `LateUpdate`** | | **5** + `SetBool(jumpHash)` condicional |

Fuente: `Assembly-CSharp.cs:21035-21052`, `20923-21033`; los setters `_setFloat/_setInt/_setBool` llaman al `Animator` sin comparar (`Assembly-CSharp.cs:18352-18370`). [C]

### 4.2 Culling real

| Hecho | Evidencia |
|---|---|
| El prefab `ZArlene` tiene `m_CullingMode = 1` (`CullUpdateTransforms`), no `AlwaysAnimate`. | `arlene.bundle`, UnityPy. |
| `AvatarController.ResetAnimations` pone `cullingMode = AlwaysAnimate` y `enabled = true`. | `Assembly-CSharp.cs:17718-17726`. |
| `AvatarZombieController.ResetAnimations` llama a `base.ResetAnimations()` y hace `anim.Play("None", 1/2)`. | `Assembly-CSharp.cs:21054-21060`. |
| `ResetAnimations` solo se llama desde `EModelBase.DisableRagdoll` al levantarse de un knockdown (`!isSetAlive && !entity.IsDead()`), no al spawn. | `Assembly-CSharp.cs:162556`. |
| `StartRagdoll` pone `cullingMode = AlwaysAnimate` antes de deshabilitar el animator. | `Assembly-CSharp.cs:162448-162451`. |
| `BodyAnimator.initBodyAnimator` pone `defaultCullingMode = AlwaysAnimate`, pero `BodyAnimator` pertenece a `AvatarCharacterController`/`AvatarLocalPlayerController`/NPC, no a `AvatarZombieController`. | `Assembly-CSharp.cs:22609-22620`; `AvatarZombieController` no referencia `BodyAnimator`. |
| No hay ninguna escritura de `CullCompletely` en `Assembly-CSharp.cs`; solo `AlwaysAnimate` (3 sitios) y el valor del prefab. | grep sobre el archivo. |

**Lectura:** `CullUpdateTransforms` no detiene el grafo de estados; solo evita retarget/IK/escritura de transforms cuando el renderer no es visible. `CullCompletely` sí lo detendría y rompería la detección de muerte/pose al volver a cámara. El prefab ya está en `CullUpdateTransforms`; el problema es que un knockdown lo degrada a `AlwaysAnimate` para siempre. [C]/[H]

### 4.3 Capas y estado

| Hecho | Evidencia |
|---|---|
| `AvatarController` guarda `anim`, `entity`, `hitLayerIndex`, `hitWeight`, `hitWeightTarget`, `hitWeightDuration`. | `Assembly-CSharp.cs:17411-17477`. |
| `AvatarController.Update` solo hace trabajo de capa de hit: si `hitLayerIndex >= 0` y `hitWeight != hitWeightTarget`, mueve `hitWeight` y llama `anim.SetLayerWeight(hitLayerIndex, hitWeight)`. | `Assembly-CSharp.cs:18179-18223`. |
| `AvatarZombieController.UpdateLayerStateInfo` es privado (publicized) y lee estados 0, 1, 2 y 3 si `anim.layerCount > 3`. | `Assembly-CSharp.cs:21035-21045`; IL 70508. |
| `AvatarZombieController.SetLayerWeights` es privado y hace `IsInTransition(2)`, `SetLayerWeight(1, 1)`, `SetLayerWeight(2, 0/1)`. | `Assembly-CSharp.cs:21047-21052`; IL 70550. |
| `SetLayerWeights` no se llama desde `LateUpdate`; `LateUpdate` solo refresca `UpdateLayerStateInfo`. | `Assembly-CSharp.cs:20986-21033`. |
| `AvatarController.ResetAnimations` no restaura pesos de capa; solo `cullingMode` y `enabled`. | `Assembly-CSharp.cs:17718-17726`. |

**Consecuencia:** si se salta `Update` para un remoto fuera de cámara, los pesos de capa quedan en el último valor (normalmente 1/1). Al volver a cámara, el siguiente `Update` los reescribe. No hay una “restauración” separada; el estado del Animator nunca se detuvo. [C]

### 4.4 Muerte y knockdown

| Hecho | Evidencia |
|---|---|
| `AvatarZombieController.StartDeathAnimation` pone `isInDeathAnim = true`, `didDeathTransition = false`, fija `MovementState`, `IsAlive=false`, `HitBodyPart`, `HitRandomValue`, `SetFallAndGround(false)` y dispara `DeathTrigger`. | `Assembly-CSharp.cs:21335-21360`. |
| `LateUpdate` detecta `baseStateInfo.tagHash == deathHash && baseStateInfo.normalizedTime >= 1 && !IsInTransition(0)` y llama `entity.emodel.DoRagdoll(DamageResponse.New(_fatal: true))` si `HasDeathAnim`. | `Assembly-CSharp.cs:21012-21027`. |
| También dispara ragdoll si `HasDeathAnim && RootMotion && isCollidedHorizontally`. | `Assembly-CSharp.cs:21024-21028`. |
| En un cliente puro, `EModelBase.OnDeath` no llama `StartDeathAnimation` para un remoto spawneado; el ragdoll llega por paquete del servidor. Por eso el `LateUpdate` de muerte es un camino de respaldo, no el camino principal de un zombi estándar con `HasRagdoll=true`. | `Assembly-CSharp.cs:162204-162246`; `125614-125617`. |
| Un knockdown en cliente también se inicia en el servidor: `EModelBase.DoRagdoll(..., isRemote:false)` envía `NetPackageEntityRagdoll` al servidor si `!IsServer && entity.isEntityRemote`; el servidor hace `StartRagdoll` y retransmite. | `Assembly-CSharp.cs:162260-162333`. |

**Riesgo:** si se salta `StartRagdoll` para todo remoto muerto, no se ve caída; si se salta solo `AvatarZombieController.LateUpdate`, se pierde la detección de muerte de respaldo y el get-up. La combinación segura es mantener `LateUpdate` y limitar el ragdoll por otra vía. [C]

### 4.5 Puntos de parche candidatos en `AvatarController`/`AvatarZombieController`

| Método | Firma/IL | Virtual | Uso candidato | Precaución |
|---|---|---|---|---|
| `AvatarZombieController.Update()` | `public override`; IL 70076 `public virtual` | Sí (override) | Prefix `return false` para remotos fuera de cámara. | Ahorra 10 llamadas nativas; no toca `LateUpdate` ni muerte. Los timers `attackPlayingTime`, `actionTimeActive`, `timeSpecialAttack2Playing`, `timeRagePlaying` y `electrocuteTime` dejan de decrementar mientras está saltado. |
| `AvatarZombieController.LateUpdate()` | `public` no virtual; IL 70316 | No | **No saltar.** Solo instrumentar. | Es el que refresca `baseStateInfo` y detecta muerte/get-up; 5 llamadas nativas. |
| `AvatarZombieController.ResetAnimations()` | `public override`; IL 70609 | Sí | Postfix: si remoto y cliente, `anim.cullingMode = CullUpdateTransforms`. | No hacer prefix `return false`: el animator quedaría deshabilitado tras el ragdoll. |
| `AvatarController.ResetAnimations()` | `public virtual`; IL 60086 | Sí | Alternativa al postfix anterior; solo se ejecuta cuando el override llama a `base`. | Un mod que reemplace el override puede saltarse el base. |
| `AvatarZombieController.UpdateLayerStateInfo()` | `public` publicized; IL 70508 | No | No parchear por separado; ya se ahorra al saltar `Update`. | Privado en el original; no es API estable. |
| `AvatarZombieController.SetLayerWeights()` | `public` publicized; IL 70550 | No | No parchear por separado. | Ídem. |
| `AvatarHumanController.SetVisible(bool)` | `public override`; IL 63524 | Sí (override) | Postfix para reaplicar política de ojo/hair. | Early return si `isVisible == _b && isVisibleInit`; no se ejecuta siempre. |
| `AvatarController.NotifyAnimatorMove` | `public virtual`; IL 17701 | Sí | No tocar; es root motion. | En host/SP es la fuente de movimiento autoritativo. |

---

## 5. `EntityAlive`, `Entity` y `World`

### 5.1 `emodel`, `IsDead`, `PostInit`

| Hecho | Evidencia |
|---|---|
| `Entity.emodel` es un campo público `EModelBase`. | `Assembly-CSharp.cs:108006`. |
| `EntityAlive.Init` llama `base.Init`, `InitStats`, `switchModelView(ThirdPerson)`, `InitPostCommon`. | `Assembly-CSharp.cs:124375-124382`. |
| `EntityAlive.PostInit` llama `emodel.PostInit`, `ApplySpawnState`, ajusta el último LOD a 0.003 y `GameEventManager.HandleSpawnModifier`. | `Assembly-CSharp.cs:124423-124437`. |
| `EntityAlive.IsDead` devuelve `base.IsDead() || RecordedDamage.Fatal`; `base.IsDead()` es `bDead`. | `Assembly-CSharp.cs:127032-127039`, `109755-109760`. |
| `EntityAlive.SetDead` llama `base.SetDead()` y pone `Stats.Health = 0`. | `Assembly-CSharp.cs:125295-125300`. |
| `Entity.SetDead` desactiva `physicsRBT` y llama `emodel.SetDead`; `EModelBase.SetDead` solo pasa a `RagdollDead` si el ragdoll está `On`. | `Assembly-CSharp.cs:109765-109800`, `163188-163202`. |
| `EntityAlive.DoRagdoll(in DamageResponse)` y el overload con `RagdollMode` solo delegan en `emodel.DoRagdoll`. | `Assembly-CSharp.cs:127657-127665`. |

### 5.2 `VisiblityCheck` vs `CanEntityBeSeen` vs cámara

| Señal | Qué mide | Coste | Línea |
|---|---|---|---|
| `EntityAlive.VisiblityCheck(distanceSqr, isZoom)` | Distancia al jugador local: `<8100` (90 m) o `<14400` (120 m apuntando) → `renderFadeTarget = 1`; si no, 0. Solo para `EntityFlags.AIHearing`. | Muy barato; 20 Hz. | 124831-124849 |
| `EntityAlive.CanEntityBeSeen(other, checkViewCone)` | Línea de visión de gameplay: distancia de vista, cono, `Voxel.Raycast` y cambio temporal de capa del modelo. | Caro; no es visibilidad de renderer. | 126579-126640 |
| `Renderer.isVisible` | “¿Necesita renderizarse en alguna cámara?”, incluye sombras y Scene view en editor. | Barato, pero se actualiza en render; un frame de retraso. | Doc Unity 2022.3. |
| `GeometryUtility.TestPlanesAABB` + `CalculateFrustumPlanes` | Frustum conservador; puede dar falsos positivos; no ocluye. | 6 planos + bounds por zombi; reutilizar arrays. | Doc Unity 2022.3. |
| Distancia al jugador local | Predecible y barata, pero no distingue “detrás de la pared” ni “fuera del frustum”. | 1 resta + `sqrMagnitude`. | `entity.position`, `World.GetPrimaryPlayer()`. |

**Consecuencia:** `VisiblityCheck` no sirve para decidir “fuera de cámara”; solo controla el fade por distancia. `CanEntityBeSeen` es IA, no render. Para el nivel 2 hay que elegir entre `Renderer.isVisible` (barato, un frame tarde, incluye sombras) y frustum (conservador, sin oclusión); si no se puede determinar, tratar como visible y no saltar. Para el frustum, usar `World.GetPrimaryPlayer().playerCamera` (`Assembly-CSharp.cs:144137-144139`), no `Camera.main`: el juego puede tener otras cámaras. [C]/[H]

### 5.3 Tick de entidades y distancia

| Hecho | Evidencia |
|---|---|
| `GameManager.UpdateTick` corre cuando `GameTimer.elapsedTicks > 0`; `GameTimer` se instancia con `20f`. | `Assembly-CSharp.cs:521185-521205`, `579293`. |
| `UpdateTick` llama `m_World.TickEntities(partialTicks)` y, si no es dedicado, `m_World.SetEntitiesVisibleNearToLocalPlayer()`. | `Assembly-CSharp.cs:521201-521205`. |
| `World.SetEntitiesVisibleNearToLocalPlayer` recorre `Entities.list`, salta al jugador primario y llama `VisiblityCheck((entity.position - cameraPos).sqrMagnitude, aimingGun)`. | `Assembly-CSharp.cs:342949-342966`. |
| `World.TickEntities` arma `tickEntityList` con todas las entidades menos el jugador, llama `TickEntity(primaryPlayer)`, `EntityActivityUpdate()` y reparte el resto en slices. | `Assembly-CSharp.cs:342968-343008`. |
| `World.TickEntity` hace `SetLastTickPos`, `OnUpdatePosition`, `CheckPosition`, gestión de chunk y `OnUpdateEntity` si el chunk está cargado; para remotos, `Entity.OnUpdateEntity` sale temprano. | `Assembly-CSharp.cs:343036-343098`, `110063-110070`. |
| `World.EntityActivityUpdate` calcula el jugador más cercano, `aiClosest`, `aiActiveScale` y `JiggleOn` con `sqrDist < 36` (<6 m). | `Assembly-CSharp.cs:343112-343179`. |
| `Entity.Update` corre cada frame y hace `updateTransform()` (lerp de posición/rotación; para remoto, `ApplyFixedUpdate` + `PhysicsTransform`), observador de chunks solo si `!isEntityRemote`, y audio. | `Assembly-CSharp.cs:108479-108520`. |
| `Entity.updateTransform` no actualiza el transform si `emodel.IsRagdollOn`. | `Assembly-CSharp.cs:108524-108535`. |

**Consecuencia:** el tick de 20 Hz no es el frame de render; `Entity.Update` y los callbacks `MonoBehaviour` corren cada frame. La distancia de `VisiblityCheck` es 90/120 m, pero el servidor solo envía zombis a ≤80 m (`Assembly-CSharp.cs:225865`); el fade-out casi nunca ocurre. [C]

### 5.4 Remoto vs local, host/SP y dedicado

| Rol | `GameManager.IsDedicatedServer` | `ConnectionManager.IsServer` | `entity.isEntityRemote` de zombis | Efecto P5 |
|---|---|---|---|---|
| Dedicado | `true` | `true` | `false` | P5 debe ser inerte; no instalar parches o guardar cada prefix. |
| Host / single-player | `false` | `true` | `false` | Los zombis son locales: nivel 2 (remoto) no aplica; nivel 1 debe conservar ragdoll; nivel 3 puede aplicar cosmético local. |
| Cliente puro | `false` | `false` | `true` (jugador local `false`) | Nivel 1/2 aplican a zombis remotos. |

Evidencia:

- `GameManager.IsDedicatedServer` se calcula de `-dedicated` en la línea de comandos. `Assembly-CSharp.cs:520049-520073`.
- `ConnectionManager.IsServer` es `protocolManager.IsServer`; `IsClient` es `protocolManager.IsClient`. `Assembly-CSharp.cs:221891-221893`.
- `Entity.Awake` pone `isEntityRemote = !ConnectionManager.Instance.IsServer`. `Assembly-CSharp.cs:108423-108428`.
- `EntityPlayerLocal.Awake` fuerza `isEntityRemote = false`. `Assembly-CSharp.cs:145126`.
- `World.IsRemote()` devuelve `!IsServer`. `Assembly-CSharp.cs:343840-343843`.

### 5.5 Root motion

| Hecho | Evidencia |
|---|---|
| Los zombis tienen `RootMotion=true` (`zombieTemplateMale`). | `entityclasses.xml:541`. |
| `AvatarHumanController.SwitchModelAndView` añade `AvatarRootMotion` al `bipedT` si `entity.RootMotion`. | `Assembly-CSharp.cs:18865-18882`. |
| `AvatarRootMotion.OnAnimatorMove` → `AvatarController.NotifyAnimatorMove` → `EntityAlive.NotifyRootMotion` → `accumulatedRootMotion += animator.deltaPosition`. | `Assembly-CSharp.cs:20167-20173`, `17701-17704`, `126183-126186`. |
| `EntityAlive.MoveEntityHeaded` descarta `accumulatedRootMotion` y retorna si `isEntityRemote && CurrentStun == None && !IsDead() && !IsAnimationHitRunning()`. | `Assembly-CSharp.cs:126288-126307`. |
| Si el remoto está muerto, aturdido o en animación de golpe, el camino usa `accumulatedRootMotion` para el movimiento. | `Assembly-CSharp.cs:126307-126330`. |
| En host/SP (`!isEntityRemote`) el root motion es autoritativo; desactivar el Animator o `CullCompletely` rompe el movimiento. | `Assembly-CSharp.cs:126288-126330`; prior research. |

**Consecuencia:** el nivel 2 solo debe tocar remotos en cliente puro. El nivel 3 no debe desactivar el Animator ni `AvatarZombieController.Update` en local; el cosmético local es `EModelBase.LateUpdate`, no la animación. [C]

---

## 6. Niveles 1-3: puntos de parche y restauración

> El ticket 06 propone 0=off, 1=ragdoll, 2=animación remota, 3=cosmético local. Esta sección mapea cada nivel a métodos concretos y dice qué se restaura. No decide el contrato; eso es el ticket 06.

### 6.1 Tabla de niveles

| Nivel | Objetivo | Punto(s) de parche candidatos | Condición | Qué ahorra | Restauración | Riesgo principal |
|---|---|---|---|---|---|---|
| **0** | Off / vanilla exacto | Ninguno | — | — | — | — |
| **1** | Ragdoll remoto | `EModelBase.StartRagdoll(float)` prefix; alternativa `EModelBase.DoRagdoll(in DamageResponse, ...)`; para capar, `StartRagdoll` + `FrameUpdateRagdoll` + `physicsBody.SetColliderMode(All, Disabled)` | `!IsDedicatedServer && !ConnectionManager.IsServer && entity.isEntityRemote && entity.IsDead()`; para capar, contar `World.EntityAlives` con `IsRagdollDead`/`IsRagdollOn` y `entity.IsDead()`, ordenar por `deathUpdateTime` | Activación de 11 RB/10 joints/12 cápsulas por cadáver, `FrameUpdateRagdoll` y PhysX sostenido | El skip no se restaura en el cadáver; se despawnea en `timeStayAfterDeath` (10 s en BM). El cap no se descongela en caliente: el cadáver se va con el despawn y el nivel se reinicia al arrancar; no hay hot reload. | Sin caída visible; cadáver en pose previa. El cap congela poses a media caída. |
| **2** | Animación remota | `AvatarZombieController.Update()` prefix `return false`; `AvatarZombieController.ResetAnimations()` postfix `CullUpdateTransforms`; opcional `EModelBase.LateUpdate()` prefix para remotos si se quiere ahorrar look-at/crouch | `!IsDedicatedServer && !ConnectionManager.IsServer && entity.isEntityRemote && !visibleEnCamara`; para culling, solo `entity.isEntityRemote` | 10 llamadas nativas de `Update` por zombi/frame; `EModelBase.LateUpdate` ahorra Transform (no Animator); `AvatarZombieController.LateUpdate` (5 nativas) no se toca; el grafo del Animator sigue | El siguiente `Update` en cámara reanuda; no hay estado que restaurar. El culling se revierte a `AlwaysAnimate` en el próximo knockdown si no se reaplica; con P5 off/restart vuelve el vanilla. | Parámetros de animación obsoletos al entrar (posible salto de pose); timers de ataque/electrocución dejan de decrementar; `EModelBase.LateUpdate` no debe saltarse si hay ragdoll/levantada. |
| **3** | Cosmético local | `EModelBase.LateUpdate()` prefix para locales fuera de cámara; `UpdateHeadState`/`EModelBase.Update` solo si se mide; `AvatarHumanController.SetVisible` postfix + referencia al SMR del ojo si se opta por SMR | `!IsDedicatedServer && !entity.isEntityRemote && !visibleEnCamara && !emodel.IsRagdollActive` para look-at/crouch; para ojo, distancia y `visible` | Look-at/crouch: escrituras de Transform y quaternions. Ojo: 1 draw call por zombi. Pelo: 0 (ya LOD-culled). | Look-at/crouch: el siguiente `LateUpdate` en cámara reanuda; `lookAtBlendPer` puede dar un salto. Ojo: `renderer.enabled = true` al acercarse o tras un `SetVisible` que cambie de estado; reaplicar tras `SwitchModelAndView`. | El ojo es un ahorro mínimo; el pelo es no-op; saltar `EModelBase.LateUpdate` con ragdoll activo congela la levantada. |

### 6.2 Nivel 1 en detalle

**Coste por cadáver:** 11 `Rigidbody`, 10 `CharacterJoint` y 12 `CapsuleCollider` por variante de Arlene (`.scratch/bloodmoon-perf/research/07-p5-coste-visual.md` §3.4; `arlene.bundle`). [C]

**Hecho clave:** el cliente no tiene animación de muerte propia para un zombi estándar con ragdoll. `EModelBase.OnDeath` solo llama `StartDeathAnimation` en la rama `else` (sin ragdoll); para `HasRagdoll=true` y `IsServer=false`, un remoto spawneado no hace nada. El cliente espera `NetPackageEntityRagdoll` y `StartRagdoll` es el que deshabilita el Animator y lanza el ragdoll. Si se salta, el zombi se queda en la pose de idle/caminar hasta el despawn. [C]

Por eso, “nivel 1 = saltar `DoRagdoll` en remotos” no es una decisión cerrada: exige una de estas tres políticas, y el ticket 06 debe elegir:

1. **Solo fuera de cámara:** saltar `StartRagdoll` si el cadáver no se ve; si se ve, dejar el ragdoll. No hay artefacto visible inmediato, pero un cadáver que entra en cámara antes de los 10 s aparece en pose previa. Se puede ocultar el cadáver off-camera (`AvatarHumanController.SetVisible(false)`) para que no aparezca; sigue siendo un pop.
2. **Sustituir por animación de muerte:** en el cliente, ignorar el ragdoll y llamar `avatarController.StartDeathAnimation(...)`; `AvatarZombieController.LateUpdate` detectará el final y llamará `DoRagdoll` (que el nivel 1 vuelve a saltar), dejando el cadáver en la pose final. Esto conserva una caída animada sin PhysX, pero cuesta Animator por cada muerte y hay que evitar el bucle.
3. **Capar/congelar, no saltar:** dejar que los primeros N ragdolls caigan y congelar los más viejos con `physicsBody.SetColliderMode(All, Disabled)` + `FrameUpdateRagdoll` prefix. Conserva la caída de N; los congelados quedan estáticos. El pico inicial sigue limitado por N, no por 30.

**Restauración:** un ragdoll saltado no se puede “restaurar” en el mismo cadáver sin volver a llamar `StartRagdoll` con la fuerza/duración originales, que no se conservan; el cadáver se va en `timeStayAfterDeath` (10 s en BM). Un ragdoll congelado se puede descongelar reactivando colliders/rigidbodies, pero la pose quedó fijada y el `FrameUpdateRagdoll` perdió tiempo; lo sano es dejarlo hasta el despawn. El nivel se lee al arrancar; no hay hot reload. [C]

**Contadores:** `ragdolls_activos` (`emodel.IsRagdollOn || IsRagdollDead` y `entity.IsDead()`), `ragdolls_congelados`, `ragdolls_saltados`, `ragdoll_cap_alcanzado`, `ragdoll_edad_max` (`deathUpdateTime`), `ragdoll_pose_fijada`. No contar `IsRagdollActive` como “cadáver”: incluye `BlendOut*`/`Stand`.

### 6.3 Nivel 2 en detalle

**Punto principal:** `AvatarZombieController.Update()` prefix. El original ya sale temprano si `!isVisible && entity.isEntityRemote`, pero `isVisible` es el fade de 90 m y en cliente es `true` para todos los zombis a ≤80 m (`Assembly-CSharp.cs:225865`). El prefix debe usar una señal de cámara propia, no `isVisible`. [C]

**Qué se salta:** `base.Update()` (hit layer), `UpdateLayerStateInfo`, `SetLayerWeights`, `SetFloat(Forward)`, `SetInteger(MovementState)`, `SetBool(IsClimbing)`, `SetTrigger(Electrocute)` condicional. Son 10 llamadas nativas + condicionales. [C]

**Qué no se salta:** `AvatarZombieController.LateUpdate` (5 llamadas y muerte/get-up), `Entity.Update` (posición/lerp), `EntityAlive.Update` (fade/stats), `EntityAlive.LateUpdate` (stats), `AvatarRootMotion.OnAnimatorMove` (root motion; en remoto normal se descarta, pero no se debe romper el caso muerto/aturdido/golpe). [C]

**Culling:** el prefab ya está en `CullUpdateTransforms`; el único cambio útil es reafirmarlo tras `ResetAnimations` (knockdown) para remotos. Un postfix en `AvatarZombieController.ResetAnimations` o `AvatarController.ResetAnimations` es suficiente. **No usar `CullCompletely`**: detendría el grafo y la detección de muerte/pose. [C]/[H]

**Restauración:** no hay estado persistente. Al volver a cámara, el siguiente `Update` reanuda los parámetros y pesos. El culling vuelve a `AlwaysAnimate` en el próximo knockdown si no se reaplica; con P5 off/restart, el vanilla es `CullUpdateTransforms` en el prefab y `AlwaysAnimate` tras knockdown. [C]

**Riesgos:** timers de ataque/electrocución congelados; `baseStateInfo` se refresca en `LateUpdate`, así que la muerte no depende de `Update`; si un mod dispara una animación de ataque mientras está off-camera, el `SetTrigger` se ejecuta igual (no está en `Update`), pero `attackPlayingTime` no decrementa hasta volver; el `isAttackImpact` puede llegar tarde. Es visual/cliente. [C]/[H]

### 6.4 Nivel 3 en detalle

**Si “cosmético local” significa SMR:**

- **Ojo (`FeralEye`/`E_BP_Eye`)**: único SMR fuera del `LODGroup`; 1 draw call, 67-148 vértices, sombras off. Apagarlo a distancia (p. ej. >20-30 m) es seguro para el esqueleto y el Animator. Se restaura al acercarse o cuando `SetVisible` cambie de estado; hay que reaplicar tras `SwitchModelAndView`/`SetFade` si el modelo se reconstruye. Ahorro máximo: 30 draw calls con 30 zombis. [C]/[H]
- **Pelo (`hairLOD0/1`)**: está en el `LODGroup`; ya se apaga en LOD2. Apagarlo a distancia no ahorra nada; no incluirlo. [C]
- **Cuerpo LOD0-3 / `skinQuality`**: fuera de alcance; no tocar. [C]

**Si “cosmético local” significa comportamiento (sin SMR):**

- `EModelBase.LateUpdate` para zombis locales fuera de cámara, con `!entity.isEntityRemote`, `!emodel.IsRagdollActive` y visibilidad de cámara. Ahorra `CrouchUpdate` + `LookAtUpdate` (Transform/quaternions), no Animator. Es la palanca que realmente corre por frame en host/SP. [C]
- `UpdateHeadState` dentro de `EModelBase.Update` es barato en `Standard`; no justifica un parche propio salvo que el contador muestre `Growing/Shrinking` frecuente (no es el caso de zombis normales). [C]
- `JiggleOn` ya está limitado a <6 m por `EntityActivityUpdate`; `ClothSimOn` es de jugadores, no de zombis. No son palanca de nivel 3. [C]

**Restauración:** look-at/crouch se reanuda en el siguiente `LateUpdate`; puede haber un salto de `lookAtBlendPer`/`lookAtRot` al entrar en cámara. El ojo se reenciende con `renderer.enabled = true`; `SetVisible(false→true)` también lo reenciende, pero un `SetVisible(true)` con `isVisible` ya `true` no ejecuta. Reaplicar tras `SetVisible`/`SwitchModelAndView`/fade. [C]

**Fuera de P5:** `LODGroup`/SMR de cuerpo, `CopyChunksToUnity`/Dynamic Mesh y GC no tienen punto de parche en esta superficie. `SetVisible`/`SetFade` sí allocan al spawn (array de renderers y clones de material), pero no son steady-state ni parte del nivel 3. El pelo es no-op y el ojo es 1 draw call; si el ticket 06 quiere un nivel 3 con payoff, la palanca es el look-at/crouch local, no la malla. [C]

### 6.5 Guardas mínimas (fail-closed)

| Guarda | Comportamiento |
|---|---|
| `GameManager.IsDedicatedServer` | No instalar parches o devolver el original en cada prefix. El dedicado necesita su Animator/ragdoll. |
| `emodel == null`, `avatarController == null`, `anim == null`, `bipedT == null` | Devolver el original; no saltar. Son estados de init/unload. |
| `World.GetPrimaryPlayer() == null` o `playerCamera == null` | Tratar como visible; no saltar. |
| `AccessTools.Method`/campo requerido ausente | No instalar el nivel; log de error; bajar a nivel 0. |
| `Renderer.isVisible`/frustum indeterminado | Tratar como visible; no saltar. |
| `entity.IsDead()` en nivel 1 | Solo saltar ragdoll de muerte; no tocar knockdowns vivos. |

---

## 7. Riesgos

1. **Root motion:** el servidor/host necesita el Animator; en host/SP los zombis son locales y `MoveEntityHeaded` usa `accumulatedRootMotion`. El nivel 2 solo toca remotos en cliente puro; el nivel 3 no debe desactivar el Animator ni `AvatarZombieController.Update` en local. [C]
2. **Knockdown:** `StartRagdoll` + `DisableRagdoll` + `ResetAnimations` dejan el Animator en `AlwaysAnimate`. Un prefix que salte `ResetAnimations` deja el Animator deshabilitado y el zombi no se levanta. Hay que hacer postfix de culling, no prefix de skip. [C]
3. **Muerte:** en cliente estándar la caída es el ragdoll del servidor; no hay animación de muerte local. Saltar `StartRagdoll` deja el cadáver en pose previa. `LateUpdate` debe seguir vivo para el caso sin ragdoll. [C]
4. **Ragdoll:** `StartRagdoll` deshabilita el Animator y pasa colliders a `Ragdoll`; `SetRagdollDead` limita velocidades; `FrameUpdateRagdoll` mueve la entidad al pelvis. Congelar sin fijar posición/pose puede dejar el cadáver flotando o a medio caer. [C]
5. **Animaciones de ataque:** `StartAnimationAttack` dispara el trigger directamente, pero `attackPlayingTime`/`isAttackImpact` se actualizan en `AvatarZombieController.Update`. Saltar `Update` off-camera puede retrasar el impacto visual al volver; el daño es del servidor. [C]
6. **Pooling:** no hay pool de zombis; `Instantiate`/`Destroy`. Las listas de contadores deben limpiarse en `OnEntityUnload`/`OnDestroy`. [C]
7. **Cambio de distancia:** `VisiblityCheck` es 90/120 m, pero el servidor retira a 80 m (`Assembly-CSharp.cs:225865`); el fade-out casi no ocurre. Una política de SMR basada en distancia debe usar su propio umbral y reaplicar al entrar/salir. [C]
8. **Cambio de nivel en caliente:** no hay hot reload; el nivel se lee al arrancar. Cambiarlo exige reinicio. No se puede “apagar” un nivel y esperar que los cadáveres/animators existentes vuelvan a vanilla. [C]
9. **Mods:** 26 mods Harmony pueden parchear `AvatarController`, `EModelBase`, `LODGroup` o ragdoll. Un postfix de `ResetAnimations` o `StartRagdoll` puede quedar antes/después de otro; probar vanilla + 26 y documentar conflictos. [C]/[H]
10. **`SetVisible`/fade:** `SetVisible` enciende todos los renderers; `SetFade` clona materiales durante ~1 s al aparecer. Aplicar políticas de SMR durante el fade puede dejar materiales/property blocks inconsistentes; hacerlo después de `renderFade == renderFadeTarget`. [C]
11. **Colliders del cadáver:** si se salta el ragdoll, los colliders de hueso pueden quedar en `Collision`; verificar que el cadáver no bloquea. Si bloquea, el skip debe acompañarse de `SetColliderMode(All, Disabled)`. [C]/[H]
12. **Dedicado:** cualquier parche de nivel 1/3 debe guardar `GameManager.IsDedicatedServer` o no instalarse; el servidor necesita su ragdoll y su Animator para el movimiento autoritativo. [C]

---

## 8. Contadores y smoke

### 8.1 Contadores baratos

| Contador | Fuente | Frecuencia | Coste |
|---|---|---|---|
| `p5_level` | Config estática | 1/arranque | 0 |
| `p5_remote`, `p5_local` | `World.EntityAlives` + `entity.isEntityRemote` | 1 Hz | O(n) ~300 |
| `p5_live`, `p5_dead` | `entity.IsDead()` | 1 Hz | O(n) |
| `p5_ragdoll_on`, `p5_ragdoll_dead` | `emodel.IsRagdollOn`, `IsRagdollDead` | 1 Hz | O(n) |
| `p5_update_skipped` | Incremento en prefix de `Update` | Por evento | 1 suma |
| `p5_late_skipped` | Incremento en prefix de `EModelBase.LateUpdate` | Por evento | 1 suma |
| `p5_ragdoll_skipped`, `p5_ragdoll_frozen` | Incremento en `StartRagdoll`/freeze | Por evento | 1 suma |
| `p5_cull_always`, `p5_cull_update`, `p5_cull_complete` | `anim.cullingMode` | 1 Hz | 1 lectura |
| `p5_anim_disabled` | `anim.enabled` | 1 Hz | 1 lectura |
| `p5_visible_flag` | `avatarController.isVisible` | 1 Hz | 1 lectura |
| `p5_camera_visible` | `Renderer.isVisible` o frustum cacheado | 1 Hz o 5 Hz | 1-7 lecturas / bounds |
| `p5_eye_off` | `renderer.enabled` del ojo | 1 Hz | 1 lectura |
| `p5_patch_errors` | Contador de fallos de `AccessTools.Method` | 1/arranque | 0 |

Reglas:

- No llamar `GetCurrentAnimatorStateInfo` en contadores; no es barato y no hace falta.
- No llamar `LODGroup.GetLODs()` por frame: devuelve un array nuevo y `GetCurrentLOD` no existe en 2022.3. Si se necesita el LOD, usar distancia/`renderer.enabled` o cachear el array.
- No usar LINQ ni `string.Format` por frame; escribir CSV solo con `Diagnostics=true`.
- `Renderer.isVisible` se lee con al menos un frame de retraso y cuenta sombras; documentarlo en el CSV.
- `p5_ragdoll_on` no es “cadáver”: `IsRagdollOn` es `On` o `Dead`; `IsRagdollActive` incluye `BlendOut*`/`Stand`. Elegir uno y documentarlo.

### 8.2 Smoke visual mínimo

| Nivel | Prueba | Pass visual | Señal barata |
|---|---|---|---|
| 1 | Matar zombi a 5 m, en cámara | Cae, no queda en T-pose/idle; no flota; desaparece a los ~10 s; no bloquea al jugador | `p5_ragdoll_on`, `p5_ragdoll_dead`, `Zom` |
| 1 | Matar zombi a 50-70 m, fuera de cámara, girar | No aparece un zombi de pie congelado; si se eligió ocultar, no hay pop raro | `p5_ragdoll_skipped`, `p5_ragdoll_frozen` |
| 1 | Knockdown con arma de aturdimiento | El zombi cae y se levanta; no queda rígido | `p5_cull_always` (tras levantarse) |
| 2 | Remoto off-camera, volver a cámara | Se mueve/ataca; no T-pose ni salto grande; muerte sigue funcionando | `p5_update_skipped`, `p5_late_skipped=0` |
| 2 | Knockdown de remoto | Se levanta; tras levantarse, `cullingMode` vuelve a `CullUpdateTransforms` | `p5_cull_update` |
| 3 | Ojo/pelo a 20-30 m; acercarse | Ojos presentes al acercarse; pelo normal; sin materiales rosa | `p5_eye_off` |
| 3 | Look-at/crouch local off-camera; volver | La cabeza mira al jugador; no hay salto grande | `p5_late_skipped` |
| Todos | Host/SP: matar, atacar, caminar | Comportamiento vanilla; ragdoll local intacto | `p5_local`, `p5_ragdoll_on` |
| Todos | Dedicado | Sin líneas P5, sin cambios de comportamiento | `p5_level=0` o sin logs |

---

## 9. Hechos vs incógnitas

### 9.1 Hechos verificados [C]

- El prefab `ZArlene` tiene 7 SMR, `LODGroup` de 4 niveles, Animator en `CullUpdateTransforms`, `applyRootMotion=true`, `keepAnimatorStateOnDisable=false`.
- `ResetAnimations` pone `AlwaysAnimate`; solo se llama tras knockdown; no al spawn. `AlwaysAnimate` persiste.
- `AvatarZombieController.Update` hace 10 llamadas nativas; `LateUpdate` 5. `LateUpdate` no mira `isVisible`.
- `isVisible` es fade por distancia 90/120 m; en cliente todos los zombis están a ≤80 m y acaban visibles.
- `EModelBase.OnDeath` en cliente no inicia animación de muerte para un remoto spawneado; el ragdoll del servidor es la caída.
- `StartRagdoll` deshabilita el Animator, pasa colliders a `Ragdoll`, pausa el collider principal y desactiva `PhysicsTransform`.
- `SetRagdollDead` limita velocidades; `FrameUpdateRagdoll` corre por frame y en `Dead` cambia a `RagdollDead`.
- `DisableRagdoll` de knockdown llama `ResetAnimations` y deja `AlwaysAnimate`.
- `SetVisible` enciende/apaga todos los renderers; `SetFade` clona materiales al aparecer.
- El ojo es el único SMR fuera del `LODGroup`; el pelo está en LOD0/1 y se apaga en LOD2.
- No hay pooling de zombis; `Instantiate`/`Destroy`; assets por referencia.
- `GameManager.IsDedicatedServer` y `ConnectionManager.IsServer` distinguen dedicado/host/cliente; `isEntityRemote` es `!IsServer`.
- `World.SetEntitiesVisibleNearToLocalPlayer` corre a 20 Hz y usa distancia a cámara, no frustum.
- `CanEntityBeSeen` es IA (raycast), no visibilidad de renderer.
- No hay `CullCompletely` en el código gestionado.

### 9.2 Incógnitas que exigen runtime [H]/[M]

- ¿`Renderer.isVisible` es un proxy aceptable de “zombi en cámara” o hay que usar frustum? Coste y falsos positivos.
- ¿`OnAnimatorMove` se invoca con `CullUpdateTransforms` cuando el renderer no es visible? Si sí, el root motion sigue acumulándose; en remoto normal se descarta, pero en muerto/aturdido/golpe podría usarse.
- ¿Saltar `AvatarZombieController.Update` off-camera produce un salto de pose visible al volver? ¿Cuánto dura?
- ¿Saltar `StartRagdoll` deja colliders de hueso activos/bloqueando? ¿El cadáver queda en pose previa?
- ¿Congelar con `SetColliderMode(Disabled)` + `FrameUpdateRagdoll` skip mantiene la pose sin jitter ni flotación?
- ¿Cuántos ragdolls concurrentes hay en una BM de 30? ¿Cuál es el pico real de PhysX?
- ¿El ahorro de `CullUpdateTransforms` vs `AlwaysAnimate` es medible, o el coste está en las llamadas nativas?
- ¿Los 26 mods reemplazan `ResetAnimations`, `StartRagdoll` o los SMR? ¿Orden de parches?
- ¿El fade-out a 90 m ocurre alguna vez en cliente, o el servidor retira a 80 m antes?
- ¿La política de ojo a distancia se nota visualmente? ¿A qué distancia?
- ¿El coste de `EModelBase.LateUpdate` (look-at/crouch) es medible frente a las 10 llamadas del Animator?

---

## 10. Preguntas para el ticket 06 (grilling)

1. **Nivel 1:** ¿se acepta saltar el ragdoll solo fuera de cámara, sustituirlo por animación de muerte, o capar/congelar N? ¿Qué debe verse cuando un cadáver off-camera entra en cámara antes de los 10 s?
2. **Nivel 1:** ¿el cap cuenta solo cadáveres (`entity.IsDead()`) o también knockdowns? Congelar un knockdown vivo sería un bug de gameplay.
3. **Nivel 2:** ¿qué señal de visibilidad se usa: `Renderer.isVisible` (barato, un frame tarde, sombras), frustum conservador, o distancia? ¿Qué se hace si no se puede determinar? (propuesta: tratar como visible y no saltar).
4. **Nivel 2:** ¿se salta solo `AvatarZombieController.Update` o también `EModelBase.LateUpdate` para remotos? La segunda ahorra look-at/crouch pero debe excluir ragdoll/levantada.
5. **Nivel 3:** ¿“cosmético local” es el ojo SMR (1 draw call, payoff mínimo), el look-at/crouch local (coste real), o se elimina el nivel 3 por falta de payoff? El pelo no es palanca.
6. **Host/SP:** ¿se conserva el ragdoll local y solo se aplica nivel 3 cosmético? ¿Se prohíbe tocar `AvatarZombieController.Update` en local?
7. **Restauración:** ¿se acepta que el nivel se lea al arrancar y que un cambio exija reinicio? ¿Se permite un toggle de diagnóstico que solo afecte a nuevas entidades?
8. **Contadores/aceptación:** ¿qué artefacto visual invalida un nivel? ¿Cuántas runs y qué umbral de 1% low/PhysX? ¿`p5_ragdoll_skipped` debe ser 0 en cámara?
9. **Mods:** ¿un mod que reemplace `ResetAnimations`/`StartRagdoll` bloquea la release o solo se documenta?
10. **Dedicado:** ¿se instalan los parches con guard o no se instalan? ¿Se exige `p5_level=0` y cero líneas P5 en dedicado?

---

## 11. Referencias

### 11.1 Código (archivo único)

- `EModelBase`: clase 161384; `Init` 161741; `InitCommon` 161777; `InitRigidBodies` 161793; `PostInit` 161870; `OnUnload` 161884; `OnDestroy` 161889; `CrouchUpdate` 161984; `LookAtUpdate` 162022; `Update` 162086; `LateUpdate` 162096; `OnDeath` 162204; `DoRagdoll` 162260 y 162344; `StartRagdoll` 162418; `SetRagdollDead` 162494; `DisableRagdoll` 162508; `FrameUpdateRagdoll` 162769; `SetRagdollOff` 162888; `SwitchModelAndView` 162992; `SetAlive` 163169; `SetDead` 163188; `SetVisible` 163205; `SetFade` 163227; `createModel` 163267; `createAvatarController` 163416; `Detach` 163431; `CheckAnimFreeze` 163457; `UpdateHeadState` 163475; `JiggleInit` 162954; `JiggleOn` 162967.
- Campos `EModelBase`: `ragdollState` 161618; `ragdollTime` 161622; `ragdollDuration` 161626; `ragdollAnimator` 161630; `ragdollIsBlending` 161638; `ragdollIsPlayer` 161646; `ragdollIsAnimal` 161650; `ragdollPoses` 161658; `ragdollZeroBones` 161678; `IsRagdollActive` 161698; `IsRagdollMovement` 161707; `IsRagdollOn` 161719; `IsRagdollDead` 161731; `visible` 161735.
- `AvatarController`: clase 16938; `entity` 17411; `anim` 17415; `hitLayerIndex` 17465; `hitWeight` 17469; `NotifyAnimatorMove` 17701; `ResetAnimations` 17718; `Update` 18179; `SwitchModelAndView` 18693.
- `AvatarHumanController`: clase 18783; `bipedT` 18807; `isVisibleInit` 18831; `isVisible` 18835; `SwitchModelAndView` 18865; `SetVisible` 18889.
- `AvatarZombieController`: clase 20729; `isInDeathAnim` 20801; `didDeathTransition` 20805; `Update` 20923; `LateUpdate` 20986; `UpdateLayerStateInfo` 21035; `SetLayerWeights` 21047; `ResetAnimations` 21054; `StartDeathAnimation` 21335.
- `AvatarRootMotion`: clase 20150; `OnAnimatorMove` 20167.
- `BodyAnimator`: clase 22485; `defaultCullingMode` 22525; `RagdollActive` 22580; setter 22587; `initBodyAnimator` 22609-22620.
- `Entity`: clase 107699; `RootMotion` 107743; `HasDeathAnim` 107745; `PhysicsTransform` 107751; `isEntityRemote` 107893; `emodel` 108006; `Awake` 108423; `Update` 108479; `updateTransform` 108524; `PhysicsPause` 108922; `SetDead` 109765; `OnUpdateEntity` 110063; `OnEntityUnload` 110101.
- `EntityAlive`: clase 122307; `timeStayAfterDeath` 123316; `accumulatedRootMotion` 123356; `renderFadeMax` 123512; `renderFade` 123516; `renderFadeTarget` 123520; `Init` 124375; `InitPostCommon` 124390; `PostInit` 124423; `VisiblityCheck` 124831; `SetDead` 125295; `Update` 126111; `LateUpdate` 126160; `OnDeathUpdate` 126165; `NotifyRootMotion` 126183; `MoveEntityHeaded` 126288; `CanEntityBeSeen` 126579; `IsDead` 127032; `DoRagdoll` 127657; `OnEntityUnload` 128964.
- `EntityPlayerLocal`: `cameraTransform` 144137; `playerCamera` 144139; `Awake` 145126.
- `EntityFlags`: 130953; `AIHearing` 130963.
- `World`: `Entities` 340590; `EntityAlives` 340594; `GetPrimaryPlayer` 341339; `SetEntitiesVisibleNearToLocalPlayer` 342949; `TickEntities` 342968; `TickEntity` 343036; `EntityActivityUpdate` 343112; `IsRemote` 343840.
- `GameManager`: `IsDedicatedServer` 520049; `gmUpdate` 520904; `UpdateTick` 521185; visibilidad 521205.
- `ConnectionManager`: `IsServer` 221891; `IsClient` 221893.
- `NetPackageEntityRagdoll`: clase 230820; `Setup` 230858; `read` 230878; `ProcessPackage` 230930.
- `EntityFactory`: `Start` 138021; `CompleteEntity` 138072; `Instantiate` 138095.
- `EModelInstanceAssets`: `Release` 107629.
- `PhysicsBodyInstance.SetColliderMode`: 252409; `PhysicsBodyColliderBase.enableRigidBody`: 252512; `PhysicsBodyCapsuleCollider.ColliderMode`: 252666.
- `AIDirectorBloodMoonParty`: `timeStayAfterDeath /= 3` 113454; `min(maxAlive, enemyActiveMax)` 113337.
- `GameTimer`: `ticksPerSecond` 579276; `new GameTimer(20f)` 579293.

### 11.2 IL

- `EModelBase.Update` IL 556119; `LateUpdate` 556142; `StartRagdoll` 557070; `SetRagdollDead` 557265; `DisableRagdoll` 557313; `FrameUpdateRagdoll` 558174; `SetVisible` 559631; `SetFade` 559688.
- `AvatarController.ResetAnimations` IL 60086; `AvatarHumanController.SetVisible` IL 63524; `AvatarZombieController.Update` IL 70076; `LateUpdate` IL 70316; `UpdateLayerStateInfo` IL 70508; `SetLayerWeights` IL 70550; `ResetAnimations` IL 70609.

### 11.3 Assets

- `Data/Addressables/Standalone/zombies_assets_entities/zombies/arlene.bundle`: `ZArlene`, `ZArleneFeral`, `ZArleneRadiated`; 7 SMR; `LODGroup` 0,60/0,30/0,10/0,0187; Animator `cullingMode=1`, `applyRootMotion=true`, `keepAnimatorStateOnDisable=false`; `updateWhenOffscreen=false`; LOD0 `Bone4`, resto `Auto`.
- `Data/Addressables/Standalone/zombies_assets_entities/zombies/common.bundle`: `ZController` (4 capas, 251 clips, `m_MultiThreadedStateMachine=true`).
- `Data/Config/entityclasses.xml`: `zombieTemplateMale` 529-556; `RootMotion` 541; `CrouchType` 549; `HasDeathAnim` 552; `LookAtAngle` 698; `TimeStayAfterDeath` 709.

### 11.4 Documentación

- `docs/investigacion-tecnica.md` §13.9.
- `.scratch/bloodmoon-perf/research/07-p5-coste-visual.md`.
- `docs/protocolo-medicion.md` §5.2 (contadores P5), §8.2 (gate P5).
- Unity 2022.3: `AnimatorCullingMode` <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/AnimatorCullingMode.html>
- Unity 2022.3: `Renderer.isVisible` <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Renderer-isVisible.html>
- Unity 2022.3: `GeometryUtility.TestPlanesAABB` <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/GeometryUtility.TestPlanesAABB.html>
- Unity 2022.3: `SkinnedMeshRenderer.updateWhenOffscreen` <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/SkinnedMeshRenderer-updateWhenOffscreen.html>
- Unity 2022.3: `Animator.keepAnimatorStateOnDisable` <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Animator-keepAnimatorStateOnDisable.html>
- Unity 2022.3: `LODGroup` <https://docs.unity3d.com/2022.3/Documentation/ScriptReference/LODGroup.html>
