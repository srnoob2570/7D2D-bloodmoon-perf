# Grilling: contrato visual P5

Type: grilling
Status: resolved
Blocked by: 02

## Question

Cerrar el contrato de P5 por niveles 0-3 y sus condiciones de activación, restauración y aceptación.

Decisiones a tomar:

- Nivel 0 = off; nivel 1 = ragdoll; nivel 2 = animación remota; nivel 3 = cosmético local. Confirmar o corregir con la investigación.
- Puntos de parche exactos, condición (distancia, remoto/local, host/SP), restauración al apagar/cambiar nivel/morir/desaparecer.
- Ragdoll: qué se limita/desactiva; host/SP conserva ragdoll; remotos.
- Animación remota: qué se corta (Animator/callbacks), cómo se restaura; no tocar el Animator local.
- Cosmético: qué SMR se apagan, distancia, restauración; no LOD/CopyChunks/GC.
- Interacción con LOD/culling existente; riesgos de root motion, knockdown, muerte, pooling.
- Contadores y aceptación visual en smoke; fail-closed.
- Defaults: P5 off; release = nivel más alto que pase.

## Deliverable

Tabla de niveles + contrato de parches, invariantes y checks. Sin código. Al cerrar, `Status: resolved` y enlace al handoff cuando exista.

## Answer

Resuelto el 30-nov-2026. Contrato completo en [docs/handoff-implementacion-beta.md](../../../docs/handoff-implementacion-beta.md) §7.

- **Niveles:** 0 off; 1 ragdoll remoto muerto off-camera; 2 animación remota off-camera; 3 = 2 + `EModelBase.LateUpdate` local; 4 test de techo. No son acumulativos salvo 3 = 2 + local; 1 es independiente.
- **Parches:** Q8 `EModelBase.StartRagdoll` (prefijo con `__result=false`; devuelve `bool`), Q9 `AvatarZombieController.Update`, Q10 `ResetAnimations` (postfijo a `CullUpdateTransforms`), Q11 `EModelBase.LateUpdate`, Q12 `AvatarZombieController.LateUpdate` solo en nivel 4. `LateUpdate` de `AvatarZombieController` queda intacto en 1-3.
- **Cámara:** `World.GetPrimaryPlayer().playerCamera` + frustum con `Plane[6]` reutilizado + bounds conservador de 3 m de semieje; null o error → visible. No usar `Renderer.isVisible` como sustituto.
- **Restauración:** niveles 2/3 se reanudan al volver a cámara; nivel 1 no se restaura (el cadáver se va tras `timeStayAfterDeath`, ~10 s); nivel 4 exige reinicio.
- **Host/SP:** conserva ragdoll local; nivel 2 inerte; nivel 3 aplica a locales. Dedicado inerte. Cliente puro: remotos, niveles 1/2.
- **Nivel 4:** es el “ignorar animaciones” pedido como prueba; requiere `AllowTestMode=true`, nunca default, no se usa en la BM del grupo y se documenta como test.
- **Defaults/aceptación:** `Visual.Level=0`; release = nivel más alto que pase rendimiento (10% mejor 1% low o 25% menos picos) y visual; si falla visual, no se publica; sin LOD/SMR/`CopyChunks`/GC.
