# Protocolo de medición — Luna de Sangre

**Estado:** decisión del ticket 10 (planificación). No implementa el mod.
**Alcance:** decide si P0 y las capas opt-in P3/P4/P5 cumplen. No mide P1, P6 ni P7.
**Base:** `docs/investigacion-tecnica.md` §7, §9.4 y §13.

## 1. Regla de decisión

La release se juzga en dos niveles:

1. **Banco (filtro por capa):** dedicado vanilla + 1 cliente, barato y repetible. Decide si una capa mueve su mecanismo y no empeora. No decide la release.
2. **Luna de Sangre real (gate de release):** dedicado vanilla + 7-8 jugadores, el mismo save y los mismos 26 mods de cliente. Decide si la release se publica.

Un **brazo** es una configuración del DLL. Una **pasada** es una ejecución completa. El **control de una capa** es el mismo DLL con esa capa apagada y las anteriores encendidas; así la mejora se atribuye a la capa, no a la presencia del mod. El **control de release** es el mismo DLL con todo apagado. **Vanilla sin mod** se usa solo para compatibilidad y regresión, nunca para comparar rendimiento.

El dedicado de medición es **vanilla, sin mods** (decisión 09). El cliente lleva los 26 mods más `BloodMoonPerf`. Límite aceptado: los mods que dependan de XML del servidor no se ejercitan en su forma real; la matriz de compatibilidad es de cliente.

## 2. Definiciones y unidades

| Término | Definición |
| --- | --- |
| Ventana BM | Desde el primer spawn de la BM hasta el último, más 5 min. Se toma del log del servidor (`BloodMoonParty`); si no existe, del primer y último `force spawning pending entity` del cliente. Se descartan los primeros 2 min. |
| 1% low | Media de los frame times del 1% más lento de la ventana, en ms. `1% low FPS = 1000 / ms`. |
| 0,1% low | Igual, con el 0,1% más lento. |
| p99 | Percentil 99 de frame time, en ms. Se reporta aparte; no es lo mismo que 1% low. |
| Frame máximo | `MaxFrameTime(ms)` de la ventana. |
| Sync load | `Resources.Load` forzado por `EnsureEntity`/`CompleteNow`. El contador del mod es la fuente completa; `loaded again sync` del log es un mínimo (Addressables no loguea). |
| Demanda de zombis | Spawns de zombis del servidor en la BM, o `force spawning pending entity <tipo zombi>` del cliente si no hay log del servidor. |
| Zombi completado | `CompleteEntity` de un handle de zombi, contado por el mod. |
| Burst | Periodo con finalizaciones pendientes y frame time elevado; se marca con los contadores del mod, no con una impresión. |
| Pasada válida | Cumple las condiciones de §5.2 y reproduce la firma del baseline si es el brazo de control. |

**Unidades en los CSV de `pp`:** `1%Low(ms)` y `0.1%Low(ms)` están en milisegundos, no en FPS. Los umbrales de §8 se expresan en ambas: 30 FPS = 33,3 ms; 15 FPS = 66,7 ms.

## 3. Escenario A — banco

### 3.1 Topología y configuración

- Dedicado vanilla y un cliente. El cliente se fija a 4 hilos con `taskset`; el servidor usa el resto. Si están en máquinas distintas, se registra; no se mezclan topologías en una misma campaña.
- Save: copia del save del día 120 (`BloodMoonDay=120`), no el original. Se restaura antes de cada pasada.
- Servidor: `BloodMoonFrequency=30`, `BloodMoonRange=0`, `DayNightLength=120`, `GameDifficulty=1`; `BloodMoonEnemyCount=30` (desviación deliberada: con 1 jugador el cupo es 30, el necesario para P5). Se registra la desviación.
- Cliente: 26 mods + `BloodMoonPerf`; `LimitFpsInGame=0`; resolución y ajustes gráficos congelados; `Diagnostics=true`; flags del brazo.
- `cpupower` no se usa como gate. Solo diagnóstico si se investiga una anomalía de frecuencia o temperatura.

### 3.2 Guion de una pasada

