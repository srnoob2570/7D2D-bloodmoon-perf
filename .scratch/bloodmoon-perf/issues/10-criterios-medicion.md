# Definir criterios de aceptación y protocolo de medición

Type: grilling
Status: claimed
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
