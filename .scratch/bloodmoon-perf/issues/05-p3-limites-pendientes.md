# Diseñar los límites de creaciones pendientes P3

Type: grilling
Status: resolved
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

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **P3 es un presupuesto de finalización por frame, no un tope de pendientes.** `Update` completa handles hasta agotar `BudgetMs`; lo que no entra se queda en la cola para el frame siguiente. No hay máximo por tipo ni global de pendientes.
- **Solo cliente.** El bucle y la cola son de `EntityAsyncManager`; el dedicado no tiene esa cola y sus spawns síncronos no están medidos. En el dedicado P3 solo expone contadores.
- **2 ms por frame, configurable.** Valor inicial, ajustable tras medir. `P3Enabled = false` por defecto: se enciende si la captura post-P0 muestra un burst de finalizaciones que amenace el frame time. Si no, P3 queda como observabilidad.
- **FIFO sobre handles listos.** Los no listos se reencolan; un handle listo no adelanta a otro listo anterior. Sin prioridad por tipo. La anti-starvation es estructural: todos los tipos avanzan en orden y un no-listo no bloquea a los de atrás.
- **Solo `Update` completa.** `EnsureEntity` deja de completar y de esperar; `World.GetEntity` devuelve null mientras el handle siga pendiente. Esto enmienda el diseño de P0: una entidad lista puede esperar al siguiente `Update` y el presupuesto no se puede saltar desde los paquetes de red.
- **P3 fijo; P4 opt-in.** P3 no lee frame time ni cola para cambiar su presupuesto. P4 decide si adapta el presupuesto, añade topes por tipo o reduce spawns.
- **Sin descartes.** En el cliente no se descarta ni se rechaza ninguna creación: la cola la llena la red y perder una entidad desincroniza. El fallback es diferir, nunca perder.
- **Valores iniciales:** `P3Enabled = false`, `BudgetMs = 2`. `BudgetMs <= 0` con P3 activo se trata como apagado. Los nombres y el formato de configuración los decide el ticket de arquitectura cliente/servidor.

### Por qué no se limita la cola de pendientes

La cola (`requestQueue`/`requestIdMap`) la llena la red con paquetes de spawn del servidor. El cliente no puede rechazar una creación sin que esa entidad falte en su mundo, y no puede bloquear la cola sin dejar de procesar los paquetes de las entidades que ya están detrás. Un tope duro solo tiene dos salidas: descartar (desincronización) o bloquear (el problema original). El burst que P0 puede introducir es de **finalizaciones** (`CompleteEntity` → `Instantiate` → callbacks → `OnCreateEntityRequestFinalized`), no de entradas en la cola. Por eso P3 limita el trabajo de finalización y deja los pendientes como métrica y como señal para P4.

### Bucle con presupuesto

```csharp
// Harmony: sustituye EntityAsyncManager.Update (P0 + P3).
// requestQueue/requestIdMap son privados: AccessTools (ver ticket 09).
private static readonly Stopwatch s_budgetClock = new Stopwatch();

public void Update()
{
    float budgetMs = P3Enabled && BudgetMs > 0 ? BudgetMs : float.PositiveInfinity;
    s_budgetClock.Restart();
    int count = requestQueue.Count;          // pasada acotada al tamaño inicial

    for (int i = 0; i < count; i++)
    {
        if (s_budgetClock.Elapsed.TotalMilliseconds >= budgetMs)
            break;                           // lo no visitado conserva su posición

        var handle = requestQueue.Dequeue();
        if (!handle.TryComplete())           // no listo → rota al final
            requestQueue.Enqueue(handle);
        // listo: CompleteEntity + callback + OnCreateEntityRequestFinalized
    }
}

public void EnsureEntity(int entityId)
{
    // P3: no completa y no espera. Update es el único punto de finalización.
    // Si el id sigue pendiente, World.GetEntity devuelve null este frame.
}
```

El reloj se reinicia en cada `Update`; no se asigna un `Stopwatch` por frame. Con P3 apagado el presupuesto es infinito y el bucle es el de P0. La comprobación es antes de empezar cada finalización: una que empiece puede pasarse del presupuesto y no se interrumpe.

### Invariantes

1. `Update` es el único punto de finalización; `EnsureEntity` nunca completa ni espera.
2. Cada handle se completa exactamente una vez; el callback y `OnCreateEntityRequestFinalized` corren una vez.
3. `Update` visita handles en orden mientras queda presupuesto; los no visitados conservan su posición y se visitan al frame siguiente. Ninguno se descarta.
4. Los no listos rotan al final; los listos se completan en orden FIFO. Un no-listo nunca bloquea a un listo posterior.
5. El presupuesto cubre el `TryComplete` completo (instanciación, callback y finalización). Un overshoot por frame es posible; no hay preempción.
6. El presupuesto se reinicia en cada `Update`; apagado equivale a presupuesto infinito (comportamiento de P0).
7. Los handles encolados durante la pasada esperan al frame siguiente (la pasada está acotada por el tamaño inicial).
8. Los ids se asignan antes de encolar; el orden de finalización no los cambia.
9. Los paquetes de una entidad se procesan solo después de completarla, y una sola vez.
10. Una excepción se propaga como en P0: el handle que falla queda finalizado por su `finally`; el resto espera al frame siguiente.
11. `IsEntityPending(id)` sigue siendo true hasta completar; `GetEntity` puede devolver null para una entidad lista pero aún no completada, y esa ventana puede durar más de un frame si el presupuesto está saturado.

### Riesgos

