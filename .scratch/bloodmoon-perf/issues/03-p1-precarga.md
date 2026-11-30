# Diseñar la precarga P1 de assets

Type: grilling
Status: claimed
Blocked by: —

## Question

Con los hechos de «Verificar la carga de assets de entidades en servidor dedicado», decidir qué precargar, cuándo y con qué presupuesto.

Puntos a decidir:

- Qué assets entran: prefabs de zombis de Luna de Sangre, loot containers, falling blocks, ítems, modelos y materiales.
- Cuándo se precargan: inicio del servidor, inicio de la Luna de Sangre, primera petición o carga oportunista.
- Presupuesto de memoria y de tiempo; qué se hace si no cabe o falla.
- Cómo evitar duplicar lo que `EntityFactory` ya carga y cómo medir el acierto de la precarga.
- Interacción con P0: la precarga no debe reintroducir el bloqueo de la cola.

Entregar: lista de assets, momento, presupuesto, fallback y métricas. No implementar.
