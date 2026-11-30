# Seleccionar el paquete visual P5

Type: grilling
Status: resolved
Blocked by: —

## Question

Con los hechos de «Medir el coste visual de P5», decidir qué optimizaciones visuales entran en la release y en qué orden.

Puntos a decidir:

- Culling de Animator vs root motion; qué zombis y a qué distancia.
- Umbrales de LOD y SMR cosméticos; qué se desactiva y cuándo.
- Límite de ragdolls o desactivación a distancia.
- Ajustes de Dynamic Mesh o de `CopyChunksToUnity`.
- Correcciones de allocaciones/GC.
- Tradeoffs visuales aceptables y criterios para descartar una optimización si no mejora el 1% low.

Entregar: paquete, orden, distancias, límites, riesgos y criterios de aceptación. No implementar.

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **Alcance:** P5 corre en cliente y host/SP. Las palancas agresivas (skip de callbacks de animación y culling) se aplican solo a `isEntityRemote` en cliente. En host/SP el zombi local alimenta el root motion autoritativo: solo se aplican la política de ragdolls y el skip cosmético de `EModelBase.LateUpdate`; nunca se toca `AvatarZombieController.Update/LateUpdate` ni el Animator local. En dedicado no se ejecuta nada.
- **Niveles y default:** `P5Level` de 0 a 3. 0 = apagado (default), 1 = ragdolls, 2 = + animación remota, 3 = + cosmético local. La release enciende el nivel más alto que pase la barra; si ninguno pasa, queda 0 y se documenta que P5 no aportó. No hay flags por palanca.
- **Nivel 1 — ragdolls:** se salta `DoRagdoll` en remotos y locales fuera de cámara; máximo 12 ragdolls concurrentes por cliente; al superar el tope se congela el más antiguo (rigidbodies desactivados, pose conservada) y el nuevo simula. Es post-muerte: no toca root motion ni simulación.
- **Nivel 2 — animación remota:** `CullUpdateTransforms` en vivos; no se usa `CullCompletely`. Se saltan `AvatarZombieController.Update` y `EModelBase.LateUpdate` solo para remotos sin visibilidad en la cámara principal; se conservan `Entity.Update` (posición), `EntityAlive.LateUpdate` (stats) y `AvatarZombieController.LateUpdate` (muerte y ragdoll). Sin umbral de distancia: la señal es visibilidad de cámara; un frame de retraso es aceptable.
- **Nivel 3 — cosmético local:** se salta `EModelBase.LateUpdate` (crouch/look-at) para zombis locales fuera de cámara en host/SP; no se toca el Animator, `AvatarZombieController` ni el movimiento.
- **Reaplicación:** la política se reaplica tras `AvatarHumanController.SetVisible(true)` y tras `EModelBase.ResetAnimations` (knockdown). Sin esto, `SetVisible` reactiva cosméticos y `ResetAnimations` devuelve el Animator a `AlwaysAnimate`.
- **Fuera de P5:** LOD/SMR (umbral LOD2, ojos, pelo), `CopyChunksToUnity`/Dynamic Mesh y correcciones de GC. `CopyChunksToUnity` solo se instrumenta; si `pp` muestra correlación, se abre un ticket aparte. LOD/SMR y GC se revisan en Fase 3 solo si `pp` los señala. Desactivar pelo a distancia es no-op y no se incluye.
- **Señal de visibilidad:** cámara principal, no la `isVisible` de distancia de `EntityAlive` (que es true para todos los zombis a <90 m). Si no se puede determinar la visibilidad de un renderer, se trata como visible y no se salta nada.

### Orden

1. **Ragdolls** (nivel 1): el pico de PhysX de H2; es el más independiente del Animator.
2. **Animación remota** (nivel 2): el coste sostenido de H1/H3; se mide contra el nivel 1.
3. **Cosmético local** (nivel 3): el ahorro menor de host/SP; se mide contra el nivel 2.
4. **Integración:** BM de 8 jugadores post-P0-P3 con el nivel elegido, para regresión; no decide el paquete.

Cada nivel se mide aislado contra el anterior, 3 repeticiones en el banco de 1 cliente + 30 zombis (`BloodMoonEnemyCount=30`). Si un nivel no pasa la barra, no se enciende; `P5Level` se queda en el último que pasó.

