# BloodMoonBags: detalle

Configuración: `BloodMoonBags/config.xml`. Raíz obligatoria: `<BloodMoonBags>`. Los cambios se leen al arrancar; no hay recarga en caliente.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<BloodMoonBags Radius="50" BloodMoonOnly="true" />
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
```

`Config/` es obligatorio en servidor y clientes. Si falta en el servidor, el parche no encuentra ítem ni cofre y las bolsas caen como vanilla; si falta en un cliente, ese cliente no ve los ítems ni el cofre.

## Cómo funciona

El servidor intercepta `Entity.DropBagServer` justo antes de crear la entidad bolsa. Si la clase del zombi es zPack y hay un cofre con hueco en el radio, elige la variante con la misma ponderación que el vanilla (una sola tirada; con una única variante no consume RNG) y guarda un ítem en el cofre. Si algo falla, deja pasar el método vanilla.

El ítem usa la acción `OpenLootBundle` vanilla. Al abrirlo se genera el loot de la lista zPack con el loot stage del jugador; no hay datos de loot guardados en el ítem.

## Validación y fallos

- Archivo ausente: defaults (radio 50, solo BM) + warning; el mod sigue.
- XML mal formado, raíz distinta de `BloodMoonBags` o valor no parseable: error; no se instala el parche.
- Atributo desconocido: warning; se ignora.
- Bloque `bmpBagCollectorChest` ausente: error una vez en el log y bolsas vanilla.
- Ítems `bmpBag*` ausentes: error una vez y bolsas vanilla.
- Cofre lleno o fuera de radio: bolsa vanilla.

## Cofre

`bmpBagCollectorChest` usa la lista `playerWoodWritableStorage` (`count=0`), así que nunca genera loot propio ni se resetea. Se fabrica con 20 de madera y se rompe como el crate de madera.

## Reparto

No hay reparto automático. Cada jugador abre las bolsas que quiera del cofre; el conteo es manual. Abrir una pila consume una unidad.