1. Restaurar la copia del save y arrancar el dedicado. Verificar que el día es 120 y que la BM cae en la noche.
2. Arrancar el cliente, cargar la partida y colocarse en el POI y la posición fijos. Anotar coordenadas.
3. Calentamiento de 2 min. `pp start 60`. Anotar la hora real y `TimeSinceLevelLoad` de la primera línea del CSV.
4. A las 22:00 del juego empieza la BM. Recorrer la ruta fija de loot y dañar bloques para generar loot y falling blocks. Si la cola no llega a la firma de §5.2, lanzar oleadas fijas con `se 0 <entityClassName> <count>` (máximo 100 por comando; `se` sin argumentos lista las clases). Anotar cada comando.
5. Capturar 10 min desde el inicio de la BM, o hasta que la cola lleve 60 s a cero. `pp stop` y parar los contadores del mod.
6. Copiar CSV, logs y config a la carpeta de la pasada. Restaurar el save para la siguiente.

Tres pasadas por brazo, alternando control y candidato. El orden se sortea y se registra.

### 3.3 Validez del banco

El banco solo vale como gate de P0/P3/P4 si el brazo de control reproduce la firma: al menos una muestra de 30 s con `Zom: 0` y FPS ≤15, o ≥300 sync loads en la ventana. Si no la reproduce, el banco queda para P5 y estado estable, y P0 se juzga en la BM real. Esta comprobación se hace una vez por configuración de banco, no en cada pasada.

## 4. Escenario B — Luna de Sangre real

- Dedicado vanilla y 7-8 jugadores; el cliente medido es siempre el mismo y se documenta. Todos los clientes llevan los 26 mods y los mismos flags; solo el medido captura `pp`.
- Save: la misma copia del día 120, restaurada antes de cada pasada. Servidor con `BloodMoonEnemyCount=12` por jugador (valor real), `BloodMoonFrequency=30`, `DayNightLength=120`, dificultad 1.
- Sin `taskset` en el cliente: se mide la CPU real del jugador que sufre el problema.
- `pp start 60` a las 21:55; `pp stop` 5 min después del último spawn de la BM. Los contadores del mod cubren la misma ventana.
- Posiciones y ruta fijas; sin spawns de admin salvo que el baseline no reproduzca la firma. Si hace falta forzar, la pasada deja de ser la BM real y solo vale como banco.
- Tres pasadas por brazo, alternando y restaurando el save. Se registran jugadores, party, gamestage, muertes, desconexiones, ping y carga del servidor.

**Validez:** 7-8 jugadores, misma copia, mods y ajustes congelados, BM de ≥30 min, sin crash y con la firma del baseline en el brazo de control. Si no se cumple, la pasada no se usa para comparar. Si no se puede reunir la BM real, la release no se aprueba: el banco solo no basta para P0.

**Ventana:** primera y última línea `BloodMoonParty` del log del servidor; fallback, primer y último `force spawning pending entity` del cliente. Se descartan los 2 primeros minutos.

## 5. Instrumentación y datos

### 5.1 `pp` (PerformanceProfiler)

- `pp start 60` / `pp stop`; `pp` sin argumentos alterna y usa 30 FPS objetivo. El argumento es el FPS objetivo, no la duración. Solo cliente.
- Archivos en `PerformanceCaptures/`: `perf_raw_*.csv` (por frame), `perf_analysis_*.csv`, `perf_aggregate.csv`, `perf_spikes_*.csv`, `perf_memory_*.csv`.
- `perf_raw_*.csv` tiene `Frame,FrameTime(ms),...,Enemies,Entities,EntityInstances,Items,TimeSinceLevelLoad(min)`. Es la fuente para recalcular la ventana.
- `perf_aggregate.csv` cubre toda la captura; se usa como contraste, no para el frame máximo de la ventana. Si el 1% low calculado desde el raw difiere más del 10% del agregado, se investiga antes de decidir.
- `perf_spikes_*.csv` da `PeakFrameTimeMs`, `IsGcAttributed` y `GcHeapDropMB`; se usa para atribuir picos y para el gate de P5.
- `pp` añade overhead. Se usa el mismo objetivo (60) en todos los brazos y se registra; no se compara una captura con `pp` contra una sin `pp`.

### 5.2 Contadores del mod

Con `Diagnostics=true`, el mod escribe un CSV por pasada con, al menos:

- cola: profundidad, `requestIdMap.Count`, handles listos, completados por frame;
- sync loads: total y por categoría (zombi, loot, falling block, ítem, other);
- `TryComplete`: p50/p99, overshoots del presupuesto, finalizaciones que empiezan con presupuesto agotado;
- P3/P4: presupuesto consumido, turnos por categoría, trabajo restante;
- P5: ragdolls activos, animaciones saltadas, cosméticos apagados, nivel;
- entidades: zombis completados, `Zom`, `Ent`, `inst`, ítems;
- timestamps y flags del brazo.

