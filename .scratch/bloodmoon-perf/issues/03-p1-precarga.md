# Diseñar la precarga P1 de assets

Type: grilling
Status: resolved
Blocked by: — (medición post-P0; fuera del mapa)

## Question

Con los hechos de «Verificar la carga de assets de entidades en servidor dedicado», decidir qué precargar, cuándo y con qué presupuesto.

Puntos a decidir:

- Qué assets entran: prefabs de zombis de Luna de Sangre, loot containers, falling blocks, ítems, modelos y materiales.
- Cuándo se precargan: inicio del servidor, inicio de la Luna de Sangre, primera petición o carga oportunista.
- Presupuesto de memoria y de tiempo; qué se hace si no cabe o falla.
- Cómo evitar duplicar lo que `EntityFactory` ya carga y cómo medir el acierto de la precarga.
- Interacción con P0: la precarga no debe reintroducir el bloqueo de la cola.

Entregar: lista de assets, momento, presupuesto, fallback y métricas. No implementar.

## Comments

**2026-11-30 — Aparcado por alcance.** El usuario aclaró que las caídas de FPS son del cliente y que el dedicado no tiene FPS que caigan. P0 ya ataca la causa confirmada del cliente (711 cargas `Resources.Load` síncronas forzadas por `EnsureEntity`). La precarga en dedicado no mueve el FPS del cliente, y la precarga en cliente es especulativa hasta medir P0. El ticket se cerró como fuera de alcance el 2026-11-30 (ver Answer).

Decisiones tomadas en la sesión, válidas solo si se reabre con alcance cliente:

- Conjunto híbrido data-driven: unión de clases de las parties según `EntityGroups`/`GameStage`, `EntityClass` ya resuelto tras los mods, vultures y claves `#bundle?asset`; log observado como contraste y fallback vanilla.
- Assets: prefabs de Resources + mallas de zombis/animales + `lootcontainers.bundle`, en ese orden; modelos de ítem fuera.
- Margen: dos entradas de `gamestages.xml` por encima de la etapa actual.
- Momento: al cargar el mundo; refresco al saltar el admin a las 21:50; parar a las 22:00 y mantener lo cargado.
- Concurrencia: 4 cargas en paralelo.
- Memoria: sin tope planificado; válvula de seguridad que aborta, libera y registra si el sistema se queda sin memoria.
- Handles: retener hasta terminar la BM; liberar después y al descargar el mundo; recalentar al acercarse la siguiente BM.
- Métricas: tiempo de `CreateEntity`/`CompleteEntity` por clase (primer spawn vs siguientes, p95), cero cargas de bundles precargados en BM, RSS máximo, p99 del tick y cero entidades perdidas. Protocolo completo en el ticket 10.
- Invariantes: nunca `LoadManager.LoadAsset` en el tick, nunca tocar `EntityAsyncManager`, `Resources.Load` para prefabs y claves `@:` exactas para mallas.

## Answer

**Fuera de alcance de este mapa.** P1 queda aparcado hasta medir P0: el dedicado no tiene cola async y la precarga no mueve el FPS del cliente. Las decisiones de la sesión anterior quedan como referencia si se reabre como esfuerzo nuevo. No se implementa.