### Criterios de aceptación

1. **Mejora:** el nivel mejora el 1% low ≥10% o reduce los picos de PhysX ≥25% frente al nivel anterior, en 3 runs. Si no, se descarta.
2. **Sin regresión:** FPS medio no cae >2%; `Zom` no baja; no aparecen artefactos visibles en cámara (poses congeladas, ragdolls que desaparecen, cosméticos reactivados).
3. **Integridad:** cero entidades perdidas o duplicadas; `requestQueue.Count`/`requestIdMap.Count` a 0 tras la BM; sin excepciones nuevas; el dedicado no cambia.
4. **Root motion:** en host/SP el zombi local se mueve, ataca y muere igual que vanilla; el Animator local nunca se culla ni se salta.
5. **Muerte/ragdoll:** la muerte se detecta y el ragdoll se dispara o se congela según la política; un cadáver fuera de cámara que entra en cámara no queda flotando ni en T-pose.
6. **Knockdown:** tras levantarse, el remoto vuelve a `CullUpdateTransforms` y la política sigue activa; el local no cambia.
7. **Mods:** vanilla + los 26; cualquier mod que reemplace los métodos parcheados es un conflicto documentado; bloquea solo si hay crash o desincronización.

### Métricas e instrumentación

- Contadores apagados por defecto: `P5Level`, número de remotos/locales, visibles/no visibles, callbacks saltados, ragdolls activos/congelados/tope alcanzado, p99 de los callbacks parcheados, `Zom`, `Ent`, frame time.
- `pp` en cada run; anotar `P5Level`, resolución, mods, `BloodMoonEnemyCount` y si es host/cliente.
- La instrumentación no debe añadir allocaciones por frame ni coste apreciable con P5 apagado; si lo hace, se recorta.

### Riesgos

- **Muerte off-camera:** `AvatarZombieController.LateUpdate` se conserva para no perderla; si aun así se pierde, el nivel 2 se apaga y se investiga antes de entregar.
- **Pose congelada:** el cadáver congelado por el tope puede quedar en una pose rara si entra en cámara; se acepta a 10 s de vida y se valida visualmente.
- **Visibilidad de cámara:** un frame de retraso puede dejar un frame de animación congelada al entrar en pantalla; aceptado.
- **`SetVisible`/`ResetAnimations`:** si un mod o el runtime las llama en otro orden, la política puede perderse; se reaplica en ambos puntos y se prueba con knockdowns.
- **Host/SP:** el skip cosmético de `EModelBase.LateUpdate` no debe afectar al root motion; si el Profiler muestra que el Animator local es el coste, no se toca y se documenta.
- **Mods:** pueden tocar Animator, LOD o ragdoll; la matriz de 26 es obligatoria.
- **Overhead:** el registro de visibilidad y el tope de ragdolls añaden código por frame; se mide el p99.

### Invariantes

1. P5 no cambia spawns, IA, cantidad de zombis ni simulación; solo presentación.
2. El Animator local (host/SP) y el dedicado no se tocan.
3. `Entity.Update`, `EntityAlive.LateUpdate` y `AvatarZombieController.LateUpdate` no se saltan nunca.
4. `CullCompletely` no se usa en la release.
5. P5Level 0 es vanilla exacto.
6. La política se reaplica tras `SetVisible` y `ResetAnimations`.
7. Un renderer sin visibilidad determinable se trata como visible.
8. Los ragdolls congelados conservan su pose y no se reactivan.
9. La instrumentación está apagada por defecto y no altera el comportamiento.

### Límites con otros tickets

- **P3/P4:** P5 no toca el presupuesto de finalización ni el orden de la cola.
- **Medición (10):** el protocolo, el banco y los umbrales de `pp` se detallan allí; este ticket fija la barra de P5.
- **Release (11):** decide el `P5Level` final y si P5 se documenta como no-op si queda en 0.
- **Arquitectura (09):** nombres y formato de configuración del `P5Level` y de los contadores.
- **P6/P7:** fuera; LOD/SMR no se convierten en P6 sin una decisión aparte.
