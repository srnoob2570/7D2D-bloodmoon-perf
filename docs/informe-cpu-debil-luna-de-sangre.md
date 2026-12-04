# Luna de Sangre y CPUs débiles: qué se sospecha y qué se probó

Informe sencillo sobre el problema de rendimiento de la Blood Moon (BM) en 7 Days to Die y las soluciones que se evaluaron para el mod **BloodMoonPerf**. Está basado en una BM real de 7-8 jugadores y en la lectura del código del juego (V3.4.0 b10).

## 1. El síntoma

En la BM del día 120, con 7-8 jugadores:

| Dato | Valor |
|---|---|
| FPS al empezar la BM | 80-90 |
| FPS mínimo | **5,87** |
| Zombis vivos en ese momento | **0** |
| Entidades pendientes de crear | **780** |
| Cargas de asset forzadas a síncrono | **711** |
| Loot containers en cola | ~235 |
| Falling blocks en cola | 127 |
| Zombis en cola | ~400 |

Lo llamativo: el juego se arrastra **sin un solo zombi vivo**. No es un problema de IA ni de físicas de la horda. Es un problema de **creación de entidades**: el juego tiene cientos de cosas encoladas para aparecer y no da abasto. Cuando la BM termina y la cola se vacía, los FPS vuelven solos a ~80.

## 2. La hipótesis principal: la cola de creación se atasca

El juego no crea las entidades de golpe. Las apunta en una cola y las va creando poco a poco, cargando sus assets (modelos, texturas) en segundo plano.

El problema está en cómo vacía esa cola:

1. Solo mira **la primera entidad de la cola**. Si no está lista, se para y **no procesa ninguna de las siguientes**, aunque las demás sí estén listas.
2. La cola es única y mezcla de todo: zombis, loot containers, bloques que caen, objetos. Un loot container lento en cabeza **bloquea a todos los zombis que están detrás**.
3. Si el juego necesita una entidad que aún está en cola (por ejemplo, porque llegó un paquete de red), no espera: **cancela la carga en segundo plano y carga el asset en el hilo principal**, congelando el frame. En el log aparecen 711 avisos de `loaded again sync`.
4. Crear la entidad (instanciar el prefab, añadir componentes, inicializar modelo, registrarla) también ocurre **entero en el hilo principal**.

Con 8 jugadores, el cliente recibe spawns de 8 parties a la vez. La cola crece más rápido de lo que se vacía y se retroalimenta:

```
más entidades pendientes → más cargas síncronas → frames más largos
→ la cola se vacía más despacio → más entidades pendientes
```

## 3. Por qué una CPU débil sufre más

Todo el trabajo crítico (cargar el asset, instanciarlo, inicializarlo) va en **un solo hilo**, el principal. No se reparte entre núcleos. Una CPU con menos IPC, menos caché o menos frecuencia tarda más en cada una de esas 780 operaciones. Al tardar más, la cola drena más despacio, llegan más paquetes y se fuerzan más cargas síncronas: el mismo bucle, pero peor.

A eso se suma:

- **Núcleos ocupados por otras cosas.** PhysX, pathfinding y la malla dinámica tienen sus propios workers; en un 4C/4T o 6C/6T el hilo principal se queda sin margen.
- **Host y cliente en la misma máquina.** Si hospedas, el tick del servidor compite con tu cliente por la misma CPU.
- **Memoria.** Con 26 mods el juego llegó a ~9 GB de RAM y 3 GB de heap; la presión de memoria y el disco también cuestan.
- **Más jugadores, más volumen.** El cupo de BM es 12 zombis **por jugador**; con 8 jugadores el potencial es 84-96, aunque solo se vean 30 a la vez por cliente cuando las parties se juntan.

## 4. Otras hipótesis (menores o pendientes de medir)

Estas explican el coste sostenido una vez los zombis ya existen, no el pico de 5,9 FPS:

