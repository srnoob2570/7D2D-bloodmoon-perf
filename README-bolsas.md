# BloodMoonBags

Mod de servidor para **7 Days to Die V3.4.0 (b10)**: convierte las bolsas zPack que sueltan los zombis en la Luna de Sangre en un ítem apilable, guardado automáticamente en el cofre recolector más cercano. El loot se genera al abrir la bolsa con la acción vanilla, igual que una bolsa normal.

Estado: **1.3.0**.

## Qué hace

- 9 ítems de bolsa, uno por tipo zPack, apilables hasta 999, con iconos generados a partir de las mallas y texturas reales de las bolsas del juego (`zpackPrefab`, `zpackBluePrefab`, `zpackRedPrefab`, `zpackGoldPrefab`).
- Acción **Abrir**: cuando un jugador abre una bolsa, el servidor genera el loot de su lista `zPack*` usando el RNG, `LootStage`, buffs, habilidades/libros, equipo, grupo y abundancia del servidor (igual que `LootBagOpened` en vanilla) y entrega los ítems al jugador.
- Cofre dedicado `bmpBagCollectorChest` (20 de madera) con el modelo del crate de madera. Las bolsas caen en el cofre más cercano con hueco dentro del radio configurado.
- Sin reparto automático: los jugadores se reparten contando bolsas.

## Instalación

Instala el mod **en el servidor y en todos los clientes** (incluyendo `BloodMoonBags.dll`, `Config/` y `UIAtlases/`). El servidor no envía XML, iconos ni paquetes de red propios: sin el mod en el cliente, el cliente será rechazado por `NetPackageManager` y no verá los ítems ni el cofre.

Copia la carpeta `BloodMoonBags` en:

```
~/.local/share/7DaysToDie/Mods/BloodMoonBags
```

En Windows:

```
%APPDATA%\7DaysToDie\Mods\BloodMoonBags
```

Para dedicado va en `<juego>/Mods/BloodMoonBags` o en el `Mods` del `-UserDataFolder`.

También puedes usar:

```bash
scripts/build.sh
scripts/install.sh
```

## Configuración

`BloodMoonBags/config.xml`. Los cambios requieren reiniciar.

```xml
<BloodMoonBags Radius="50" BloodMoonOnly="true" DespawnCorpsesOnBloodMoon="true" DisableIzyGloves="true" />
```

| Atributo | Default | Rango | Qué hace |
| --- | --- | --- | --- |
| `Radius` | `50` | 1-100 | Distancia máxima en metros entre la muerte y el cofre. Fuera de rango usa 50. |
| `BloodMoonOnly` | `true` | bool | Solo convierte durante la Luna de Sangre. Si es `false`, cualquier bolsa zPack va al cofre. |
| `DespawnCorpsesOnBloodMoon` | `true` | bool | Desaparece los cadáveres de enemigos al morir solo durante la Luna de Sangre, tras entregar XP y bolsas. |
| `DisableIzyGloves` | `true` | bool | Migración única al arrancar: si `Gears` y `Combat_Sandbox_FLTR` están cargados, fija `Enable_IZY_Gloves=Off` en `Gears/ModSettings.xml` antes de `GameAwake`. |

Detalle y fallos: [docs/bolsas.md](docs/bolsas.md).

## Límites conocidos

- Si no hay cofre dentro del radio, está lleno o falta el ítem/bloque, la bolsa cae como entidad vanilla; no se pierde loot.
- Un cofre en un chunk descargado no se detecta aunque esté dentro del radio.
- El loot se genera en el servidor (el cliente no puede alterarlo modificando `loot.xml` o su RNG local). Como limitación propia del protocolo vanilla de 7D2D sin EAC, la persistencia del inventario del jugador (`NetPackagePlayerInventory`) sigue siendo reportada por el cliente.
- Abrir una pila consume solo la unidad abierta.
- El mod está atado a la build b10 (`V.3.40.10`). Un update del juego requiere revisar versión y firmas.

## Verificar que cargó

En el log del servidor busca:

```
[BMB] init version=1.3.0 game=V.3.40.10
[BMB] bolsas on radio=50 solo_bm=True loot=servidor despawn_bm=True
```

Si aparece `version no soportada` o `config invalida`, el mod quedó inerte. Si el SHA-256 de `Assembly-CSharp.dll` difiere del de referencia Linux (algo esperado en Windows y servidores dedicados), solo registra un aviso informativo en el log y continúa.

## Licencia

MIT. Ver [LICENSE](LICENSE).
