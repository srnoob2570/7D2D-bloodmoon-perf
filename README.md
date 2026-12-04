# BloodMoonPerf

Este repositorio contiene **dos mods independientes** para **7 Days to Die V3.4.0 (b10)**:

- **BloodMoonPerf** (cliente, beta): reduce el coste de crear entidades y de animar zombis durante la Blood Moon.
- **BloodMoonBags** (servidor, 1.0.0): convierte las bolsas zPack de la Luna de Sangre en un ítem apilable recogido por un cofre cercano. Tiene su propio README en [README-bolsas.md](README-bolsas.md).

Se instalan por separado. El resto de este documento describe `BloodMoonPerf`.

Estado: **0.9.0-beta.1**. Es una beta técnica; no es 1.0.0 y todavía no tiene evidencia de banco de 3 pasadas. No se publican cifras de rendimiento sin medirlas.

## Qué hace

- **P0 DrainReady (cola de entidades).** Sustituye el drenaje FIFO de `EntityAsyncManager.Update` por una pasada con snapshot: los handles listos se completan sin que uno no listo bloquee a los demás. Solo se activa en cliente puro; en host, single-player y dedicado queda inerte.
- **NoSyncLoad (experimental, off).** Evita que `World.GetEntity` fuerce la carga síncrona de un handle pendiente. Puede devolver `null` mientras la entidad no está lista; por eso no es default.
- **CompletionBudget (experimental, off).** Presupuesto blando de 2 ms por pasada de cola. Requiere DrainReady. Sin NoSyncLoad, `EnsureEntity` puede completar fuera del presupuesto y la sesión queda marcada como parcial.
- **P5 Visual.** Niveles 1-4 de animación/ragdoll fuera de cámara. El candidato a default es el nivel 2; en esta build el default es 0. Los niveles 1, 3 y 4 son experimentales y el 4 es solo de test. Los niveles no son acumulativos salvo el 3, que incluye el 2; el 1 (ragdoll) es independiente y no se combina con el 2 en esta beta.
- **Diagnostics.** CSV a 1 Hz con cola, completados, presupuesto, cargas síncronas y contadores visuales. Activo por defecto.

P4/Fairness (reparto por categorías) **no está incluido** en 0.9.0-beta.1. El elemento de configuración existe pero se ignora.

## Requisitos

- 7 Days to Die **V3.4.0 (b10)**, Linux o Windows, cliente Mono.
- Harmony que ya incluye el juego (`0_TFP_Harmony`); no se empaqueta `0Harmony.dll`.
- EAC **desactivado** en el cliente. Con EAC activo, el juego no carga el mod.
- Copia de seguridad del save antes de probar cualquier mod.

El mod comprueba la versión (`V.3.40.10`) y las firmas de los métodos al arrancar. Si no coinciden, se queda inerte y lo escribe en el log; también registra el SHA-256 de `Assembly-CSharp.dll` para diagnóstico (en Windows y dedicados emite un aviso si difiere del de referencia Linux, sin bloquear el arranque).

## Instalación

Copia la carpeta `BloodMoonPerf` (con `ModInfo.xml`, `config.xml` y `BloodMoonPerf.dll`) en:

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

`install.sh` copia esos archivos (y los de `BloodMoonBags`) y no borra otros mods. Reinicia el juego; no hay recarga en caliente. Detalle: [docs/instalacion.md](docs/instalacion.md).

Para dedicado, la cola y los visuales quedan inertes. Las bolsas son otro mod (`BloodMoonBags`): mira [README-bolsas.md](README-bolsas.md).

## Configuración

Si tienes **`Gears`** instalado, puedes configurar todo desde la interfaz del juego en **`MODS` → `BloodMoonPerf`** (`ModSettings.xml`). Si cambias `DrainReady`, `NoSyncLoad`, `CompletionBudget`, `Visual Level` o `Diagnostics`, reinicia el juego para aplicar los parches; `BudgetMilliseconds`, `LodDistanceMeters` y `LodIntervalFrames` se actualizan también al cargar partida.

Sin `Gears` (o como base cuando no has guardado ajustes en `Gears`), se lee `BloodMoonPerf/config.xml` (requiere reiniciar):

```xml
<BloodMoonPerf>
  <Queue DrainReady="false" NoSyncLoad="false" />
  <CompletionBudget Enabled="false" BudgetMilliseconds="2.0" />
  <Fairness Enabled="false" />
  <Visual Level="0" AllowTestMode="false" LodDistanceMeters="0" LodIntervalFrames="2" />
  <Diagnostics Enabled="true" IntervalSeconds="1.0" />
</BloodMoonPerf>
```

Esta build de desarrollo trae los parches de cola y visuales off, con Diagnostics activo por defecto para recoger métricas desde la primera prueba. Los defaults de una release se fijan después del banco; no se activan optimizaciones no medidas.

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

El script usa `mcs` y las DLL del juego; no hay `.csproj`. Sin argumentos compila ambos mods (`BloodMoonPerf/BloodMoonPerf.dll` y `BloodMoonBags/BloodMoonBags.dll`); también acepta el nombre del mod (`scripts/build.sh BloodMoonBags`). Para empaquetar las releases (actualmente solo `BloodMoonBags`):

```bash
scripts/package.sh
```

Genera `dist/BloodMoonBags-1.1.0.zip` y `dist/SHA256SUMS.txt` usando la versión de `BloodMoonBags/ModInfo.xml`.

Prueba de carga y fail-closed (requiere el juego y `mcs`):

```bash
tests/smoke-load.sh
```

Comprueba config ausente, XML roto, defaults y la instalación de parches de cada mod por separado (o pasa `BloodMoonBags` para probar solo las bolsas). No sustituye el smoke de Blood Moon con host y cliente.

### Publicar una release

Por ahora las releases publican únicamente `BloodMoonBags`; la etiqueta `vX.Y.Z` coincide con la versión de `BloodMoonBags/ModInfo.xml` y `src/BloodMoonBags/BloodMoonBagsMod.cs`.

```bash
scripts/release-wizard.sh
```

El wizard actualiza la versión de `BloodMoonBags`, compila, empaqueta, corre el smoke, crea el commit `chore(release)`, la etiqueta `vX.Y.Z`, la rama `release/vX.Y.Z` y publica en GitHub `BloodMoonBags-X.Y.Z.zip` y `SHA256SUMS.txt`.

- `--check` valida y muestra la propuesta sin escribir.
- `--version 1.2.0` fija la versión.
- `--yes --version 1.2.0` no pide confirmación.

## Límites conocidos

- Solo cliente puro para la cola y la animación remota. En host/SP la cola queda inerte; el nivel 3 puede aplicar a zombis locales.
- NoSyncLoad tiene riesgo de `null` en rutas de loot, proyectiles y misiones; está off.
- El nivel 1 deja el cadáver en la última pose si se salta el ragdoll fuera de cámara; el cadáver desaparece con el despawn.
- El nivel 2 congela timers de animación mientras el zombi está fuera de cámara; al volver puede haber un salto de pose.
- El nivel 4 desactiva Animator y puede romper muerte, ragdoll y levantada; es solo de test.
- El mod está atado a la build b10 (`V.3.40.10`). Un update del juego requiere revisar versión y firmas.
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

Borra `Mods/BloodMoonPerf` y reinicia. El save no se toca. Para las bolsas, borra también `Mods/BloodMoonBags` si lo tenías.

## Licencia

MIT. Ver [LICENSE](LICENSE).
