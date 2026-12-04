# Instalación

Este repositorio tiene dos mods independientes para 7 Days to Die V3.4.0 (b10):

- **BloodMoonPerf** 0.9.0-beta.1 (cliente, beta): cola de entidades y visuales.
- **BloodMoonBags** 1.0.0 (servidor): bolsas zPack en cofre recolector. Instalación propia en [bolsas.md](bolsas.md).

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
```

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

Copia `ModInfo.xml`, `config.xml` y la DLL de cada mod; no borra ni modifica otros mods. Si ya tenías un `config.xml` personalizado, se sobrescribe: guárdalo antes.

## Cliente (Windows)

Copia la carpeta a:

```
%APPDATA%\7DaysToDie\Mods\BloodMoonPerf
```

## Dedicado

`BloodMoonPerf` se carga en el servidor, comprueba la versión (`V.3.40.10`), registra el SHA-256 de `Assembly-CSharp.dll` y por defecto queda inerte: no instala parches de cola ni visuales. Para dedicado usa solo `BloodMoonBags`, que tiene su propia guía en [bolsas.md](bolsas.md).

## Verificar que cargó

En el log del cliente (`~/.local/share/7DaysToDie/logs/output_log_client__*.txt`) busca líneas con `[BMP]`:

```
[BMP] init version=0.9.0-beta.1 game=V.3.40.10 dedicated=False
[BMP] config: ...
[BMP] DrainReady on ...
[BMP] Visual on level=...
```

Si ves `version no soportada` o `config invalida`, el mod quedó inerte. Revisa la versión del juego y el `config.xml`; no fuerces el arranque con otra build. En Windows y servidores dedicados es normal ver un aviso con otro SHA-256 de `Assembly-CSharp.dll`; no detiene el mod mientras la versión sea `V.3.40.10`.

En dedicado debe aparecer `rol=dedicado`. No deben aparecer líneas de parches de cola o visuales.

## Desinstalar

1. Cierra el juego.
2. Borra la carpeta `Mods/BloodMoonPerf`.
3. Reinicia.

El save no se modifica. Si algo fue mal, restaura la copia de seguridad y revisa el log.

## Problemas frecuentes

- **El mod no aparece en el log.** EAC sigue activo, la carpeta está en el lugar equivocado o el DLL no se cargó. Revisa `ModInfo.xml` y la ruta.
- **`version no soportada`.** El juego se actualizó o no es b10 (`V.3.40.10`). Esta beta solo soporta la build indicada.
- **`config invalida`.** Hay XML mal formado, raíz distinta de `BloodMoonPerf` o un booleano no válido. Corrige o borra `config.xml` para volver a defaults.
- **`Diagnostics off`.** La carpeta del mod no es escribible. Usa una instalación de usuario, no una carpeta protegida.
- **Conflicto con otro mod.** Retira el otro mod o deja BloodMoonPerf off y reporta el nombre y la versión.
