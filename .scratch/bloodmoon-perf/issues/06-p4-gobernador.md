# Diseñar el gobernador P4 y sus límites

Type: grilling
Status: resolved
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

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **P4 existe, pero no es un gobernador de carga.** Es una capa opt-in, solo cliente (y host cuando actúa como cliente), que reparte el presupuesto de finalización de P3 entre categorías funcionales. No cambia spawns, distancia, cantidad de zombis, frecuencia de IA ni ningún parámetro de gameplay.
- **Cinco colas por categoría funcional:** `Zombie`, `LootContainer`, `FallingBlock`, `Item`, `Other` (incluye `unknown`). La categoría se deriva de la clase de entidad al encolar; si no se puede, el handle va a `Other` y recibe turno como cualquier otra. No se adivina el tipo.
- **Round-robin estático con cursor persistente:** cada turno visita una categoría no vacía y hace como máximo **un** `TryComplete`. Si completa, el cursor avanza; si la cabeza no está lista, rota al final y cede el turno sin completar. El presupuesto global de P3 (2 ms por defecto) sigue siendo el límite duro. Sin histéresis, sin adaptación y sin parámetros por tipo.
- **Work-conserving:** si solo una categoría tiene trabajo, puede recibir varios turnos y usar el presupuesto restante; las categorías vacías se saltan.
- **P4 exige P3:** si `P3Enabled` es false o `BudgetMs <= 0`, P4 se ignora y se registra. P4 no tiene presupuesto propio.
- **Apagado por defecto:** `P4Enabled = false`; con P4 apagado, P3 mantiene su FIFO global exacto. El FIFO de P3 solo se relaja cuando P4 está encendido.
- **Sin descartes:** cada handle se completa exactamente una vez; P4 solo cambia el orden de servicio. `EnsureEntity` sigue sin completar ni esperar; `Update` sigue siendo el único punto de finalización.
- **La cantidad total de entidades no cambia.** P4 no reduce spawns ni zombis; si la medición muestra que hace falta un freno de carga, es otro ticket.

### Por qué

- P3 limita el trabajo global por frame, pero un tipo con muchos handles listos puede consumir los 2 ms antes de que otras categorías reciban turno. P4 ataca esa **fairness**, no el throughput.
- El ticket 04 concluyó que separar o priorizar la cola no cambia el throughput **sin un tope por frame**. P3 añade el tope; con él, el orden sí decide quién usa el presupuesto. P4 aplica la idea de P2 en el punto donde por fin importa. No contradice a 04.
- Cinco categorías expresan el conflicto observado —loot containers y falling blocks delante de zombis— sin fragmentar el turno entre las ~30 variantes de zombi. Una cola por clase daría un turno a cada variante y podría cambiar la fairness en la dirección equivocada.
- Un quantum estático de un completion por turno evita contabilidad de tiempo por tipo, histéresis y oscilación. Si una sola finalización domina el frame, ningún scheduler la evita; eso es P5/P6 o un futuro tope de tiempo, no P4.
- No se reduce la cantidad de zombis ni la tasa de spawns: sería cambiar el gameplay y esconder el storm. El P4 original del informe (reducir `BloodMoonEnemyCount`) era una palanca de último recurso, no este diseño.

### Algoritmo

