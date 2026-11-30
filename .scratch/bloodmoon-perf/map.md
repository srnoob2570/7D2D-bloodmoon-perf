# Mapa: rendimiento de la Luna de Sangre en 7D2D

## Destination

Una release única del mod (efecto solo cliente; paquete inerte en dedicado) que elimine los tirones de la Luna de Sangre en la partida de 8 jugadores, cubriendo P0, P3-P5 y, tras la release base, P6 (condicionado a la sonda LOD3). P1 y P7 quedan fuera del mapa. El mapa termina con las decisiones cerradas, los criterios de aceptación y el plan de release; no con código.

## Notes

- **Dominio:** 7 Days to Die V3.4.0 (b10), Unity 2022.3.62f2, Mono, servidor dedicado, 8 jugadores, EAC desactivado.
- **Evidencia:** `docs/investigacion-tecnica.md` §13; log `output_log_client__2026-11-29__21-23-00.txt`.
- **Modo:** planificación. Este mapa decide; no implementa.
- **Distribución:** solo cliente; el paquete es inerte en dedicado. P0 es del cliente (cola FIFO). P1-P3 se plantearon para el dedicado (carga síncrona, colas y límites de spawn), pero el síntoma que se persigue es el FPS del cliente y un dedicado no tiene FPS: **P1 queda aparcado hasta medir P0** y fuera de este mapa; P2 se disolvió en P3, que absorbe prioridad y anti-starvation; **P3 se decidió en cliente** (presupuesto de finalización), no en el dedicado. P4 es una capa opt-in de cliente (round-robin por categoría) que solo reordena el trabajo de finalización; no reduce spawns, IA ni cantidad. P5 en cliente y host/SP, con la parte agresiva solo en remotos. **09:** un solo DLL (`BloodMoonPerf`) con detección de rol; el dedicado no parchea nada y el servidor no es requisito de instalación.
- **Release:** una sola con P0-P5 (P2 disuelto en P3). P6 queda desbloqueado tras el plan de release (11) y no entra en 1.0.0; P7 se cerró fuera de alcance.
- **Compatibilidad:** mejor esfuerzo, con matriz de pruebas contra los 26 mods; los conflictos se documentan.
- **Verificación:** BM de 8 jugadores con CPU real y banco con CPU limitada (`taskset`); capturas `pp` y contadores de sync loads, `Zom`, `Ent`, `inst` y cola.
- **Regla:** un ticket por sesión, salvo research; reclamar antes de trabajar.
- **Skills:** `grilling`, `domain-modeling`, `research`, `prototype`.

## Decisions so far

