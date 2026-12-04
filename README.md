# BloodMoonPerf

Mod para **7 Days to Die V3.4.0 (b10)** que reduce el coste de crear entidades y de animar zombis durante la Blood Moon, y que puede convertir las bolsas de zombi en un ítem apilable recogido por un cofre cercano. La cola y los visuales son de cliente; las bolsas corren en servidor (host, single-player y dedicado).

Estado: **0.9.0-beta.1**. Es una beta técnica; no es 1.0.0 y todavía no tiene evidencia de banco de 3 pasadas. No se publican cifras de rendimiento sin medirlas.

## Qué hace

- **P0 DrainReady (cola de entidades).** Sustituye el drenaje FIFO de `EntityAsyncManager.Update` por una pasada con snapshot: los handles listos se completan sin que uno no listo bloquee a los demás. Solo se activa en cliente puro; en host, single-player y dedicado queda inerte.
- **NoSyncLoad (experimental, off).** Evita que `World.GetEntity` fuerce la carga síncrona de un handle pendiente. Puede devolver `null` mientras la entidad no está lista; por eso no es default.
- **CompletionBudget (experimental, off).** Presupuesto blando de 2 ms por pasada de cola. Requiere DrainReady. Sin NoSyncLoad, `EnsureEntity` puede completar fuera del presupuesto y la sesión queda marcada como parcial.
- **P5 Visual.** Niveles 1-4 de animación/ragdoll fuera de cámara. El candidato a default es el nivel 2; en esta build el default es 0. Los niveles 1, 3 y 4 son experimentales y el 4 es solo de test. Los niveles no son acumulativos salvo el 3, que incluye el 2; el 1 (ragdoll) es independiente y no se combina con el 2 en esta beta.
- **Diagnostics.** CSV a 1 Hz con cola, completados, presupuesto, cargas síncronas y contadores visuales. Off por defecto.
- **Bags (servidor, off).** Durante la Luna de Sangre, la bolsa zPack de un zombi se convierte en un ítem apilable guardado en el cofre `bmpBagCollectorChest` más cercano (radio configurable). El ítem "Abrir" genera el loot vanilla de la lista zPack. Sin reparto automático: se reparte contando bolsas.

P4/Fairness (reparto por categorías) **no está incluido** en 0.9.0-beta.1. El elemento de configuración existe pero se ignora.

## Requisitos

- 7 Days to Die **V3.4.0 (b10)**, Linux o Windows, cliente Mono.
- Harmony que ya incluye el juego (`0_TFP_Harmony`); no se empaqueta `0Harmony.dll`.
- EAC **desactivado** en el cliente. Con EAC activo, el juego no carga el mod.
- Copia de seguridad del save antes de probar cualquier mod.

El mod comprueba la versión y el SHA-256 de `Assembly-CSharp.dll` al arrancar. Si no coinciden, se queda inerte y lo escribe en el log; no intenta parchear otra build.

## Instalación

Copia la carpeta `BloodMoonPerf` (con `ModInfo.xml`, `config.xml`, `BloodMoonPerf.dll` y `Config/` con los XML de ítems, bloque, receta y localización) en:

```
~/.local/share/7DaysToDie/Mods/BloodMoonPerf
```

En Windows:

```
%APPDATA%\7DaysToDie\Mods\BloodMoonPerf
```

También puedes usar:

```bash
scripts/build.sh
scripts/install.sh
```

`install.sh` copia esos archivos y `Config/`, y no borra otros mods. Reinicia el juego; no hay recarga en caliente. Detalle: [docs/instalacion.md](docs/instalacion.md).

Para dedicado, la cola y los visuales quedan inertes; si activas `Bags`, el parche de servidor sí se instala. La carpeta va en `<juego>/Mods/BloodMoonPerf` o en el `Mods` del `-UserDataFolder`.

## Configuración

`BloodMoonPerf/config.xml`. Los cambios requieren reiniciar.

```xml
<BloodMoonPerf>
  <Queue DrainReady="false" NoSyncLoad="false" />
  <CompletionBudget Enabled="false" BudgetMilliseconds="2.0" />
  <Fairness Enabled="false" />
  <Visual Level="0" AllowTestMode="false" />
  <Diagnostics Enabled="false" IntervalSeconds="1.0" />
  <Bags Enabled="false" Radius="50" BloodMoonOnly="true" />
</BloodMoonPerf>
```

Esta build de desarrollo trae todo off. Los defaults de una release se fijan después del banco; no se activan funciones no medidas.

Detalle de cada opción, dependencias y rangos: [docs/configuracion.md](docs/configuracion.md).

## Diagnóstico

Con `Diagnostics Enabled="true"`, el mod crea:

```
BloodMoonPerf/diagnostics/BloodMoonPerf-yyyyMMdd-HHmmss.csv
```

Una fila por segundo. Si no puede crear el archivo, desactiva Diagnostics y avisa en el log. No escribe nada en el save.

## Construir desde fuente

```bash
GAME="$HOME/.local/share/Steam/steamapps/common/7 Days To Die" scripts/build.sh
```

El script usa `mcs` y las DLL del juego; no hay `.csproj`. La salida es `BloodMoonPerf/BloodMoonPerf.dll`. Para empaquetar:

```bash
scripts/package.sh
```

Genera `dist/BloodMoonPerf-0.9.0-beta.1.zip` y `dist/SHA256SUMS.txt`.

Prueba de carga y fail-closed (requiere el juego y `mcs`):

```bash
tests/smoke-load.sh
```

Comprueba config ausente, XML roto, defaults, valores fuera de rango y la instalación de parches en un cliente headless. No sustituye el smoke de Blood Moon con host y cliente.

## Límites conocidos

- Solo cliente puro para la cola y la animación remota. En host/SP la cola queda inerte; el nivel 3 puede aplicar a zombis locales.
- Bags necesita el mod (XML incluido) en servidor y clientes. El loot se genera en el cliente que abre; el servidor no lo valida.
- Bags no encuentra cofres en chunks descargados y cae a la bolsa vanilla si el cofre está lleno, falta o está fuera de radio.
- NoSyncLoad tiene riesgo de `null` en rutas de loot, proyectiles y misiones; está off.
- El nivel 1 deja el cadáver en la última pose si se salta el ragdoll fuera de cámara; el cadáver desaparece con el despawn.
- El nivel 2 congela timers de animación mientras el zombi está fuera de cámara; al volver puede haber un salto de pose.
- El nivel 4 desactiva Animator y puede romper muerte, ragdoll y levantada; es solo de test.
- El mod está atado a la build b10. Un update del juego requiere revisar firmas y hash.
- Puede coincidir con otros mods que parcheen `EntityAsyncManager`, `EModelBase` o `AvatarZombieController`; probar con la lista real y documentar conflictos.
- Sin banco de 3 pasadas no hay claim de FPS. Un banco de 1 cliente no es el gate de 7-8 jugadores.

## Cómo reportar

Abre un issue en <https://github.com/srnoob2570/7D2D-bloodmoon-perf/issues> con:

- versión del mod y del juego;
- SHA-256 de `Assembly-CSharp.dll` si lo tienes;
- rol (cliente, host o dedicado);
- `config.xml` y las líneas `[BMP]` del log.

No adjuntes saves, credenciales ni datos personales.

## Desinstalar

Borra `Mods/BloodMoonPerf` y reinicia. El save no se toca. Para volver atrás, restaura la copia de seguridad.

## Licencia

MIT. Ver [LICENSE](LICENSE).