`Diagnostics` no cambia el comportamiento, solo escribe. Antes de la campaña se comprueba en el banco que activarlo no mueve el 1% low más del 2%; si lo mueve, se corrige la instrumentación antes de medir.

El log `[BMPERF]` y el log del juego son contraste, no la fuente principal. `loaded again sync` no lleva tipo de entidad; `force spawning pending entity` sí. El emparejamiento es por timestamp. Los conteos del log son un mínimo.

### 5.3 Fuentes externas

- Log del servidor: líneas `BloodMoonParty` (inicio, spawns, fin), tick rate, jugadores, desconexiones.
- Log del cliente: muestras cada 30 s con `Zom`, `Ent`, `inst`, `Ply`, FPS y heap.
- Opcional: `perf stat -p <pid>` para CPU y contexto; `cpupower`/temperaturas solo para diagnosticar, nunca para decidir.
- `inst` durante la BM se acota; la retención después de la BM es **observar-only** hasta resolver el ítem de fuga del mapa. No bloquea la release.

## 6. Procedimiento por pasada

1. **Congelar:** `git rev-parse HEAD`, `sha256sum` del DLL, `config.xml`, lista y versiones de los 26 mods, save y `serverconfig.xml`. Guardar en la carpeta de la pasada.
2. **Preparar servidor:** parar, restaurar la copia del save, arrancar, verificar día 120 y ajustes. Anotar hora de arranque.
3. **Preparar cliente:** verificar flags en `config.xml`, 26 mods, `LimitFpsInGame=0`, resolución y ajustes. Anotar `[BMPERF]` del log con los flags efectivos.
4. **Calentar:** cargar, 2 min, descartar. Anotar `TimeSinceLevelLoad` y hora real.
5. **Capturar:** `pp start 60`, contadores del mod, BM, `pp stop`, contadores off. Anotar primera y última línea de la BM.
6. **Cerrar:** copiar CSV, logs, config y `medicion.md` a `mediciones/<fecha>/<brazo>/run_NN/`. Restaurar el save.
7. **Registrar:** rellenar la bitácora con jugadores, party, gamestage, muertes, desconexiones, ping, temperatura/frecuencia de CPU/GPU y cualquier anomalía.

La bitácora mínima de una pasada:

```text
fecha:
brazo: control | candidato
build: <git sha> / <sha256 DLL>
flags: P0=... P3=... P4=... P5=... Diagnostics=...
save: <copia> / día 120
servidor: vanilla / <versión> / tick rate
cliente medido: <jugador> / CPU / GPU / RAM
resolución / ajustes:
mods: <hash de la lista>
T_load / T_pp_start / T_bm_start / T_bm_end / T_pp_stop:
TimeSinceLevelLoad en cada hito:
comandos de spawn/loot:
incidencias:
```

## 7. Análisis

1. Filtrar `perf_raw_*.csv` por la ventana BM usando `TimeSinceLevelLoad(min)` y los hitos de la bitácora. Descartar los 2 primeros minutos.
2. Calcular desde los frame times filtrados: 1% low y 0,1% low (media del porcentaje más lento, en ms), p99, frame máximo, `AverageFPS`, violaciones de pacing y picos.
3. Calcular la tasa de finalización de zombis: completados por el mod / demanda de zombis. Reportar por minuto.
4. Contar sync loads por categoría y por minuto; comparar con el log como mínimo.
5. Comparar candidato vs control: mediana de las 3 pasadas; reportar cada pasada y la mediana. Si la dispersión del 1% low entre pasadas supera el 20%, añadir pasadas o declarar no concluyente.
6. Analizar a ciegas: renombrar los brazos A/B antes de calcular; descubrir el orden después.
7. Registrar el resultado en `medicion.md` y en la tabla de la release.

Fórmula de referencia para el 1% low (la misma para 0,1%):

```python
# frame_times: lista de ms de la ventana
slow = sorted(frame_times, reverse=True)
k = max(1, int(len(slow) * 0.01))          # 1% más lento
low_ms = sum(slow[:k]) / k
low_fps = 1000.0 / low_ms
```

