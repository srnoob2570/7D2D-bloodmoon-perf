# Verificar la carga de assets de entidades en servidor dedicado

Type: research
Status: resolved
Blocked by: —

## Question

¿Cómo cargan `EntityInstanceAssets` y `EModelInstanceAssets` los prefabs y modelos de entidades en un servidor dedicado headless, y qué se puede precargar de forma segura?

Investigar, con el código decompilado de V3.4 y la documentación de Unity disponible:

- Qué assets carga cada `EntityCreateOperation` para un zombi de Luna de Sangre, un loot container, un falling block y un ítem.
- En qué momento se cargan (inicio del servidor, primer spawn, `World.GetEntity`, etc.) y qué parte es síncrona.
- Qué ocurre en un servidor dedicado sin GPU: qué assets se omiten, cuáles se cargan igual y cuáles no se pueden precargar.
- Rutas, claves y contenedores de Addressables/Resources implicados; si `prefabEntityZ` u otras claves son precargables.
- Riesgos de memoria y de duplicación si se precargan assets que luego instancia `EntityFactory`.

Entregar: inventario de assets por tipo, cadena de carga, puntos seguros de precarga, riesgos y las preguntas que P1 debe decidir. No implementar.

## Answer

**Estado: resuelto.** Informe completo: [`research/01-carga-assets-dedicado.md`](../research/01-carga-assets-dedicado.md).

Hallazgos que cambian el mapa:

- **En dedicado no hay pipeline asíncrono de assets.** `LoadManager.AddTask` fuerza `LoadSync()` para cualquier tarea (`LoadManager.cs:1232-1240`), y los spawns de BM, loot, ítems y falling blocks usan `EntityFactory.CreateEntity` síncrono (`EntityFactory.cs:466-471`). La cola FIFO de `EntityAsyncManager` es un problema de **cliente**; en dedicado el coste está dentro del tick de la IA.
- **El prefab de zombi no es el asset caro.** `Prefabs/prefabEntityZ` tiene 3 GameObjects. La malla Addressables del personaje vive en un bundle de 10–42 MB; la ventana de BM usó 47 clases, 33 mallas y 22 bundles que suman **508 MiB**.
- **Loot es el activo más desproporcionado:** `lootcontainers.bundle` son **576 MiB** para todas las variantes; 238 loot containers pendientes en la ventana.
- **Falling block e ítem:** falling block omite la malla en dedicado; el ítem carga su modelo en el primer `OnUpdateEntity` con cache de 5 s. El log de 711 `loaded again sync` solo cuenta Resources: las esperas de Addressables son silenciosas, así que **711 es un mínimo**.
- **Sin GPU se cargan igual mallas, materiales y texturas.** `ServerHelper` solo desactiva renderers de `EntityAlive`; loot e ítems conservan los suyos, y los zombis conservan `AvatarController`/`Animator` por root motion.
- **Precargar no elimina el coste por instancia:** `Instantiate`, `AddComponent`, `Init`, ragdoll, colliders y `PostInit` siguen ejecutándose por entidad. P1 mueve el pico, no lo elimina.

Consecuencias para P1: decidir alcance (dedicado/cliente/host), conjunto data-driven, presupuesto de memoria (~607 MiB zombis+common; ~1,18 GiB con loot), política de handles, momento (arranque o pre-BM), fallback y métricas. La precarga debe usar `Addressables.LoadAssetAsync` directo en dedicado; `LoadManager.LoadAsset` bloquearía el hilo principal. No debe añadir trabajo a `EntityAsyncManager.Update` ni a `LoadManager.Update`.
