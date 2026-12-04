# Convenciones de commit

- Documentación en español; README público y docs de instalación/configuración. El informe técnico de Fase 1 queda como documento local.
- CHANGELOG.md desde 0.9.0-beta.1; cada release anota lo incluido, lo que queda fuera y los límites conocidos.
- Un commit por unidad de trabajo; no mezclar investigación con implementación del mod.
- Los mapas y tickets de Wayfinder viven en `.scratch/<esfuerzo>/` y se commitean como documentación de planificación.
- Los research de Wayfinder se escriben en `.scratch/<esfuerzo>/research/`; el subagente investiga y el padre commitea, sin ramas ni remoto.
- El código descompilado del juego vive en `references/` y está gitignoreado (copyright TFP): nunca se stagea, solo su `README.md`.
