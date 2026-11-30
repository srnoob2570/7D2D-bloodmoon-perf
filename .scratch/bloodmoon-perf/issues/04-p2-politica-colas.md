# Diseñar la política de colas P2

Type: grilling
Status: claimed
Blocked by: 02

## Question

¿La cola debe separarse por tipo (zombis, loot, falling blocks, ítems) o basta una cola única con prioridad?

Puntos a decidir:

- Prioridad entre zombis y entidades no vivas; qué puede esperar y qué no.
- Anti-starvation: cómo evitar que loot o falling blocks bloqueen zombis, y que los zombis bloqueen a los demás para siempre.
- Orden de los paquetes de red (`netEntityPackageQueue`) y de los IDs de entidad.
- Límites por frame y por tipo; interacción con P0 y P1.
- Qué se puede observar para saber si la política funciona.

Entregar: diseño de colas, prioridades, garantías, riesgos y métricas. No implementar.