El agregado de `pp` puede usar otra definición; se contrasta y, si difieren más del 10%, se documenta y se usa la del raw de forma consistente en todos los brazos.

## 8. Criterios de aceptación

### 8.1 Gate de release (BM real, 3 pasadas)

Se compara la configuración que se publica contra el mismo DLL con todo apagado.

| Métrica | Umbral | Fuente | Si falla |
| --- | --- | --- | --- |
| 1% low | ≥30 FPS (≤33,3 ms) | raw de la ventana | No se publica |
| 0,1% low | ≥15 FPS (≤66,7 ms) | raw de la ventana | No se publica |
| Frame máximo | ≤100 ms | raw de la ventana | No se publica; se atribuye el pico |
| `Zom` | >0 durante la BM y tasa de finalización de zombis ≥90% de la demanda | mod + log | P0 no cumple |
| Sync loads | ≤10% del baseline con P0 off | contador del mod; log como mínimo | P0 no cumple |
| `inst` | pico durante la BM ≤ pico del baseline +10% | `pp`/log | Se investiga; retención post-BM observar-only |
| Corrección | sin excepciones nuevas, sin corrupción de save, 8p estable | logs + carga del save | No se publica |
| Spawns del servidor | sin reducción de cantidad ni cadencia atribuible al mod; documentar diferencias por muertes/party | log del servidor | No se atribuye la mejora; se investiga |

Un frame >100 ms atribuido a GC o carga de nivel se documenta con `perf_spikes`; si aparece también en el control, no se atribuye a la release, pero sigue siendo un tirón para el jugador y el usuario decide explícitamente si lo acepta. No se ignora en silencio.

### 8.2 Gates por capa

| Capa | Control | Gate | Si no pasa |
| --- | --- | --- | --- |
| P0 | todo off | `Zom>0`, finalización ≥90%, sync loads ≤10%, cola drena, `inst` acotado, sin excepciones | P0 no se publica; se reabre el mapa |
| P3 | P0 on, P3 off | ninguna finalización empieza con presupuesto agotado; ≤1 overshoot/frame; p99 de `Update` y frame time del burst no empeoran >5%; 1% low no retrocede >5%; hay burst | P3 se queda off; si no hay burst, no se atribuye mejora |
| P4 | P0+P3 on, P4 off | reparto por categoría verificable; sin regresión vs P3; overhead de P4 no supera el 5%; 1% low no retrocede >5% | P4 se queda off |
| P5 | nivel anterior | +10% en 1% low FPS o -25% en picos PhysX (proxy: picos no-GC durante ragdoll en `perf_spikes`); FPS medio no -2%; `Zom` no baja; sin artefactos; integridad, root motion, muerte/ragdoll, knockdown y mods OK | Ese nivel no se publica; se baja al nivel que pase |

P5 se mide en el banco de 1 cliente + 30 zombis, 3 pasadas por nivel, como fija el ticket 08. La BM real solo valida integración y regresión, no decide el nivel. El ticket 08 habla de picos PhysX; `pp` no los etiqueta, así que se usa el proxy de picos no-GC durante ragdoll en todos los niveles y se documenta.

Las barras P3/P4/P5 de los tickets 05/06/08 se mantienen; esta tabla las integra, no las sustituye.

### 8.3 Política de fracaso

- Una capa que no mueve su contador o no supera su gate se entrega **apagada por defecto o se retira**, documentada, sin atribuirle mejora.
- La release se bloquea si P0 no pasa su gate.
- Si la BM real no alcanza el umbral absoluto, se reabre el mapa con un ticket nuevo (P1, siguiente cuello, etc.) en vez de rebajar el criterio.
- Si el baseline no reproduce la firma, no hay comparación válida: se repite o se declara no concluyente.

## 9. Riesgos de falsos positivos y negativos

