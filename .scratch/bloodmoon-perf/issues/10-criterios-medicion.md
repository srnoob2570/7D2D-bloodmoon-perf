# Definir criterios de aceptación y protocolo de medición

Type: grilling
Status: resolved
Blocked by: —

## Question

¿Qué métricas y escenarios definen que la release funciona?

Puntos a decidir:

- Baseline: misma BM, mismo save, mismos 8 jugadores, mismos ajustes y misma duración.
- Métricas: FPS medio, 1% low, 0,1% low, picos, frame time, sync loads, `Zom`, `Ent`, `inst`, tamaño de cola y tiempo de BM.
- Cómo contar `force spawning pending entity` y `loaded again sync` sin depender de que el log los emita siempre.
- Emulación de CPU débil con `taskset`/`cpupower`; qué se compara y qué no.
- Matriz de mods: vanilla, los 26 mods, subconjuntos por sospecha.
- Umbral de éxito y de fracaso; qué se hace si no hay mejora.

Entregar: protocolo reproducible, tabla de métricas, criterios de éxito/fracaso y riesgos de falsos positivos. No implementar.

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **Dos niveles.** El banco (dedicado vanilla + 1 cliente, save del día 120, `BloodMoonEnemyCount=30`, tormenta forzada, 10 min, `taskset` 4C) filtra cada capa. La BM real de 7-8 jugadores decide la release. Si el banco no reproduce la firma (`Zom: 0` y FPS ≤15, o ≥300 sync loads), no es gate de P0 y P0 se juzga en la BM real.
- **Métrica primaria y umbral.** 1% low de la ventana BM (inicio a fin, sin los 2 primeros minutos) ≥30 FPS (≤33,3 ms); 0,1% low ≥15 FPS (≤66,7 ms); frame máximo ≤100 ms. Por capa: su contador se mueve en la dirección esperada y el 1% low no retrocede más del 5%. Se reportan además p99, picos, FPS medio, sync loads, `Zom`, `Ent`, `inst`, cola y duración.
- **Control e instrumentación.** Control de capa = mismo DLL con la capa off y las anteriores on; control de release = mismo DLL con todo off; vanilla solo para compatibilidad. Los contadores del mod son la fuente; `pp` mide frame time; el log es contraste y mínimo (Addressables no loguea).
- **Repeticiones y validez.** Tres pasadas por brazo, mediana, orden alternado y save restaurado. Una BM real vale con 7-8 jugadores, misma copia, mods congelados, ≥30 min y sin crash; el baseline debe reproducir la firma. Dispersión >20% del 1% low = más pasadas o no concluyente.
- **CPU.** `taskset -c 0-3` en el banco; CPU real en la BM; `cpupower` solo diagnóstico.
- **Mods.** 26 mods para rendimiento; vanilla para compatibilidad; subconjuntos solo por bisección ante sospecha. Lista y versiones congeladas en el Apéndice A del protocolo.
- **`inst`.** Acotado durante la BM (pico ≤ baseline +10%); la retención post-BM es observar-only hasta resolver la fuga.
- **Fracaso.** La capa que no pasa su gate se entrega apagada o se retira; la release se bloquea si P0 falla; si la BM real no alcanza el umbral, se reabre el mapa, no se rebaja el listón.

### Criterios de aceptación

- **Release:** 1% low ≥30 FPS, 0,1% low ≥15 FPS, frame máximo ≤100 ms, `Zom>0` y finalización de zombis ≥90% de la demanda, sync loads ≤10% del baseline, `inst` acotado, sin excepciones ni corrupción y sin reducción de spawns del servidor atribuible al mod.
- **P0:** mecanismo y corrección. **P3:** presupuesto de 2 ms, máximo un overshoot/frame y sin regresión. **P4:** reparto por categoría sin overhead. **P5:** +10% de 1% low o -25% de picos PhysX (proxy no-GC en `perf_spikes`) por nivel, FPS medio no -2% y sin artefactos.
- Protocolo completo, tablas y riesgos: [`docs/protocolo-medicion.md`](../../../docs/protocolo-medicion.md).

### Consecuencias

- El ticket 11 hereda el protocolo y decide flags finales, orden de activación, rollback y publicación; aquí no se implementa.
- P1, P6 y P7 quedan fuera de esta medición.
- La matriz de compatibilidad y el acceso/calendario de la BM real siguen siendo riesgos de ejecución, no decisiones abiertas.

### Límites con otros tickets

- **11 (release):** usará estos gates para decidir qué capas se encienden y cuándo se publica.
- **03/P1, P6/P7:** fuera de alcance; no se miden.
