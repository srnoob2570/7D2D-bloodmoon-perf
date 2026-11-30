# Diseñar la política de colas P2

Type: grilling
Status: resolved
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

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

P2 no existe como decisión propia: se disuelve en P3. No hay colas separadas por tipo ni una prioridad de cola independiente.

- **Cliente:** `EntityAsyncManager.Update` (P0) completa todos los handles listos en la misma pasada. Sin tope por frame, el tipo no cambia cuánto se instancia; solo el orden dentro de la pasada. Cualquier prioridad solo tiene sentido cuando P3 introduce un presupuesto por frame.
- **Dedicado:** no hay cola. `EntityFactory.CreateEntity` es síncrono dentro del tick de la IA; el orden de creación no se gobierna con una cola, sino con el presupuesto o límite de P3 si alguna vez se aplica allí.
- **Red e IDs:** P0 conserva el orden por entidad de `netEntityPackageQueue` y los ids asignados antes de encolar. El orden global entre entidades no es una garantía necesaria; P2 no añade ninguna.

### Lo que pasa a P3

- Prioridad entre zombis y entidades no vivas.
- Anti-starvation: que loot o falling blocks no dejen sin presupuesto a los zombis, y viceversa.
- Límite por tipo y global, y qué se hace al alcanzarlo.
- Métricas para saber si la política funciona.

El ticket 05 (P3) absorbe estos puntos; su pregunta se actualiza en esta sesión.

### Invariantes que P2 no cambia

1. Cada handle se completa exactamente una vez.
2. Los paquetes de red de una entidad se procesan solo después de completarla y una sola vez.
3. Los ids se asignan antes de encolar; el orden de finalización no los altera.
4. `Update` corre en el hilo principal y no es reentrante.

### Riesgos

- **Burst dentro de un frame:** sin P3, P0 puede instanciar todos los handles listos de golpe. Es el riesgo que P2 no resolvía y que P3 debe acotar; si el burst no aparece en la medición post-P0, P3 puede reducirse a observabilidad.
- **Orden visual:** una entidad puede aparecer antes que otra enviada primero. No se encontró lógica que dependa del orden global; la verificación visual sigue en los criterios de P0.
- **Dedicado:** si la medición muestra que el tick de spawn del dedicado es un cuello real, su presupuesto es P3, no una cola P2.