- **01 (research):** en dedicado no hay pipeline async: `LoadManager` fuerza `LoadSync` y los spawns de BM/loot/ítems usan `EntityFactory.CreateEntity` síncrono. La cola FIFO es del cliente. La malla de zombi pesa 508 MiB en 22 bundles; loot, 576 MiB; precargar no elimina el coste de `Instantiate`/`Init`. Detalle en `issues/01-carga-assets-dedicado.md` y `research/01-carga-assets-dedicado.md`.
- **07 (research):** con 8 jugadores juntos el cupo es 30 zombis por cliente, no 96; el prefab usa `CullUpdateTransforms` y solo pasa a `AlwaysAnimate` tras un knockdown. Coste sostenido: Animator + 6 callbacks por zombi/frame; picos: ragdolls (~10 s) y `CopyChunksToUnity`. P5 se mide después de P0-P3. Detalle en `issues/07-p5-coste-visual.md` y `research/07-p5-coste-visual.md`.
- **02 (grilling):** P0 es solo cliente. `Update` drena y rota todos los handles listos (FIFO global relajado); `EnsureEntity` no espera; **P3 lo refina: tampoco completa, solo `Update` completa con presupuesto**. Cero cargas síncronas forzadas desde `GetEntity`; ids y paquetes por entidad intactos. Detalle en `issues/02-p0-cola-instanciacion.md`.
- **04 (grilling):** P2 no existe como decisión propia: sin tope por frame, separar o priorizar la cola no cambia el throughput, y el dedicado no tiene cola. Se disuelve en P3, que absorbe prioridad y anti-starvation. Detalle en `issues/04-p2-politica-colas.md`.
- **Diseñar los límites de creaciones pendientes P3 (grilling):** P3 es un presupuesto de finalización de 2 ms por frame, solo cliente, FIFO sobre handles listos y sin tope de pendientes. Se apaga por defecto hasta medir P0; el dedicado queda inerte y sin contadores (actualizado por 09). `EnsureEntity` deja de completar: todo pasa por `Update`. P4 queda como capa opt-in de fairness por categoría. Detalle en `issues/05-p3-limites-pendientes.md`.
- **Diseñar el gobernador P4 y sus límites (grilling):** P4 es opt-in, solo cliente, y reparte el presupuesto de P3 entre cinco categorías funcionales (zombi, loot, falling block, ítem, other/unknown) con round-robin estático y un completion por turno; no toca spawns, IA ni cantidad. Exige P3 y se apaga por defecto; sin mejora de FPS se entrega apagado y sin claim. Detalle en `issues/06-p4-gobernador.md`.
- **Seleccionar el paquete visual P5 (grilling):** P5 es opt-in por niveles 0-3 (ragdoll → animación remota → cosmético local), apagado por defecto. Agresivo solo en remotos; host/SP recibe ragdoll y cosmético, nunca el Animator local. LOD/SMR, CopyChunks y GC quedan fuera; barra de 10% en 1% low o 25% menos picos. Detalle en `issues/08-p5-paquete-visual.md`.
- **Definir arquitectura cliente/servidor y empaquetado (grilling):** release de efecto solo cliente; un DLL (`BloodMoonPerf`) con detección de rol, dos familias fail-closed (`Queue` para P0/P3/P4, `Visual` para P5), config XML local sin sync y degradación por target ante updates del juego. El dedicado queda vanilla en pruebas; P1 fuera. Detalle en `issues/09-arquitectura-cliente-servidor.md`.
- **Definir criterios de aceptación y protocolo de medición (grilling):** dos niveles (banco con CPU limitada como filtro; BM real de 7-8 jugadores como gate de release); 1% low ≥30 FPS, 0,1% low ≥15 FPS y frame máximo ≤100 ms; 3 pasadas por brazo con save restaurado; 26 mods para rendimiento y vanilla solo para compatibilidad; control de capa = mismo DLL con la capa off; `inst` acotado en BM y retención post-BM observar-only. Protocolo en `docs/protocolo-medicion.md`; detalle en `issues/10-criterios-medicion.md`.
- **[Definir el plan de release única P0-P5](issues/11-plan-release.md) (11, grilling):** release 1.0.0 = un zip y un DLL con P0-P5; defaults publicados = ganadores medidos (P0 on, P3 si pasa, P4 off, P5 nivel más alto); capa fallida apagada sin claim; gate de BM real obligatorio; rollback por config/carpeta con saves intactos; docs README + release-1.0 + CHANGELOG.
- **[Definir el alcance de P6 (assets)](issues/12-p6-assets.md) (12, grilling):** P6 es condicional y empieza por una sonda runtime que sustituye el LOD2 por el LOD3 en todos los `LODGroup` de zombi (22 bundles de la BM, no solo Arlene). Si pasa rendimiento y visual a 16 m, se entrega el swap sin assets; si falla visual y hay permiso de TFP, bundle decimado ≤2.000 tris; si falla rendimiento, P6 se cierra. La memoria es restricción, no objetivo; barra P5 + pin a V3.4.0 b10.

## Not yet specified

_Nada pendiente de especificar: no quedan tickets abiertos._

## Out of scope

- Single-player como objetivo principal.
- Consolas y cualquier bypass de EAC; el servidor propio ya tiene EAC desactivado.
- Rediseño de la IA o del gameplay; solo rendimiento y estabilidad.
- Reducir la cantidad de zombis, la tasa de spawns, la distancia o la IA: P4 solo reordena; un freno de carga opt-in sería otro ticket.
- **P1 (precarga de assets):** aparcado hasta medir P0; el dedicado no tiene cola async y no mueve el FPS del cliente. Ticket [03](issues/03-p1-precarga.md) cerrado; vuelve como esfuerzo nuevo si la medición lo justifica.
- **P7 (mapa/prefab):** no resuelve ningún problema de rendimiento; el banco del protocolo ya cubre la reproducción y el gate exige BM real de 7-8 jugadores. Ticket [13](issues/13-p7-mapa-prefab.md) cerrado; vuelve como esfuerzo nuevo si la BM real deja de ser accesible.
- **Ejecutar la campaña de medición y la matriz de 26 mods:** acceso al servidor de 8 jugadores, calendario, capturas, compatibilidad y análisis; es post-mapa. El protocolo y el plan de release quedan listos.
- **Investigar la retención de instancias:** `inst` quedó en ~1.298 con 12 entidades tras la BM; observar-only en 1.0.0, vuelve como esfuerzo nuevo si la BM muestra crecimiento.