- **Backlog si la llegada supera la finalización.** Con ~762 pendientes y ~1 finalización/frame, el drenaje ronda 13 s. Si durante la BM siguen llegando más entidades de las que 2 ms pueden completar, la cola crece y P3 empeora el problema. La aceptación lo detecta: se sube `BudgetMs` o se apaga P3. P4 es la capa que puede adaptarlo.
- **Overshoot de una finalización.** Un `Instantiate` caro puede pasarse de 2 ms; el p99 de `TryComplete` es la métrica real. Si un tipo es sistemáticamente caro, un presupuesto por tipo es P4, no P3.
- **Ventana de null más larga.** P0 ya devuelve null para pendientes; P3 la alarga cuando satura el presupuesto. La auditoría de los 311 llamadores de `GetEntity` (solo 2 desreferencian en la misma línea) sigue siendo obligatoria; los críticos son `ProjectileManager` y los nombres de depuración.
- **Apagado por defecto.** La release no protege del burst salvo que se encienda. Los tickets de medición y de release deben decidir y registrar cuándo se enciende.
- **Mods.** Un mod que reemplace `Update`/`EnsureEntity` o añada su propio camino de finalización salta P3. Debe entrar en la matriz de compatibilidad.
- **Métricas por tipo.** El handle puede no llevar la clase de entidad. Si no la lleva, se cuenta global y se añade metadato en el encolado (id → clase) o se cuenta en el punto de llamada; no se inventa el tipo.
- **Host.** La ruta de cliente corre también en el host; el dedicado no tiene cola de cliente. La detección de rol es del ticket de arquitectura.
- **Enmienda a P0.** Si la implementación mantiene a `EnsureEntity` completando, el presupuesto es saltable. El ticket de P0 queda anotado.

### Criterios de aceptación

1. **Integridad:** con P3 activo, cero entidades perdidas o duplicadas; todos los handles se completan; `requestQueue.Count` y `requestIdMap.Count` vuelven a 0 tras la BM; sin `Request already exists`; sin excepciones nuevas.
2. **Cola acotada:** la cola no crece de forma monótona durante la BM; la tasa de finalización es mayor o igual que la de llegada en la ventana medida. Si crece, se sube `BudgetMs` o se apaga P3; no se acepta tal cual.
3. **Presupuesto:** ninguna finalización empieza con el presupuesto agotado; como máximo un overshoot por frame; el p99 de `Update` y el frame time durante el burst no empeoran frente a P0 solo. Si no hay burst, P3 queda apagado y no se atribuye mejora.
4. **FIFO:** los handles listos se completan en orden de llegada; ningún tipo se queda sin servicio mientras la cola drene; un no-listo no bloquea a un listo.
5. **P0 intacto:** `Zom > 0`, cero cargas forzadas, los null de `GetEntity` pendiente no correlacionan con picos de frame; el dedicado no cambia.
6. **Apagado:** comportamiento idéntico a P0; cero impacto en el dedicado.
7. **Mods:** vanilla y los 26 mods; un mod que reemplace `Update` es un conflicto documentado.

### Métricas

- `completions/frame`, `budgetOvershoots/frame`, p50/p95/p99 de `TryComplete` y p99 de `Update`.
- `requestQueue.Count`, `requestIdMap.Count`, edad del handle más antiguo, llegadas/s, finalizaciones/s y listos-diferidos.
- Por tipo si el encolado expone la clase; global si no.
- `Zom`, `Ent`, `inst`, cargas forzadas, p99 de frame time y los valores de `P3Enabled`/`BudgetMs` en los metadatos de la captura.
- Llamadas a `EnsureEntity` sobre ids pendientes (null devueltos).

El protocolo completo, los umbrales numéricos de burst y de crecimiento de cola y la matriz de escenarios son del ticket de criterios de medición.

### Límites con otros tickets

- **Arquitectura y configuración:** el mecanismo del flag y del valor, la detección de rol y el comportamiento en host son del ticket de arquitectura cliente/servidor.
- **Medición:** el umbral de «burst», la ventana de crecimiento de cola y el protocolo reproducible son del ticket de criterios de medición.
- **Release:** si P3 se entrega encendido tras la medición es del plan de release.
- **P4:** puede adaptar el presupuesto, añadir topes por tipo o reducir spawns. Es opt-in y no puede reducir la cantidad por defecto.
- **Fuera de P3:** topes de pendientes, descarte de entidades, prioridad por tipo y presupuesto del spawn síncrono del dedicado. Solo se revisan con medición.

### Enmienda a P0

P0 decidió que `EnsureEntity` completa si el handle ya cargó. P3 lo sustituye: `EnsureEntity` no completa nunca; `Update` es el único punto de finalización y aplica el presupuesto. Sin esta enmienda, `World.GetEntity` podría completar entidades al margen del presupuesto durante la tormenta de paquetes. El resto de P0 (sin esperas, sin cargas síncronas, FIFO relajado, ids y paquetes) sigue vigente.

## Comments

- **P4 resuelto (ticket «Diseñar el gobernador P4 y sus límites»):** se eligió la opción de reparto por tipo, no la adaptación del presupuesto ni la reducción de spawns. Es un round-robin opt-in por categoría funcional, con un completion por turno y el presupuesto fijo de P3. P3 sigue siendo el FIFO global por defecto; el criterio «FIFO» de este ticket aplica a P3 solo. P4 no cambia `EnsureEntity` ni la integridad.
- **Actualización por arquitectura (09):** el dedicado queda inerte y no implementa contadores. La instrumentación de P3 es solo del cliente; la decisión de P3 no cambia, cambia el alcance de su entrega.
