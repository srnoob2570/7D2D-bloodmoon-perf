# Diseñar los límites de creaciones pendientes P3

Type: grilling
Status: claimed
Blocked by: 04

## Question

¿Cuál es el máximo de creaciones pendientes por tipo y qué se hace al alcanzarlo?

Puntos a decidir:

- Límite por tipo y límite global; valores iniciales y cómo se configuran.
- Prioridad y anti-starvation (absorbidas de P2): qué tipos se atienden primero cuando el presupuesto no alcanza para todos, y cómo evitar que unos bloqueen a otros.
- Al alcanzar el límite: encolar, diferir, descartar o pedir al director que reduzca spawns.
- Cómo evitar perder zombis, dejar loot sin crear o corromper el save.
- Qué señales disparan el límite (tiempo de cola, frame time, memoria, número de pendientes).
- Interacción con la Luna de Sangre y con P4.

Entregar: política, valores, fallback, riesgos y criterios de aceptación. No implementar.
