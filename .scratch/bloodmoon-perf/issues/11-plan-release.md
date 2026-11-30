# Definir el plan de release única P0-P5

Type: grilling
Status: open
Blocked by: 02, 03, 04, 05, 06, 08, 09, 10

## Question

Con P0-P5 decididos, ¿cómo se entrega una sola release sin convertirse en un paquete imposible de diagnosticar?

Puntos a decidir:

- Feature flags por optimización y orden de activación; qué se puede desactivar sin reinstalar.
- Rollback y compatibilidad con saves; qué pasa si el servidor y el cliente tienen versiones distintas.
- Estrategia de pruebas: primero P0, luego P1, luego el resto, aunque la release sea única.
- Documentación de configuración, límites conocidos y conflictos con mods.
- Criterio para no publicar si una optimización no supera su medición.
- Qué significa "release única" en la práctica: un solo paquete, no un solo interruptor.

Entregar: plan de release, flags, orden de activación, rollback y criterios de publicación. No implementar.
