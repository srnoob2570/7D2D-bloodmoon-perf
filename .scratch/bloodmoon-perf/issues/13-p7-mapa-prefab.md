# Definir el alcance de P7 (mapa/prefab)

Type: grilling
Status: resolved
Blocked by: 11 (fuera del mapa)

## Question

¿Qué significa "mapa/prefab" en este proyecto y qué problema resuelve?

Puntos a decidir:

- Si es un mundo nuevo, una base/prefab de prueba, una arena de BM o un mapa de rendimiento.
- Para qué se usa: reproducir la BM, aislar el cuello, probar el mod o entregar contenido.
- Cómo se integra con el mod y con la release; si es requisito o solo herramienta de prueba.
- Qué necesita de TFP/WorldEditor y qué se puede hacer con prefabs existentes.
- Criterio para descartarlo si no ayuda a la optimización.

Entregar: definición, propósito, alcance, integración y criterios de aceptación. No implementar.

## Comments

**2026-11-30 — Cerrado fuera de alcance.** P7 no aparece en `docs/investigacion-tecnica.md` ni en `docs/protocolo-medicion.md`: solo existía en el mapa, sin problema de rendimiento asociado. El protocolo ya define un banco reproducible (dedicado + 1 cliente, `BloodMoonEnemyCount = 30`, escalones 12/24/30) y un gate de BM real de 7-8 jugadores. Un mapa o prefab propio no sustituye ese gate, añade trabajo de contenido y no desbloquea ninguna decisión pendiente.

## Answer

**Fuera de alcance de este mapa.** P7 se cierra: no se define ni se construye mapa/prefab. El banco del protocolo cubre la reproducción; si la BM real de 7-8 jugadores deja de ser accesible, un banco propio vuelve como esfuerzo nuevo. No se implementa.
