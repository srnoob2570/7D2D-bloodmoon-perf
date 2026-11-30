# Research: superficie visual de P5

Type: research
Status: resolved
Blocked by: —

## Question

¿Qué métodos, campos y estados de la pila visual de zombis en V3.4.0 b10 son seguros de tocar para implementar P5 por niveles 0-3, y cómo se restaura cada uno?

Usar `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` y el IL de respaldo. Citar tipo, método y línea. No diseñar la solución; documentar hechos y puntos de parche candidatos.

Cubrir:

- `EModelBase`: `SetVisible`, `DoRagdoll`, `StartRagdoll`, `DisableRagdoll`, `FrameUpdateRagdoll`, `SetRagdollDead`, LOD, `skinQuality`, SMR cosméticos (pelo, ojos, etc.), `SetFade`, lifecycle y pooling.
- `AvatarController`: `ResetAnimations`, `SetLayerWeights`, `UpdateLayerStateInfo`, `CullUpdateTransforms`, `AlwaysAnimate`, estado de capas y cómo restaurarlo.
- `AvatarZombieController`: `Update`, `LateUpdate`, `ResetAnimations`, ragdoll, knockdown.
- `EntityAlive`: `DoRagdoll`, `PostInit`, `VisiblityCheck`, `CanEntityBeSeen`, `IsDead`, `emodel`.
- `World.SetEntitiesVisibleNearToLocalPlayer` y el tick de entidades; distancia al jugador local; detección de remoto vs local y de host/SP (`GameManager.IsDedicatedServer`, `ConnectionManager`, `EntityPlayerLocal`).
- Mapear niveles 1-3 a puntos de parche y restauración: ragdoll, animación remota, cosméticos locales; qué se puede apagar sin tocar LOD/SMR de malla, CopyChunks ni GC.
- Riesgos: root motion, knockdown, muerte, ragdoll, animaciones de ataque, pooling, cambio de distancia, cambio de nivel en caliente (no hay hot reload; reinicio).
- Contadores baratos y qué se puede verificar visualmente en smoke.

## Deliverable

`research/02-superficie-visual.md`: tabla de métodos/campos, puntos de parche candidatos por nivel, rutas de restauración, riesgos y hechos vs incógnitas. Sin código de producción.

## Answer

Resuelto el 30-nov-2026. Entregable: [research/02-superficie-visual.md](../research/02-superficie-visual.md). Hechos verificados sobre b10:

- `CullUpdateTransforms` y `AlwaysAnimate` son valores de `AnimatorCullingMode`, no métodos. El prefab `ZArlene` arranca en `CullUpdateTransforms`; `ResetAnimations` lo pasa a `AlwaysAnimate` tras un knockdown y no se llama al spawn.
- `AvatarZombieController.Update` ya tiene un early return para remotos "invisibles", pero `isVisible` es el fade por distancia de 90/120 m. En cliente todos los zombis están a ≤80 m, así que acaba siendo `true`: no ahorra nada sin una señal de cámara propia.
- `AvatarZombieController.LateUpdate` no comprueba visibilidad, hace 5 llamadas nativas/frame y sostiene `baseStateInfo`, muerte y levantada; no se puede saltar.
- Nivel 1: en cliente, `EModelBase.OnDeath` no inicia animación de muerte para un remoto ya spawneado; el ragdoll de `NetPackageEntityRagdoll` es la única caída visible. Saltar `StartRagdoll` deja el cadáver en su pose previa. Políticas posibles: saltar solo fuera de cámara, sustituir por `StartDeathAnimation` (evitando el bucle), o capar/congelar N ragdolls. El ticket 06 debe elegir; no hay pooling y no se debe retener `Entity`/`EModelBase` tras el unload.
- Nivel 2 seguro: prefix de `AvatarZombieController.Update` para remotos fuera de cámara; mantener `LateUpdate`; postfix de `ResetAnimations` para reafirmar `CullUpdateTransforms`; nunca `CullCompletely`.
- Nivel 3: el ojo (`FeralEye`) es el único SMR fuera del `LODGroup` (1 draw call, 67-148 vértices); el pelo ya lo apaga LOD2 (~16,1 m), así que apagarlo por distancia es un no-op. La palanca local real es `EModelBase.LateUpdate` (look-at/crouch), no la malla. Cuerpo LOD/SMR, `CopyChunksToUnity`/Dynamic Mesh y GC quedan fuera.
- Host/SP: los zombis son locales (`isEntityRemote == false`); el nivel 2 es inerte y el nivel 1 debe conservar el ragdoll local. El dedicado queda inerte.
- Incógnitas que exigen runtime: `Renderer.isVisible` como proxy de cámara, `OnAnimatorMove` con el Animator culled, colliders de hueso al saltar el ragdoll, estabilidad de la congelación, pico de PhysX con 30 ragdolls y conflictos con los 26 mods. El detalle, líneas y tabla de smoke están en el entregable.
