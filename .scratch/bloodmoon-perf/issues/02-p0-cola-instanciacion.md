# Diseñar la corrección P0 de la cola de instanciación

Type: grilling
Status: resolved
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

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **Alcance: solo cliente.** El dedicado no usa `EntityAsyncManager` para los spawns de BM/loot/ítems/falling blocks: llama a `EntityFactory.CreateEntity` síncrono dentro del tick de la IA. Ese coste es de P2/P3, no de P0.
- **FIFO global relajado.** Cada handle se completa exactamente una vez, pero una entidad lista puede adelantar a una cabeza lenta. Se conserva el orden relativo entre handles no listos y el orden por entidad de los paquetes de red.
- **`Update` drena y rota.** Una pasada por frame sobre una copia del tamaño de la cola: `Dequeue` → `TryComplete`; si no está listo, `Enqueue` al final. Sin tope por frame: se completan todos los listos.
- **`EnsureEntity` solo completa si ya cargó.** No espera: si `TryComplete()` devuelve false, el handle sigue en la cola y `World.GetEntity` devuelve null para esa entidad en ese frame. Cero cargas síncronas forzadas desde `GetEntity`.
- **Los handles nuevos que se encolan durante la pasada esperan al siguiente frame** (la pasada está acotada por el tamaño inicial). Las excepciones siguen propagándose como hoy; no se añade `try/catch` por handle.

### Seudocódigo

```csharp
// Harmony: reemplazar EntityAsyncManager.Update.
// requestQueue/requestIdMap son privados: acceso vía AccessTools (ver ticket 09).

public void Update()
{
    int count = requestQueue.Count;          // congela la pasada
    for (int i = 0; i < count; i++)
    {
        var handle = requestQueue.Dequeue();
        if (!handle.TryComplete())           // listo → CompleteEntity + callback + finalize
            requestQueue.Enqueue(handle);    // no listo → conserva orden relativo
    }
}

public void EnsureEntity(int entityId)
{
    if (!requestIdMap.TryGetValue(entityId, out var handle))
        return;

    if (handle.TryComplete())                // solo si op.IsLoadingComplete
        return;                              // TryComplete ya finaliza y saca del mapa

    // Sigue cargando: no esperar y no sacar del mapa.
    // Update lo completará; GetEntity devuelve null mientras tanto.
}
```

`TryComplete()` devuelve true si el handle ya estaba completado o si `op.IsLoadingComplete`; en ese caso ejecuta `CompleteEntity`, el callback y `OnCreateEntityRequestFinalized` (que saca el id del mapa y procesa los paquetes de esa entidad). Si devuelve false, no ha tocado nada. Por eso `EnsureEntity` no debe hacer `requestIdMap.Remove` cuando no completa.

### Invariantes

1. Cada handle encolado por `StartCreateEntity` se completa exactamente una vez; `onComplete` corre una vez y la entrada de `requestIdMap` se elimina una vez en el `finally` de `TryComplete`.
2. `Update` visita una vez cada handle presente al inicio de la pasada. Un handle no listo se reencola y conserva su orden relativo frente a los demás no listos.
3. Ningún handle se queda sin visitar: se reintenta cada frame (no hay inanición).
4. Los handles creados durante la pasada no se visitan hasta el frame siguiente.
5. Los paquetes de red de una entidad se procesan solo después de completarla, y una sola vez.
6. Los ids se asignan antes de encolar (`SetupEntityCreationData` → `nextEntityID++`); el orden de finalización no cambia ningún id.
7. `IsEntityPending(id)` sigue siendo true hasta que el handle se completa. `EnsureEntity` solo lo cambia si realmente completa.
8. `Update` corre en el hilo principal y no es reentrante; no se añaden locks.
9. Una excepción en `CompleteEntity`/callback se propaga como hoy: el handle que falla queda finalizado por el `finally`; el resto espera al frame siguiente.

### Riesgos

- **Orden de aparición distinto:** una entidad puede aparecer antes que otra que el servidor envió primero. No se encontró lógica que dependa del orden global (`Chunk` usa `HashSet`; `SleeperVolume` drena su cola completa), pero hay que verificarlo visualmente y con el conteo de entidades.
- **`GetEntity` puede devolver null:** al no esperar, los llamadores reciben null mientras la entidad carga. De 311 llamadas, solo 2 desreferencian en la misma línea (`ProjectileManager`, nombres de depuración); el resto puede no comprobar null. La auditoría de llamadores críticos forma parte de la implementación.
- **Burst de `Instantiate`:** completar todos los listos puede instanciar un lote en un frame. La carga async ya lo reparte; P3 limita las creaciones pendientes y P4 gobierna el volumen.
- **Parche Harmony sobre campos privados:** `requestQueue`, `requestIdMap` y la clase anidada `EntityCreateHandle` pueden cambiar entre versiones del juego. El mecanismo de parcheo y empaquetado es del ticket 09.
- **Mods:** los 26 mods pueden añadir entidades y proveedores de assets; P0 no depende del tipo de entidad, pero la matriz debe incluir mods.
- **Handle que nunca carga:** se queda pendiente para siempre, igual que hoy. El límite de P3 debe cubrirlo.

### Criterios de aceptación

Misma BM, mismo save y hardware, línea base vs parche, 4 y 8 jugadores, vanilla y con los 26 mods:

1. **Sin bloqueo de cabeza:** 0 frames con `queue.Count > 1 && completados == 0` habiendo algún handle no-cabeza listo (contador `readyButBlocked`). Verifica que el parche está activo.
2. **`Zom`:** > 0 durante toda la BM y coincide con el conteo del servidor ±1 en cada muestra; no vuelve a 0 mientras el servidor tenga zombis.
3. **Cargas forzadas:** el warning `force spawning pending entity` desaparece (0 por construcción). El nuevo contador de `GetEntity` sobre entidad pendiente puede ser > 0 y no debe coincidir con picos de frame.
4. **Cola:** cada handle creado se completa dentro de la misma oleada de spawns; `requestQueue.Count` y `requestIdMap.Count` vuelven a 0 al terminar la BM y no crecen de forma monótona entre oleadas.
5. **`inst`:** no crece sin límite entre oleadas. Si lo hace, es el hilo de retención de instancias de «Not yet specified», no P0.
6. **Frame time:** el 1% low y la media de FPS de la BM mejoran o no empeoran frente a la línea base; el p99 de `EntityAsyncManager.Update` no empeora.
7. **Integridad:** sin excepciones nuevas, sin `Request already exists`, sin entidades perdidas; los paquetes de cada entidad se procesan después de su spawn.
8. **Regresión:** solo y host sin dedicado siguen funcionando; el dedicado no cambia por P0.

La instrumentación (contadores de `Update`, `readyButBlocked`, `GetEntity` pendiente, cola/mapa) se engancha con `pp`/`PerformanceProfiler` o un `Stopwatch` Harmony. El protocolo de medición completo es del ticket 10.

### Fuera de P0

- Tick síncrono del dedicado (P2/P3).
- Precarga de assets (P1).
- Pooling de entidades (fuera del mapa).
- Límite de creaciones pendientes (P3) y gobernador (P4).

## Comments

**2026-11-30 — Enmienda por P3.** `EnsureEntity` deja de completar: P3 concentra toda finalización en `Update` para que el presupuesto de 2 ms no se pueda saltar desde `World.GetEntity`. Se mantiene que no espera y que no fuerza cargas síncronas. El resto de P0 sigue vigente. Detalle en `issues/05-p3-limites-pendientes.md`.