| Hipótesis | Qué cuesta | Estado |
|---|---|---|
| Animator + callbacks de ~30 zombis | ~14-15 llamadas nativas al Animator por zombi y frame, más 6 callbacks `MonoBehaviour`; ~420-450 llamadas/frame con 30 zombis | La más plausible del coste sostenido; hay que medirla |
| Ragdolls en muertes agrupadas | 11 rigidbodies, 10 joints y 12 cápsulas por cadáver; el cadáver dura ~10 s en BM | Pico puntual de PhysX, no coste continuo |
| `AlwaysAnimate` acumulado | Un zombi derribado deja su Animator sin culling el resto de su vida | Se acumula con la noche |
| Daño a bloques → malla dinámica | `CopyChunksToUnity` puede procesar hasta 9 chunks sucios antes de mirar el tiempo; el camino síncrono ignora el presupuesto | Solo si la horda rompe bloques |
| Mods con parches por frame | Ejemplo medido: un shader de mod ~25 µs por zombi y frame | Depende de la lista de mods |
| GC | No se encontró allocación gestionada por zombi/frame; sí `Sort` a 20 Hz y clones de material al aparecer | Probablemente no es el principal |
| LOD y mallas | El LOD2 entra a ~16 m y el LOD3 casi nunca; los zombis son baratos en triángulos (~102k con 30) | Palanca pequeña |
| Fuga de instancias | `inst` subió a 1.289 al final de la BM | Consecuencia de la cola, no causa |

## 5. Lo que se descartó

- **«Son demasiados zombis»**: en el mínimo había 0 zombis vivos.
- **Pathfinding en el hilo principal**: hay un hilo dedicado; el principal solo toma decisiones y mueve.
- **GPU**: el test a 720p no cambió el cuadro; el cuello era CPU.
- **Sombras, `UpdateWhenOffscreen`, `UnloadUnusedAssets`**: ya estaban desactivadas o costaban 0 ms.
- **Bug de red de prioridad**: solo afecta al servidor en multijugador, no a este cliente.

## 6. Soluciones que se consideraron

Ordenadas por prioridad. El mod implementó P0, P3 y P5; el resto quedó como propuesta o fuera de la beta.

| Prioridad | Solución | Qué hace | Riesgo |
|---|---|---|---|
| **P0** | **Drenar toda la cola, no solo la cabeza** | Procesa todos los handles listos en cada pasada, así un loot container lento no bloquea a los zombis | Bajo; probar que no se pierden paquetes |
| P1 | Precargar assets de BM | Carga antes de la BM los prefabs de zombi, loot y falling blocks para que la primera aparición no caiga en carga síncrona | Bajo; ocupa más memoria |
| P2 | Separar o priorizar la cola | Los zombis no deberían esperar detrás de loot o bloques | Medio; cambia el orden de creación |
| **P3** | **Presupuesto por frame** | Limita a ~2 ms por pasada cuánto se dedica a crear entidades, para que un burst de red no congele el frame | Medio; puede retrasar spawns |
| P4 | Bajar `BloodMoonEnemyCount` o jugadores | Menos volumen total | Bajo, pero sacrifica la experiencia; último recurso |
| **P5** | **Animación y ragdoll fuera de cámara** | Niveles 1-4: saltar ragdoll lejano, congelar animación remota fuera de cámara, etc. | Medio; saltos de pose y cadáveres congelados |
| — | `NoSyncLoad` | Evita que `World.GetEntity` fuerce la carga síncrona; puede devolver `null` mientras la entidad no está lista | Alto; off por defecto |
| — | IA, LOD, mallas, GC | Palancas menores; solo después de medir | Medio |

La apuesta del mod es que **P0 es la palanca grande**: es un cambio pequeño, ataca el mecanismo confirmado y no reduce zombis. P1 la complementa. P4 no es una solución de ingeniería, es un límite de carga.

## 7. Cómo se comprueba

1. Repetir la misma BM, mismo servidor y mismo número de jugadores, con copia del save.
2. Medir con `pp`: `force spawning pending entity`, `loaded again sync`, `Zom`, `Ent`, `inst` y tamaño de cola.
3. Éxito: `Zom` deja de ser 0, las cargas síncronas bajan, `inst` no crece sin límite y el 1% low mejora.
4. Repetir con 4 y con 8 jugadores, y en solo, para ver el escalado y que no se rompa nada.
5. Para simular una CPU débil sin otra máquina: limitar el cliente a 4 hilos con `taskset -c 0-3` (y la frecuencia con `cpupower` si hay permisos).
6. Criterios de aceptación: 1% low ≥ 30 FPS, 0,1% low ≥ 15 FPS, frame máximo ≤ 100 ms, cargas síncronas ≤ 10% del baseline.

## 8. En una frase

La BM no se cae por los zombis, sino por la **tormenta de instanciación**: cientos de entidades encoladas, una cola que solo avanza si la primera está lista y cargas síncronas en el hilo principal. Una CPU débil multiplica ese cuello. La solución con mejor relación impacto/riesgo es arreglar el drenaje de la cola (P0), complementada con precarga (P1) y un presupuesto por frame (P3); lo visual (P5) se mide después.
