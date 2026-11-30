# Medir el coste visual de P5

Type: research
Status: open
Blocked by: —

## Question

¿Qué coste tiene P5 en el cliente during la Luna de Sangre y qué optimizaciones tienen headroom real?

Investigar, con el código de V3.4, los assets y los datos disponibles:

- `Animator` forzado a `AlwaysAnimate`; coste de `AvatarZombieController.LateUpdate` y de los estados de animación.
- LODs: umbrales actuales, uso real de LOD2/LOD3 y coste de los SMR cosméticos (pelo, ojos).
- Ragdolls: joints, rigidbodies, picos al morir y coste de PhysX.
- Dynamic Mesh y `CopyChunksToUnity`: presupuesto de 2.500 µs/frame y correlación con daño a bloques.
- GC y allocaciones por frame en los bucles de entidades.
- Qué se puede medir en una BM de 8 jugadores con CPU limitada y qué se puede medir solo con código/docs.

Entregar: hipótesis priorizadas, métodos de medida, riesgos de root motion/gameplay y preguntas para P5. No implementar.
