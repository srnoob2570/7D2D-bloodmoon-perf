# Research: superficie visual de P5

Type: research
Status: open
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