```csharp
// Harmony: sustituye EntityAsyncManager.Update (P0 + P3 + P4).
// requestIdMap sigue siendo el índice id -> handle.
private static readonly Stopwatch s_budgetClock = new Stopwatch();
private static readonly Dictionary<Category, Queue<Handle>> s_queues = ...;
private static readonly List<Category> s_order = ...; // orden de primera aparición
private static int s_cursor;

public void Enqueue(Handle handle, EntityClass entityClass)
{
    Category category = CategoryOf(entityClass); // Other si no se puede determinar
    if (!s_queues.TryGetValue(category, out var queue))
    {
        queue = new Queue<Handle>();
        s_queues.Add(category, queue);
        s_order.Add(category);
    }
    queue.Enqueue(handle);
}

public void Update()
{
    if (!P3Enabled || BudgetMs <= 0 || !P4Enabled)
    {
        P3Update(); // FIFO global de P3, sin cambios; P4 no tiene efecto
        return;
    }

    float budgetMs = BudgetMs;
    s_budgetClock.Restart();
    int turns = TotalHandles(); // tamaño inicial, equivalente al count de P3

    for (int i = 0; i < turns; i++)
    {
        if (s_budgetClock.Elapsed.TotalMilliseconds >= budgetMs)
            break;

        Category category = NextNonEmptyCategory(); // avanza s_cursor; null si todas vacías
        if (category == null)
            break;

        var handle = s_queues[category].Dequeue();
        if (!handle.TryComplete())
        {
            s_queues[category].Enqueue(handle); // rota y cede el turno
            continue;                           // no completa en este turno
        }
        // CompleteEntity + callback + OnCreateEntityRequestFinalized
    }
}
```

`NextNonEmptyCategory()` salta categorías vacías y conserva `s_cursor` entre frames. La pasada está acotada por el total inicial de handles, igual que el `count` de P3: un handle puede reintentarse si su categoría vuelve a recibir turno, pero el bucle no es infinito. Si P4 está encendido y P3 apagado, se registra una vez y se usa la ruta de P3/P0.

### Invariantes

1. Con P4 apagado, o con P3 apagado, el comportamiento es exactamente el de P3; P4 no tiene efecto.
2. Cada handle se completa exactamente una vez; el callback y `OnCreateEntityRequestFinalized` corren una vez. No hay descartes ni duplicados.
3. Cada turno completa como máximo un handle de una categoría; el cursor avanza. Si las demás categorías están vacías, la misma categoría puede recibir más turnos (work-conserving).
4. Una cabeza no lista rota al final y cede el turno; no completa y no bloquea a las demás categorías. Dentro de su categoría, un listo detrás de K no listos espera K turnos de esa categoría (riesgo aceptado; ver abajo).
5. El presupuesto se comprueba antes de cada `TryComplete`; como máximo un overshoot por frame; la pasada está acotada por el total inicial de handles.
6. `Update` es el único punto de finalización; `EnsureEntity` nunca completa ni espera.
7. La categoría se fija al encolar; `Other` recoge lo desconocido. No se infiere el tipo en el scheduler.
8. `requestIdMap`, los ids y el orden de los paquetes por entidad no cambian; una entidad se completa antes de procesar sus paquetes, y una sola vez.
9. Una excepción se propaga como en P3: el handle que falla queda finalizado por su `finally`; el resto espera al frame siguiente.
10. P4 no altera el total de entidades, los spawns, la IA ni la cantidad de zombis; solo el orden de finalización.
11. P4 apagado es el default; el FIFO global de P3 es la referencia y el fallback.

### Riesgos

- **Racha de no listos (aceptado).** Si una categoría tiene K handles no listos seguidos, el primer listo detrás espera K turnos de esa categoría, no una vuelta; esos turnos pueden desplazar a las demás. Es el precio del turno simple. Se mide con `yieldedTurns` y la racha máxima de no listos por categoría; si la medición muestra que duele, el cambio es «buscar el siguiente listo con un límite de visitas por frame», no un parámetro nuevo.
- **Una finalización cara sigue dominando.** Un `Instantiate` de decenas de milisegundos no se reparte ni se preempta; P4 no lo arregla. El p99 de `TryComplete` por categoría es la métrica; si un tipo es sistemáticamente caro, hace falta un tope de tiempo por tipo (futuro) o P5/P6.
- **Metadatos de categoría.** Si el punto de encolado no expone la clase de entidad, todos los handles pueden caer en `Other` y P4 degenera en FIFO. Es un prerrequisito de implementación; si `Other` domina, la captura lo muestra y no se atribuye mejora.
- **Overhead de colas.** Diccionario, cinco colas y cursor añaden coste por frame; se mide el p99 de `Update`. Si el overhead supera el beneficio, P4 se queda apagado.
- **Toggle en caliente.** Pasar de la cola global de P3 a las colas por categoría (y volver) exige migrar handles sin perderlos. No se diseña aquí: la primera release asume que el modo se fija al arrancar; el toggle en caliente y la migración son del ticket 09/11.
- **Mods.** Un mod que reemplace `Update`, `EnsureEntity` o el encolado salta P4; entra en la matriz de compatibilidad.
- **Host.** El host corre la ruta de cliente; P4 aplica cuando actúa como cliente. El dedicado no tiene cola. La detección de rol es del ticket 09.
- **Enmienda a P3.** P4 relaja el FIFO global de P3 solo cuando está encendido. El criterio de aceptación «FIFO» de P3 vale para P3 solo; con P4 se sustituye por el criterio de fairness de abajo. P0 no se toca.

