# Convenciones de release

## Por qué

- No hay archivo `VERSION`: la etiqueta `vX.Y.Z` es la versión del bundle. Cada mod conserva su versión independiente en su `ModInfo.xml`.
- Los zips se nombran con la versión del `ModInfo.xml` de cada mod, no con la etiqueta del bundle.
- Cada release crea `release/vX.Y.Z` en el commit de release para poder hacer backport.
- La primera release no lleva enlace de compare; las siguientes usan `https://github.com/<owner>/<repo>/compare/vA...vB`.

## Gotchas

- El wizard exige árbol limpio; solo commitea `CHANGELOG.md` y `.release/config.json`.
- `scripts/build.sh` necesita `mcs`, el juego V3.4.0 (b10) y `GAME`/`HARMONY` correctos.
- `tests/smoke-load.sh` lanza varias instancias headless del juego; tarda y necesita el juego y las dos DLL.
- `CHANGELOG.md` deja `## [Unreleased]` vacío encima de la sección publicada.
- Si el smoke falla en el gate, no se commitea ni se empuja nada; el borrador queda en `/tmp`.

## Preferencias

- El changelog se genera desde commits convencionales (`feat`→Added, `fix`→Fixed, `perf`/`refactor`→Changed) y se edita antes de publicar.
- Las notas de release indican las versiones de los dos mods.
- Los assets publicados son los dos zips y `SHA256SUMS.txt`.
