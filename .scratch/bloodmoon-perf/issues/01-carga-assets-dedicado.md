# Verificar la carga de assets de entidades en servidor dedicado

Type: research
Status: open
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