### Criterios de aceptación

1. **Integridad:** cero entidades perdidas o duplicadas; todos los handles se completan; las cinco colas y `requestIdMap` vuelven a 0 tras la BM; sin `Request already exists`; sin excepciones nuevas.
2. **Fairness:** contra P3 solo, mismo save, misma BM de 8 jugadores, mismos ajustes y mismo total de entidades: baja la edad máxima de cola por categoría o se reduce el monopolio (máxima fracción de completions o de tiempo de una categoría); toda categoría no vacía recibe turno mientras la cola drene. El umbral numérico es del ticket 10.
3. **Sin regresión:** el p99 de `Update` y el frame time no empeoran frente a P3 solo; no se completan menos entidades ni se alarga el drenaje más allá del margen que fije el ticket 10; no aparecen cargas síncronas nuevas.
4. **Presupuesto:** ninguna finalización empieza con el presupuesto agotado; como máximo un overshoot por frame; la pasada no supera el total inicial de handles.
5. **P3/P0 intactos:** `EnsureEntity` no completa ni espera; `Zom > 0` cuando corresponde; cero cargas forzadas; el dedicado no cambia.
6. **Apagado:** P4 off produce el comportamiento exacto de P3; cero impacto en el dedicado.
7. **Mods:** vanilla y los 26 mods; un mod que reemplace `Update` o el encolado es un conflicto documentado.
8. **No esconder:** si la única mejora es completar menos entidades o alargar la BM, se rechaza. Si no hay mejora de FPS frente a P3 solo, P4 se entrega apagado y no se atribuye la mejora.

### Métricas

- Por categoría: `queue.Count`, edad del handle más antiguo, completions/frame, p99 de `TryComplete`, `yieldedTurns` (cabeza no lista), racha máxima de no listos y fracción de completions/tiempo.
- Global: completions/frame, overshoots/frame, p99 de `Update`, frame time, 1% low/FPS, total de entidades creadas y completadas, tiempo de drenaje, `Zom`, `Ent`, `inst`, cargas forzadas e integridad de las colas.
- El protocolo completo, los umbrales de fairness/burst/drenaje y la matriz de escenarios son del ticket 10. Los nombres y el formato de configuración, el rol y el toggle en caliente son del 09/11. La activación en la release es del 11.

### Límites con otros tickets

- **05 (P3):** P3 sigue siendo el presupuesto fijo y el FIFO global por defecto; P4 es la capa opt-in que cambia el orden. P4 no adapta `BudgetMs` ni añade topes de tiempo por tipo.
- **04 (P2):** la separación de colas no cambiaba el throughput sin tope por frame; P3 pone el tope y P4 aplica la fairness. No se reabre P2.
- **09 (arquitectura):** configuración, detección de rol, host, metadatos de categoría y migración por toggle.
- **10 (medición):** umbrales numéricos, protocolo reproducible y matriz de mods.
- **11 (release):** si P4 se entrega, con qué default y con qué claim. P4 no se enciende por defecto.
- **Fuera de P4:** reducir spawns, distancia, cantidad de zombis o frecuencia de IA; adaptar el presupuesto; tope de tiempo por tipo. Un freno de carga opt-in sería otro ticket.

No se implementa.
