# Instalación

BloodMoonPerf 0.9.0-beta.1 para 7 Days to Die V3.4.0 (b10).

## Antes de empezar

- Cierra el juego.
- Haz copia de seguridad del save que vayas a probar.
- Desactiva EAC en el cliente. El juego no carga mods con EAC activo.
- No instales una segunda copia con el mismo `Name`; el loader ignora la segunda.

## Cliente (Linux)

Copia la carpeta `BloodMoonPerf` en:

```
~/.local/share/7DaysToDie/Mods/BloodMoonPerf
```

Debe contener exactamente:

```
BloodMoonPerf/
  ModInfo.xml
  config.xml
  BloodMoonPerf.dll
  Config/
    items.xml
    blocks.xml
    recipes.xml
    Localization.csv
```

`Config/` es obligatorio para `Bags`: añade los ítems de bolsa, el cofre y su receta. Si esa carpeta falta, el arranque sigue, pero el parche no encuentra ítem ni cofre y la bolsa cae como vanilla.

No hace falta copiar `0Harmony.dll`: el juego ya lo carga desde `Mods/0_TFP_Harmony`.

También puedes usar el instalador:

```bash
scripts/build.sh
scripts/install.sh
```

`install.sh` usa `MODS_DIR` si lo defines:

```bash
MODS_DIR="$HOME/.local/share/7DaysToDie/Mods" scripts/install.sh
```

Copia `ModInfo.xml`, `config.xml`, `BloodMoonPerf.dll` y `Config/`; no borra ni modifica otros mods. Si ya tenías un `config.xml` personalizado, se sobrescribe: guárdalo antes.

## Cliente (Windows)

Copia la carpeta a:

```
%APPDATA%\7DaysToDie\Mods\BloodMoonPerf
```

## Dedicado

El mod se carga en el servidor, comprueba versión y hash, y por defecto queda inerte: no instala parches de cola ni visuales. Si activas `<Bags Enabled="true" ... />`, instala solo el parche de bolsas en el servidor. La carpeta va en:

```
<directorio del juego>/Mods/BloodMoonPerf
```

o en el `Mods` del directorio indicado con `-UserDataFolder`.

Para que los clientes vean el ítem y el cofre, el mismo mod (con `Config/`) debe estar también en cada cliente. No se necesita `config.xml` con funciones activas en dedicado; con el archivo por defecto es suficiente.

## Verificar que cargó

En el log del cliente (`~/.local/share/7DaysToDie/logs/output_log_client__*.txt`) busca líneas con `[BMP]`:

```
[BMP] init version=0.9.0-beta.1 game=V.3.40.10 dedicated=False
[BMP] config: ...
[BMP] DrainReady on ...
[BMP] Visual on level=...
```

Si ves `version no soportada`, `hash no coincide` o `config invalida`, el mod quedó inerte. Revisa la versión del juego y el `config.xml`; no fuerces el arranque con otra build.

En dedicado debe aparecer `rol=dedicado` y, con `Bags` activo, `[BMP] bolsas on ...` y `[BMP] parches bolsas=1`. No deben aparecer líneas de parches de cola o visuales.

## Desinstalar

1. Cierra el juego.
2. Borra la carpeta `Mods/BloodMoonPerf`.
3. Reinicia.

El save no se modifica. Si algo fue mal, restaura la copia de seguridad y revisa el log.

## Problemas frecuentes

- **El mod no aparece en el log.** EAC sigue activo, la carpeta está en el lugar equivocado o el DLL no se cargó. Revisa `ModInfo.xml` y la ruta.
- **`hash no coincide`.** El juego se actualizó o el `Assembly-CSharp.dll` no es b10. Esta beta solo soporta la build indicada.
- **`config invalida`.** Hay XML mal formado, raíz distinta de `BloodMoonPerf` o un booleano no válido. Corrige o borra `config.xml` para volver a defaults.
- **`Diagnostics off`.** La carpeta del mod no es escribible. Usa una instalación de usuario, no una carpeta protegida.
- **Conflicto con otro mod.** Retira el otro mod o deja BloodMoonPerf off y reporta el nombre y la versión.
