# Grilling: contrato visual P5

Type: grilling
Status: open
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