| Riesgo | Efecto | Mitigación |
| --- | --- | --- |
| Variabilidad de la BM (party, gamestage, POI, muertes) | Cambia la carga entre pasadas | Misma copia, misma ruta, misma party; registrar; 3 pasadas; mediana |
| Caché y temperatura | La segunda pasada parece mejor | Calentamiento, orden alternado, registrar frecuencia/temperatura; no usar `cpupower` como gate |
| Cambio de mods o del juego | Confunde la mejora | Hashes y versiones congelados; cualquier cambio reinicia la campaña |
| Overhead de `pp` y `Diagnostics` | Se mide el observador | Mismo `pp` en todos los brazos; control de `Diagnostics` on/off; ≤2% de deriva |
| Log incompleto | Se subestiman sync loads | Contadores del mod como fuente; log como mínimo; no emparejar por tipo cuando no lo lleva |
| Servidor más rápido o más lento | El cliente no reproduce el bloqueo | Mismo servidor y misma configuración; firma del baseline; si no, banco o no concluyente |
| `Zom=0` por red o por el servidor | Se atribuye al mod algo que no es | Log del servidor: spawns y cadencia; si el servidor no spawna, no es P0 |
| `inst` por pooling | Se llama fuga sin serlo | Acotar solo durante la BM; retención observar-only |
| Métricas múltiples | Se elige la que favorece | Métrica primaria pre-registrada (1% low); el resto es secundario |
| Sesgo de expectativa | El analista ve lo que espera | Brazos A/B a ciegas; descubrir el orden después de calcular |
| Pocas pasadas | Ruido > efecto | 3 pasadas; dispersión >20% → más pasadas o no concluyente |
| Jugadores distintos | Cambia la carga y el gamestage | Mismos jugadores o misma party; registrar; no mezclar |
| Save corrupto o avanzado | Se pierde la reproducibilidad | Copia restaurada antes de cada pasada; verificar carga y día |
| Ventana mal recortada | Se incluye el pre-BM o el post | Primera/última línea `BloodMoonParty`; descartar 2 min; bitácora con hitos |

Un resultado no es causal si el baseline no reproduce la firma. Una mejora en el banco no autoriza la release si la BM real no la confirma.

## 10. Entregables y archivo

```text
mediciones/<fecha>/
  README.md                 # campaña, build, conclusiones
  <brazo>/
    run_01/
      config.xml
      perf_raw_*.csv
      perf_aggregate.csv
      perf_spikes_*.csv
      client.log
      server.log
      medicion.md           # bitácora + resultados + decisión
    run_02/
    run_03/
```

La release se decide con la mediana de las 3 pasadas y la tabla de §8. Cada `medicion.md` enlaza el ticket y el commit del build. Los CSV y logs no se editan; se copian tal cual.

## Apéndice A — Lista congelada de mods (26)

| Mod | Versión |
| --- | --- |
| Alter_Soundoverride | 1.1.0.4 |
| avos_palette | 1.0.0 |
| Bdubs_Vehicles | 3.3.0.1 |
| CK_Textures_N_Paints | 1.0.0 |
| Combat_Sandbox_FLTR | 3.4.0.300 |
| Gears | 8.0.0 |
| IGP_Classic | 3.4.0.601 |
| IGP_Resources | 3.0.6.0.0 |
| Izayo_WeaponFixes | 3.4.0.110 |
| kfearWorkstationAutoOff | 1.1.0 |
| MPLogue_Prefabs_7D2D_V3_1_1 | 3.1.1 |
| NoAugerRecoil | 1.1.0 |
| NWG_BaseElevator | 1.5 |
| OcbCustomTextures | 0.8.1.10502 |
| PaintUnlocked | 1.5.2 |
| QoL | 1.0.0 |
| Quartz | 10.0.0 |
| RFS_SevenDaysToDie_Mods_NoConsoleOnError | 0.2.4 |
| SilentTasks | 1.0.0 |
| steel_and_stone | 1.0.0 |
| steel_and_stone2 | 1.0.0 |
| steel_and_stone3 | 1.0.0 |
| Telrics_Decorations_Pack_V3 | 3.0.0.0 |
| TFP_Harmony | 1.1.0.4 |
| WraithsBackpacks | 3.3.0 |
| ZZZ_BEPoolLogger | 1.4 |

La lista sale de las líneas `Loaded Mod:` del log del 29/11. Una carpeta puede contener más de un `ModInfo`; se congelan los 26 nombres y versiones, no las 25 carpetas.

## Apéndice B — Comandos

```text
pp start 60          # captura con objetivo 60 FPS
pp stop
settime 120 21 55    # día 120, 21:55
se                   # lista clases de entidad
se 0 <entityClassName> <count>   # 1-100, alrededor del jugador local
```

- `taskset -pc 0-3 <pid>` sobre el proceso del cliente, no sobre el lanzador.
- `sha256sum` para DLL, config, save y lista de mods.
- `git rev-parse HEAD` para el build.
- `cp -a` para la copia del save; restaurar con el servidor parado.
