# Configuración

Archivo: `BloodMoonPerf/config.xml`. Raíz obligatoria: `<BloodMoonPerf>`. Los cambios se leen al arrancar; **no hay recarga en caliente**.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonPerf>
  <Queue DrainReady="false" NoSyncLoad="false" />
  <CompletionBudget Enabled="false" BudgetMilliseconds="2.0" />
  <Fairness Enabled="false" />
  <Visual Level="0" AllowTestMode="false" />
  <Diagnostics Enabled="false" IntervalSeconds="1.0" />
  <Bags Enabled="false" Radius="50" BloodMoonOnly="true" />
</BloodMoonPerf>
```

La build de desarrollo trae todo off. Los defaults de release se fijan después del banco; no se activa una función sin evidencia.

## Queue

| Atributo | Default | Qué hace |
| --- | --- | --- |
| `DrainReady` | `false` | P0 seguro. Sustituye el drenaje FIFO de `EntityAsyncManager.Update` por una pasada con snapshot. Solo cliente puro; host/SP/dedicado inerte. |
| `NoSyncLoad` | `false` | Experimental. `World.GetEntity` deja de forzar la carga síncrona; si el handle no está listo, puede devolver `null`. Riesgo en loot, proyectiles y misiones. |

`NoSyncLoad` sin `DrainReady` es una combinación no recomendada: la cola vanilla puede quedarse bloqueada. El mod avisa en el log, pero no la impide.

## CompletionBudget

| Atributo | Default | Rango | Qué hace |
| --- | --- | --- | --- |
| `Enabled` | `false` | bool | P3. Presupuesto blando por pasada de cola. Requiere `Queue.DrainReady=true`; si no, se apaga con warning. |
| `BudgetMilliseconds` | `2.0` | 0.5-5.0 | Tiempo objetivo antes de cada `TryComplete`. Un `CompleteEntity` individual puede excederlo; no se interrumpe. Fuera de rango usa 2.0. |

Sin `NoSyncLoad`, `EnsureEntity` puede completar fuera del presupuesto; el CSV marca `p3_partial=true`. Si la cola supera 512 durante 5 s con budget stops, P3 se apaga en runtime y DrainReady sigue.

## Fairness

`Fairness.Enabled` existe por compatibilidad, pero **P4 no está incluido** en 0.9.0-beta.1. Se ignora con un warning. No hay reparto por categorías ni garantía de 5 frames.

## Visual

| Atributo | Default | Qué hace |
| --- | --- | --- |
| `Level` | `0` | 0 off; 1 ragdoll remoto fuera de cámara; 2 animación remota fuera de cámara; 3 nivel 2 + cosmético local; 4 test de techo. |
| `AllowTestMode` | `false` | Obligatorio para `Level=4`. Si falta, el nivel se fuerza a 0 con error. |

- **Nivel 1:** salta `StartRagdoll` solo en zombis remotos muertos y fuera de cámara. El cadáver queda en la última pose hasta el despawn. No toca knockdowns vivos ni ragdolls locales.
- **Nivel 2:** salta `AvatarZombieController.Update` en remotos fuera de cámara. Mantiene `LateUpdate` (muerte/levantada/partículas). Al volver a cámara, el siguiente `Update` reanuda; puede haber salto de pose. Reafirma `CullUpdateTransforms` tras un knockdown; nunca usa `CullCompletely`.
- **Nivel 3:** nivel 2 + `EModelBase.LateUpdate` para zombis locales fuera de cámara, sin ragdoll ni blending. Es la palanca de host/SP.
- **Nivel 4:** desactiva `Animator` y salta `Update`/`LateUpdate` en remotos. Puede romper muerte, ragdoll y levantada. Solo test; reinicia para restaurar.

Los niveles no son acumulativos salvo el 3, que incluye el 2. El nivel 1 es independiente: no hay un nivel que combine ragdoll y animación a la vez. Es una limitación de esta beta.

La visibilidad usa el frustum de `EntityPlayerLocal.playerCamera` con un cubo conservador de 6 m. Si no hay cámara o el cálculo falla, trata la entidad como visible. Tras 10 errores visuales, el nivel se apaga en runtime.

## Diagnostics

| Atributo | Default | Rango | Qué hace |
| --- | --- | --- | --- |
| `Enabled` | `false` | bool | Escribe CSV a 1 Hz y añade Q6/Q7. Si no puede crear el archivo, se apaga con warning. |
| `IntervalSeconds` | `1.0` | 0.5-60 | Frecuencia de fila. Fuera de rango usa 1.0. |

Archivo: `BloodMoonPerf/diagnostics/BloodMoonPerf-yyyyMMdd-HHmmss.csv`. Cabecera exacta (una sola línea):

```
timestamp_utc,frame,mod_version,game_version,dedicated,world_remote,p0_drain,p0_nosync,p3_enabled,p3_partial,p3_budget_ms,p4_enabled,p5_level,p5_test,queue_depth,map_depth,completed_interval,completed_total,skipped_interval,budget_stops_interval,sync_loads_interval,sync_load_total,sync_load_ms_interval,complete_p50_ms,complete_p99_ms,complete_max_ms,exceptions_total,pending_null,reentrant_skips,p3_disabled,ragdolls_skipped_interval,anim_updates_skipped_interval,late_updates_skipped_interval,test_animators_disabled,visual_errors
```

`p4_enabled` siempre es `false` en esta beta. `p50/p99` usan una ventana de 1024 intentos de `TryComplete`; `max` es del intervalo. `p3_enabled` refleja el estado real (config y apagado runtime). `p3_disabled` indica apagado runtime.

## Bags

Convierte la bolsa zPack de un zombi en un ítem apilable que se guarda en el cofre `bmpBagCollectorChest` más cercano. El ítem solo representa la bolsa: al usar "Abrir" se genera el loot vanilla de la lista zPack. No hay reparto automático; se reparte por conteo manual.

| Atributo | Default | Rango | Qué hace |
| --- | --- | --- | --- |
| `Enabled` | `false` | bool | Activa la conversión y la recolección. El parche corre en host, single-player y dedicado; en cliente puro no hace nada. |
| `Radius` | `50` | 1-100 | Distancia máxima en metros entre el punto de muerte y el cofre. Fuera de rango usa 50. |
| `BloodMoonOnly` | `true` | bool | Solo convierte durante la Luna de Sangre. Si es `false`, cualquier bolsa zPack va al cofre. |

- Se necesitan los 9 ítems y el bloque en el servidor **y** en todos los clientes: el servidor no envía XML ni modelos.
- Si no hay cofre dentro del radio, está lleno o falta el ítem/bloque, la bolsa cae como entidad vanilla; no se pierde loot.
- Un cofre en un chunk descargado no se detecta aunque esté dentro del radio.
- El loot se genera en el cliente que abre el ítem, igual que los bundles vanilla; el servidor no lo valida.
- Abrir una pila consume solo la unidad abierta.

## Validación y fallos

- Archivo ausente: defaults (todo off) + warning; el mod sigue.
- XML mal formado, raíz distinta de `BloodMoonPerf` o booleano no parseable: error; no se instala ningún parche.
- Atributo opcional ausente: default.
- Elemento o atributo desconocido: warning; se ignora.
- Elemento duplicado: se usa el primero + warning.
- `CompletionBudget` sin `DrainReady`: se apaga.
- `Level=4` sin `AllowTestMode`: level 0 + error.
- `Fairness=true`: warning; se ignora.
- `Visual` con método requerido ausente: nivel off + error; las demás funciones siguen.
- `Diagnostics` sin permisos de escritura: off + warning.
- `Bags.Enabled=true` sin el bloque `bmpBagCollectorChest` cargado: error una vez en el log y se usan bolsas vanilla.
- `Bags.Enabled=true` sin los ítems `bmpBag*`: error una vez y se usan bolsas vanilla.

No se escribe ni se recarga el archivo. Reinicia el juego para aplicar cambios.

## Ejemplos

Cliente seguro, sin funciones activas:

```xml
<Queue DrainReady="false" NoSyncLoad="false" />
<CompletionBudget Enabled="false" />
<Visual Level="0" />
<Diagnostics Enabled="false" />
```

Laboratorio de cola (solo con evidencia y save restaurado):

```xml
<Queue DrainReady="true" NoSyncLoad="true" />
<CompletionBudget Enabled="true" BudgetMilliseconds="2.0" />
<Visual Level="0" />
<Diagnostics Enabled="true" IntervalSeconds="1.0" />
```

No uses el ejemplo de laboratorio en una release pública ni con un save que no puedas restaurar.
