# Diseñar el gobernador P4 y sus límites

Type: grilling
Status: claimed
Blocked by: 05

## Question

¿Existe un gobernador P4 y, si existe, qué puede reducir?

Puntos a decidir:

- Estático (configuración), dinámico por CPU/frame time o adaptativo por tiempo de cola.
- Qué puede tocar: tasa de spawns, distancia de spawn, número de zombis vivos, frecuencia de IA o nada.
- Default y guardrails: la reducción de cantidad no puede ser el comportamiento por defecto.
- Cómo evitar oscilaciones, histéresis y efectos raros al terminar la Luna de Sangre.
- Qué se mide para saber que el gobernador ayuda y no solo esconde el problema.

Entregar: decisión de existencia, algoritmo, límites, default y métricas. No implementar.
