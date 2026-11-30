# Seleccionar el paquete visual P5

Type: grilling
Status: claimed
Blocked by: —

## Question

Con los hechos de «Medir el coste visual de P5», decidir qué optimizaciones visuales entran en la release y en qué orden.

Puntos a decidir:

- Culling de Animator vs root motion; qué zombis y a qué distancia.
- Umbrales de LOD y SMR cosméticos; qué se desactiva y cuándo.
- Límite de ragdolls o desactivación a distancia.
- Ajustes de Dynamic Mesh o de `CopyChunksToUnity`.
- Correcciones de allocaciones/GC.
- Tradeoffs visuales aceptables y criterios para descartar una optimización si no mejora el 1% low.

Entregar: paquete, orden, distancias, límites, riesgos y criterios de aceptación. No implementar.
