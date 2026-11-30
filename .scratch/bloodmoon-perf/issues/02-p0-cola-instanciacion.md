# Diseñar la corrección P0 de la cola de instanciación

Type: grilling
Status: in-progress
Assignee: srnoob
Blocked by: —

## Question

¿Cómo debe cambiar `EntityAsyncManager` para que un handle lento en la cabeza no bloquee los demás, sin romper el orden de creación, los IDs de entidad, la red ni el fallback de `EnsureEntity`?

Puntos a decidir:

- **Alcance:** la cola FIFO es del cliente; el dedicado usa `EntityFactory.CreateEntity` síncrono y no pasa por `EntityAsyncManager` en los spawns de BM. Decidir si P0 se limita al cliente o si incluye un equivalente para el tick del servidor.
- Procesar todos los handles listos con una cola auxiliar, una cola separada por tipo o una rotación de la cola, en lugar de mirar solo la cabeza.
- Mantener o no el orden FIFO; qué garantías necesitan los IDs, `requestIdMap` y `netEntityPackageQueue`.
- Qué hacer con `EnsureEntity` → `WaitForComplete` → `Resources.Load` síncrono: eliminarlo, limitarlo o dejarlo como último recurso.
- Presupuesto por frame: ¿todos los listos, un máximo por frame o un tiempo máximo?
- Invariantes y criterios de aceptación medibles (sync loads, `Zom`, cola, 1% low).

Entregar: decisión, seudocódigo, invariantes, riesgos y criterios de aceptación. No implementar.
