# Plan: bolsas de zombi como ítem y cofre recolector

**Estado:** aprobado con cambios (radio 50 m, ítem solo drop, bolsas apilables).
**Juego:** 7 Days to Die b10 (`V.3.40.10`).
**Fuente de API:** `references/Assembly-CSharp-src/`.

## Objetivo

Durante la Luna de Sangre, la bolsa zPack que soltaría un zombi se convierte en un
ítem apilable que aparece automáticamente en un cofre cercano. El ítem representa
solo la bolsa: al usar la acción "Abrir" se genera el loot con la función vanilla de
las bolsas. El reparto entre jugadores es por conteo manual de bolsas; no hay
reparto automático.

## Alcance

- 9 ítems, uno por lista zPack (`zPackReg`, `zPackNurse`, `zPackLab`, `zPackUtility`,
  `zPackSoldier`, `zPackThug`, `zPackStrong`, `zPackBoss`, `zPackPlague`).
  Apilables (`Stacknumber=20`). Abrir una pila consume una unidad: la acción vanilla
  descuenta `1` del stack de la UI y ejecuta con un stack nuevo de `1`, sin doble
  consumo.
- 1 bloque de cofre dedicado y su receta. El ítem bolsa **no** se fabrica: solo sale
  de zombis zPack.
- 1 parche de servidor (Harmony prefix) en `Entity.DropBagServer` (`Entity.cs:3272`).
- Sección `<Bags>` en `config.xml`.
- Funciona en host, single-player y dedicado. Queue/Visual/Diagnostics siguen
  siendo solo de cliente.

**Fuera de alcance:** reparto automático o equitativo, atribución por jugador,
serializar el loot dentro del ítem, tocar la mochila de muerte del jugador,
airdrops, vehículos ni `GameManager.DropContentInLootContainerServer`.

## Cómo funciona

1. `DropBagServer` solo se ejecuta en servidor y solo llega a la rama zPack cuando
   `lootDropProb != 0`; la probabilidad ya se tiró antes de llamarlo
   (`EntityAlive.dropItemOnDeath`, `EntityAlive.cs:5640`).
2. El prefix comprueba, en este orden: feature activa → `__instance is EntityAlive`
   → `lootDropProb != 0` → `EntityClass.list[entityClass]` con `lootDrops != null`
   → BM activa si `BloodMoonOnly` (la rama zPack es exactamente esa combinación;
   mochilas, airdrops y vehículos no la cumplen).
3. Busca el cofre `bmpBagCollectorChest` más cercano con hueco, a ≤ `Radius`
   metros (distancia 3D desde el punto de muerte), iterando solo chunks cargados
   (`world.ChunkCache.chunks.dict` + `chunk.GetTileEntities().list`; nunca
   `GetChunkSync`). Se compara `TileEntityComposite.TeData.Block.blockID` y se toma
   `GetFeature<TEFeatureStorage>()`.
4. Solo si hay cofre con hueco, consume el RNG igual que vanilla
   (`EntityClass.LootDropPick(rand)`) y mapea la clase elegida
   (`EntityLootContainerRegular` → `bmpBagReg`, etc.) al ítem.
5. `TEFeatureStorage.ItemGrid.AddItem(new ItemStack(ItemClass.GetItem(nombre), 1))`
   apila y deja el hueco; `storage.Parent.NotifyListeners()` refresca a quien tenga
   el cofre abierto. Devuelve `false` para saltar la creación de la entidad bolsa.
6. Si no hay cofre, está lleno, el ítem o el bloque no existen, o salta una
   excepción: devuelve `true` y se ejecuta la rama vanilla sin cambios (cae la bolsa
   de siempre; no se pierde loot).

El cofre usa la lista `playerWoodWritableStorage` (`count="0"`), así que nunca
genera loot propio y no participa en el respawn de contenedores.

## Piezas

### XML (`BloodMoonPerf/Config/`)

- `items.xml`: un ítem base `bmpBagMaster` (icono `bodyBagYellow`, `HoldType=45`,
  malla de saco de los bundles, `Material=Mmetal`, `Weight=0`, `Stacknumber=20`,
  `SellableToTrader=false`, `CreativeMode=None`) y 9 hijos por `Extends` con
  `Action0` → `Class=OpenLootBundle`, `Delay=0`, `LootList` correspondiente.
  Se reutiliza la acción vanilla, así que la UI muestra "Abrir" en inventario,
  toolbelt y cofre sin parchear la interfaz.
