# Mapa: rendimiento de la Luna de Sangre en 7D2D

## Destination

Una release única del mod (cliente + servidor dedicado) que elimine los tirones de la Luna de Sangre en la partida de 8 jugadores, cubriendo P0-P7: primero la cola de instanciación y la carga de assets, después las optimizaciones de cliente, y al final assets y mapa/prefab. El mapa termina con las decisiones cerradas, los criterios de aceptación y el plan de release; no con código.

## Notes

- **Dominio:** 7 Days to Die V3.4.0 (b10), Unity 2022.3.62f2, Mono, servidor dedicado, 8 jugadores, EAC desactivado.
- **Evidencia:** `docs/investigacion-tecnica.md` §13; log `output_log_client__2026-11-29__21-23-00.txt`.
- **Modo:** planificación. Este mapa decide; no implementa.
- **Distribución:** cliente + servidor. P0-P3 se instalan en el dedicado; P5 en los clientes.
- **Release:** una sola con P0-P5. P6/P7 quedan bloqueados hasta cerrar la release base.
- **Compatibilidad:** mejor esfuerzo, con matriz de pruebas contra los 26 mods; los conflictos se documentan.
- **Verificación:** BM de 8 jugadores y CPU limitada (`taskset`/`cpupower`), capturas `pp` y contadores de sync loads, `Zom`, `Ent`, `inst` y cola.
- **Regla:** un ticket por sesión, salvo research; reclamar antes de trabajar.
- **Skills:** `grilling`, `domain-modeling`, `research`, `prototype`.

## Decisions so far

<!-- Una línea por ticket cerrado; el detalle vive en su ticket. -->

## Not yet specified

- **P6 (assets):** qué mallas, texturas o huesos exactos; pipeline de bundles con Unity 2022.3.62f2; compatibilidad de shaders; presupuesto de memoria.
- **P7 (mapa/prefab):** qué significa en este proyecto (mundo, base o prefab de prueba) y qué problema resuelve.
- **Matriz de compatibilidad:** no hay todavía lista de conflictos con los 26 mods.
- **Banco de pruebas:** acceso al servidor de 8 jugadores, save de prueba y automatización de capturas.
- **Retención de instancias:** `inst` quedó en ~1.298 con 12 entidades tras la BM; puede ser un leak separado de la cola.

## Out of scope

- Single-player como objetivo principal.
- Consolas y cualquier bypass de EAC; el servidor propio ya tiene EAC desactivado.
- Rediseño de la IA o del gameplay; solo rendimiento y estabilidad.
- Reducir la cantidad de zombis por defecto; P4 solo puede ser opt-in y con guardrails.
