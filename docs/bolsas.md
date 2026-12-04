# BloodMoonBags: detalle

Configuración: `BloodMoonBags/config.xml`. Raíz obligatoria: `<BloodMoonBags>`. Los cambios se leen al arrancar; no hay recarga en caliente.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonBags Radius="50" BloodMoonOnly="true" DespawnCorpsesOnBloodMoon="true" DisableIzyGloves="true" />
```

## Qué hay dentro

```
BloodMoonBags/
  ModInfo.xml
  config.xml
  BloodMoonBags.dll
  Config/
    items.xml          9 ítems de bolsa + base
    blocks.xml         cofre recolector
    recipes.xml        receta del cofre
    Localization.csv
  UIAtlases/
    ItemIconAtlas/     4 iconos zPack (amarillo, azul, rojo, dorado)
```

`Config/`, `UIAtlases/` y `BloodMoonBags.dll` son obligatorios en servidor y clientes. Si faltan en el servidor, el parche no encuentra ítem ni cofre y las bolsas caen como vanilla; si faltan en un cliente, `NetPackageManager` rechazará la conexión por discrepancia de `NetPackage` o no cargarán los ítems/iconos.

## Cómo funciona

El servidor intercepta `Entity.DropBagServer` justo antes de crear la entidad bolsa. Si la clase del zombi es zPack y hay un cofre con hueco en el radio, elige la variante con la misma ponderación que el vanilla (una sola tirada; con una única variante no consume RNG) y guarda un ítem en el cofre. Si algo falla, deja pasar el método vanilla.

Al abrir una bolsa (`ItemActionOpenLootBundle.ExecuteInstantAction`), el parche intercepta los ítems `bmpBag*` y delega la generación del loot al servidor (`NetPackageOpenBagRequest` / `NetPackageOpenBagResponse`, o ejecución directa si es host/singleplayer). Si la mochila no tiene al menos un slot vacío, la apertura se bloquea sin consumir la bolsa y avisa al jugador; en caso contrario, el servidor mapea el índice fijo de la bolsa (`0..8`) a su lista `zPack*`, dispara `onSelfOpenLootContainer` / `onSelfLootContainer` y `BuffActions`, y llama a `LootContainer.Spawn` con `ignoreLootAbundance = false`, `useUnmodifiedLootstage`, `GetHighestPartyLootStage(0, 0)`, etiquetas de la entidad bolsa y todos los buffs, perks, libros y equipo sincronizados del jugador. Los ítems resultantes se añaden al inventario del jugador; si alguno de esa tirada no cabe, el sobrante se agrupa en un único `DroppedLootContainer` frente al jugador en lugar de soltar ítems sueltos.

Si `DespawnCorpsesOnBloodMoon="true"`, un `Postfix` en `EntityAlive.OnEntityDeath` marca los enemigos (`EntityEnemy`) para descarga inmediata (`Disintegrate` + `MarkToUnload`) solo en servidor y solo cuando `BloodMoonActive` es `true`, después de otorgar muerte/eventos/bolsas.

Si `DisableIzyGloves="true"` y están cargados `Gears` y `Combat_Sandbox_FLTR`, en `InitMod` (antes de `ModEvents.GameAwake`) migra una sola vez `Gears/ModSettings.xml` fijando `Combat_Sandbox_FLTR.WeaponPackSettings.GlovesCategory.Enable_IZY_Gloves="Off"` y deja el marcador `.bmb_izy_gloves_migrated` en la carpeta `Gears` del usuario para no sobrescribir cambios posteriores.

## Validación y fallos

- Archivo ausente: defaults (radio 50, solo BM, despawn BM) + warning; el mod sigue.
- XML mal formado, raíz distinta de `BloodMoonBags` o valor no parseable: error; no se instala el parche.
- Atributo desconocido: warning; se ignora.
- Bloque `bmpBagCollectorChest` ausente: error una vez en el log y bolsas vanilla.
- Ítems `bmpBag*` ausentes: error una vez y bolsas vanilla.
- Cofre lleno o fuera de radio: bolsa vanilla.

## Cofre

`bmpBagCollectorChest` usa la lista `playerWoodWritableStorage` (`count=0`), así que nunca genera loot propio ni se resetea. Se fabrica con 20 de madera y se rompe como el crate de madera.

## Reparto

No hay reparto automático. Cada jugador abre las bolsas que quiera del cofre; el conteo es manual. Abrir una pila consume una unidad.
