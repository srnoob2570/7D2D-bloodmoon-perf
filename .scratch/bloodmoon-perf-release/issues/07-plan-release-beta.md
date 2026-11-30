# Grilling: plan de ejecución y release beta

Type: grilling
Status: open
Blocked by: 03, 04, 05, 06

## Question

Cerrar el plan fechado para implementar, medir y publicar la beta/RC antes de la BM del domingo 6-dic-2026.

Decisiones a tomar:

- Versión y tag: `0.9.0-beta.1` vs `1.0.0-rc.1`; `ModInfo`; nombre del zip; SHA256.
- Repo público + MIT + README; cómo crear el remoto y el release; assets; notas.
- Calendario 30-nov → 6-dic con hitos diarios y líneas de corte; qué se corta primero.
- Orden: skeleton/build → P0 → Diagnostics → banco P0 → P3 → P4 opcional → P5 → campaña → smoke → docs → release.
- Banco: brazos, pasadas mínimas, evidencia para beta; qué si no reproduce la firma.
- Smoke 1-2 personas: escenario, duración, criterio de pass, registro.
- Defaults del beta: P0 on; P3 si pasa; P4 off; P5 nivel más alto que pase; Diagnostics off.
- No-go: P0 falla, crash, corrupción de save, docs incompletos, sin SHA256.
- Rollback y soporte; límites conocidos.
- Docs: README, release notes, CHANGELOG, LICENSE, config, evidencia.

## Deliverable

Plan fechado + checklists de release y no-go. Sin código. Al cerrar, `Status: resolved` y enlace al handoff cuando exista.
