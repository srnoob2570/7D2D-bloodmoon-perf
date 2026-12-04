# Plan: separar las bolsas en su propio mod

**Estado:** implementado.
**Juego:** 7 Days to Die b10 (`V.3.40.10`).

## Objetivo

El feature de bolsas ya está listo para desplegarse, pero la cola y los visuales
siguen en beta. Se separa en dos mods independientes que pueden instalarse por
separado: `BloodMoonPerf` (cliente, beta) y `BloodMoonBags` (servidor, 1.0.0).
Las bolsas pasan a apilarse hasta 999.

## Estructura

```
src/BloodMoonPerf/   BloodMoonPerfMod, Config, Diagnostics, QueuePatches, Visibility, VisualPatches
src/BloodMoonBags/   BloodMoonBagsMod, BagsConfig, BagPatches
BloodMoonPerf/       ModInfo, config, DLL
BloodMoonBags/       ModInfo, config, DLL, Config/ (items, blocks, recipes, Localization)
```

- `BloodMoonBags` no comparte código con `BloodMoonPerf`: cada DLL se compila solo
  con su carpeta de `src/`. Así se puede desplegar o retirar sin afectar al otro.
- El prefijo de log de bolsas pasa de `[BMP]` a `[BMB]`.
- `BloodMoonBags` no tiene flag `Enabled`: instalarlo y que el servidor cargue el
  parche es la activación. Solo `Radius` y `BloodMoonOnly` se configuran.
- `Stacknumber` de las bolsas: 999.

## Scripts

- `build.sh` compila los dos mods (`BloodMoonPerf.dll` y `BloodMoonBags.dll`).
- `install.sh` instala los dos.
- `package.sh` empaqueta solo `BloodMoonBags` como release 1.0.0, con su README y
  `docs/bolsas.md`; `BloodMoonPerf` sigue siendo fuente/beta.
- `smoke-load.sh` prueba los dos mods por separado.

## Fuera de alcance

- Cambiar el comportamiento interno de la cola o los visuales.
- Publicar `BloodMoonPerf` como release.
- Reparto automático de bolsas.
