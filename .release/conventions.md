# Convenciones de release

## Por qué

- Por ahora las releases publican únicamente **BloodMoonBags** (`BloodMoonPerf` queda excluido de las releases).
- No hay archivo `VERSION`: la etiqueta `vX.Y.Z` coincide con la versión de `BloodMoonBags` en `BloodMoonBags/ModInfo.xml`, `src/BloodMoonBags/BloodMoonBagsMod.cs` y `README-bolsas.md`.
- El zip se nombra `BloodMoonBags-X.Y.Z.zip`.
- Cada release crea `release/vX.Y.Z` en el commit de release para poder hacer backport.
- La primera release no lleva enlace de compare; las siguientes usan `https://github.com/<owner>/<repo>/compare/vA...vB`.

## Gotchas

- El wizard exige árbol limpio; actualiza y commitea `CHANGELOG.md`, `BloodMoonBags/ModInfo.xml`, `src/BloodMoonBags/BloodMoonBagsMod.cs`, `README-bolsas.md` y `.release/config.json` (si cambió).
- `scripts/build.sh` necesita `mcs`, el juego V3.4.0 (b10) y `GAME`/`HARMONY` correctos.
- `tests/smoke-load.sh BloodMoonBags` lanza varias instancias headless del juego para validar `BloodMoonBags` antes de commitear y taggear.
- `CHANGELOG.md` deja `## [Unreleased]` vacío encima de la sección publicada.
- Si el smoke falla o se cancela en el gate, se revierten los cambios de versión y el borrador queda en `/tmp`.

## Preferencias

- El changelog se genera desde commits convencionales (`feat`→Added, `fix`→Fixed, `perf`/`refactor`→Changed) y se edita antes de publicar.
- Las notas de release indican únicamente la versión de `BloodMoonBags`.
- Los assets publicados son `BloodMoonBags-X.Y.Z.zip` y `SHA256SUMS.txt`.