- `blocks.xml`: `bmpBagCollectorChest`, definición completa copiada de
  `cntWoodWritableCrate` (no `Extends`, para no heredar `UpgradeBlock` ni
  `DowngradeBlock` que lo convertirían en un crate normal). Misma malla
  `woodWritableCratePrefab.prefab`, `MaxDamage=500`, `RepairItems resourceWood 10`,
  drops y `TEFeatureStorage.LootList=playerWoodWritableStorage`.
- `recipes.xml`: receta `bmpBagCollectorChest`, tag `packMuleCrafting`
  (20 `resourceWood`), junto a los demás crates.
- `Localization.csv`: nombre y descripción de los 9 ítems y del cofre, columnas
  `english` y `spanish`.

### C#

- `src/BagPatches.cs`: parche y búsqueda del cofre. Expone
  `Install(Harmony, Config)` y `Collected` para el resumen de shutdown.
- `src/Config.cs`: campos `BagsEnabled`, `BagsRadius`, `BagsBloodMoonOnly`,
  sección `Bags` en `WarnUnknown` y validación `Radius` 1-100.
- `src/BloodMoonPerfMod.cs`: instalar el parche **antes** del retorno de dedicado;
  Harmony se crea si hay cualquier parche de cliente o de servidor. Línea de log
  `[BMP] parches bolsas=N cola=… visuales=… diagnostico=…` (el prefijo actual del
  smoke se conserva). El resumen de shutdown añade `bolsas_recogidas=N`.

### Scripts y docs

- `scripts/install.sh` y `scripts/package.sh`: copiar `BloodMoonPerf/Config/`.
- `tests/smoke-load.sh`: caso `bags-dedicated` con `Bags.Enabled=true` que espera
  `[BMP] parches bolsas=1`; el caso `defaults` sigue esperando `[BMP] rol=dedicado`.
- `ModInfo.xml`, `README.md`, `docs/configuracion.md`, `docs/instalacion.md`:
  alcance servidor, requisito de instalar el mod en servidor **y** clientes, y
  sección `Bags`.

## Configuración

```xml
<Bags Enabled="false" Radius="50" BloodMoonOnly="true" />
```

| Atributo | Default | Rango | Qué hace |
| --- | --- | --- | --- |
| `Enabled` | `false` | bool | Activa la conversión de bolsas zPack en ítem y la recolección. |
| `Radius` | `50` | 1-100 | Distancia máxima en metros entre el punto de muerte y el cofre. |
| `BloodMoonOnly` | `true` | bool | Solo convierte durante la Luna de Sangre; si `false`, siempre. |

## Límites conocidos (se documentan)

- El loot se genera en el cliente que abre la bolsa, igual que los bundles vanilla
  (`ItemActionOpenLootBundle.ExecuteInstantAction`); el servidor no lo valida.
- Un cofre en un chunk descargado no se encuentra aunque esté dentro del radio.
- En multijugador el mod (XML incluido) debe estar en servidor y en todos los
  clientes; el servidor no envía bloques ni ítems.
- El ítem no tiene receta: solo sale de zombis zPack. El cofre sí se fabrica.
- Abrir una pila descuenta solo la unidad abierta; el resto queda en el stack.

## Pruebas

1. `scripts/build.sh` sin warnings nuevos.
2. `tests/smoke-load.sh` con los casos actuales + `bags-dedicated`.
3. Manual en host con `Bags.Enabled=true`:
   - cofre dentro del radio → aparece la bolsa en el cofre, no la entidad;
   - cofre lleno → cae la bolsa vanilla;
   - sin cofre o fuera de radio → cae la bolsa vanilla;
   - abrir la bolsa → loot vanilla al inventario, ítem consumido;
   - cofre vacío y BM fuera de horario con `BloodMoonOnly=true` → bolsa vanilla;
   - reinicio → contenido del cofre persistente;
   - segundo cliente → ve el cofre y su contenido.

## Orden de implementación

1. `feat(bags)`: XML de ítems, bloque, receta y localización.
2. `feat(bags)`: parche de servidor, config y arranque en dedicado.
3. `build(bags)`: scripts, smoke y documentación.

Cada paso compila y deja el comportamiento vanilla si falta la otra mitad.
