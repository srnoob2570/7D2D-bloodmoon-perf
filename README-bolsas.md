# BloodMoonBags

Mod de servidor para **7 Days to Die V3.4.0 (b10)**: convierte las bolsas zPack que sueltan los zombis en la Luna de Sangre en un ítem apilable, guardado automáticamente en el cofre recolector más cercano. El loot se genera al abrir la bolsa con la acción vanilla, igual que una bolsa normal.

Estado: **1.0.0**.

## Qué hace

- 9 ítems de bolsa, uno por tipo zPack, apilables hasta 999. El ítem no guarda loot: solo identifica la lista (`zPackReg`, `zPackNurse`, `zPackLab`, `zPackUtility`, `zPackSoldier`, `zPackThug`, `zPackStrong`, `zPackBoss`, `zPackPlague`).
- Acción **Abrir** con el `OpenLootBundle` vanilla: genera el loot de la lista con el loot stage del jugador que la abre.
- Cofre dedicado `bmpBagCollectorChest` (20 de madera) con el modelo del crate de madera. Las bolsas caen en el cofre más cercano con hueco dentro del radio configurado.
- Sin reparto automático: los jugadores se reparten contando bolsas.

## Instalación

Instala el mod **en el servidor y en todos los clientes**. El servidor no envía XML ni modelos: sin el mod en el cliente, los ítems y el cofre no existen.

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
<BloodMoonBags Radius="50" BloodMoonOnly="true" />
```

| Atributo | Default | Rango | Qué hace |
| --- | --- | --- | --- |
| `Radius` | `50` | 1-100 | Distancia máxima en metros entre la muerte y el cofre. Fuera de rango usa 50. |
| `BloodMoonOnly` | `true` | bool | Solo convierte durante la Luna de Sangre. Si es `false`, cualquier bolsa zPack va al cofre. |

Detalle y fallos: [docs/bolsas.md](docs/bolsas.md).

## Límites conocidos

- Si no hay cofre dentro del radio, está lleno o falta el ítem/bloque, la bolsa cae como entidad vanilla; no se pierde loot.
- Un cofre en un chunk descargado no se detecta aunque esté dentro del radio.
- El loot se genera en el cliente que abre el ítem, igual que los bundles vanilla; el servidor no lo valida.
- Abrir una pila consume solo la unidad abierta.
- El mod está atado a la build b10. Un update del juego requiere revisar firmas y hash.

## Verificar que cargó

En el log del servidor busca:

```
[BMB] init version=1.0.0 game=V.3.40.10
[BMB] bolsas on radio=50 solo_bm=True
```

Si aparece `hash no coincide`, `version no soportada` o `config invalida`, el mod quedó inerte.

## Licencia

MIT. Ver [LICENSE](LICENSE).
