# Changelog

## [Unreleased]

## [1.3.3] - 2026-12-04 (48ee2f7)

### Changed

- Reducción de tráfico de red y asignaciones por bolsa recogida en BloodMoonBags: elimina el doble `SetModified`/`NotifyListeners`, busca chunks en anillos por distancia y cachea drops e ítems por mundo.

### Fixed

- Búsqueda de cofre recolector segura en BloodMoonBags: sincroniza lectura de chunks (`GetChunkSync`), omite cofres abiertos/bloqueados o chunks descargándose, acepta pilas incompletas sin huecos vacíos, reinicia cachés al cambiar de mundo y escribe `Gears/ModSettings.xml` de forma atómica.

**Full changelog:** <https://github.com/srnoob2570/7D2D-bloodmoon-perf/compare/v1.3.2...v1.3.3>

## [1.3.2] - 2026-12-04 (23619a0)

### Fixed

- Hash SHA-256 de cliente Windows (`V.3.40.10`) reconocido sin advertencia en BloodMoonBags y BloodMoonPerf, y marcado explícito del cofre recolector como modificado (`SetModified`) al guardar bolsas en BloodMoonBags.

**Full changelog:** <https://github.com/srnoob2570/7D2D-bloodmoon-perf/compare/v1.3.1...v1.3.2>

## [1.3.1] - 2026-12-04 (41a9a5d)

### Fixed

- Carga bloqueada en Windows y servidores dedicados cuando el SHA-256 de `Assembly-CSharp.dll` difería del cliente Linux en BloodMoonBags y BloodMoonPerf; ahora se registra el hash en el log sin impedir el arranque en la versión soportada.

**Full changelog:** <https://github.com/srnoob2570/7D2D-bloodmoon-perf/compare/v1.3.0...v1.3.1>

## [1.3.0] - 2026-12-04 (0c0e4e1)

### Added

- Caché por frame del frustum visual, throttling por distancia (`LodDistanceMeters`/`LodIntervalFrames`) e interfaz de configuración en Gears (`ModSettings.xml`) para BloodMoonPerf.

### Fixed

- Apertura de bolsas bloqueada cuando la mochila no tiene huecos libres (sin consumir la bolsa) y agrupación de sobrantes en un único `DroppedLootContainer` en BloodMoonBags.

**Full changelog:** <https://github.com/srnoob2570/7D2D-bloodmoon-perf/compare/v1.2.0...v1.3.0>

## [1.2.0] - 2026-12-04 (7b8267b)

### Added

- Migración única al arrancar para desactivar `Enable_IZY_Gloves` en `Gears/ModSettings.xml` en BloodMoonBags (`DisableIzyGloves`).

### Changed

- `Diagnostics` activo por defecto en BloodMoonPerf (`config.xml` y fallback de configuración).

**Full changelog:** <https://github.com/srnoob2570/7D2D-bloodmoon-perf/compare/v1.1.0...v1.2.0>

## [1.1.0] - 2026-12-04 (a7a3636)

### Added

- Despawn inmediato de cadáveres enemigos durante la Blood Moon en BloodMoonBags (`DespawnCorpsesOnBloodMoon`).

**Full changelog:** <https://github.com/srnoob2570/7D2D-bloodmoon-perf/compare/v1.0.0...v1.1.0>

## [1.0.0] - 2026-12-04 (2865b42)

### Added

- Generación del loot de bolsas zPack en servidor al abrirlas e iconos propios en `UIAtlases` para BloodMoonBags.

## 0.9.0-beta.1

Beta técnica para 7 Days to Die V3.4.0 (b10). No es 1.0.0.

### Added

- P0 `DrainReady`: drenaje con snapshot de `EntityAsyncManager.Update`; solo cliente puro.
- P3 `CompletionBudget`: presupuesto blando de 2 ms, opt-in y apagado en runtime si la cola se degrada.
- P5 niveles 1, 2, 3 y 4; nivel 2 como candidato, todos off por defecto. El nivel 3 incluye el 2; el 1 es independiente.
- `NoSyncLoad` experimental, off por defecto.
- Diagnostics CSV a 1 Hz con contadores de cola, presupuesto, cargas síncronas y visuales.
- Guardas de versión y SHA-256 de `Assembly-CSharp.dll`; el mod queda inerte si no coinciden.
- Ciclo de vida con `ModEvents`, limpieza de referencias y unpatch al cerrar.
- Scripts `build.sh`, `install.sh`, `package.sh` y `tests/smoke-load.sh`.

### Changed

- Primera beta pública; no hay una versión anterior con la que comparar.

### Fixed

- No hay fixes de una release anterior; primera beta.

### Removed

- P4/Fairness por categorías no está incluido. El elemento `Fairness` se acepta y se ignora.

### Defaults

Todos los parches y Diagnostics están off en `config.xml`. Los defaults de release se fijan después de medir.

### Límites conocidos

- Nivel 1: cadáver remoto en la última pose si se salta el ragdoll fuera de cámara.
- Nivel 2: timers de animación congelados fuera de cámara; posible salto de pose al volver.
- Nivel 4: puede romper muerte, ragdoll y levantada; solo test.
- `NoSyncLoad` puede devolver `null` en rutas de loot, proyectiles y misiones.
- Sin hot reload; reinicio para cambiar configuración.
- Sin evidencia de banco de 3 pasadas ni smoke de 1 host + 1 cliente. Esta build no publica cifras de rendimiento.
