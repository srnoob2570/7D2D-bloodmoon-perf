# Grilling: plan de ejecución y release beta

Type: grilling
Status: resolved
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

## Answer

Resuelto el 30-nov-2026. Plan completo en [docs/handoff-implementacion-beta.md](../../../docs/handoff-implementacion-beta.md) §10-§13.

- **Versión:** `0.9.0-beta.1`, `ModInfo Version=0.9.0`, tag `v0.9.0-beta.1`, zip `BloodMoonPerf-0.9.0-beta.1.zip`, SHA-256 publicado. La 1.0.0 espera 3 pasadas reales de 7-8; no se finge.
- **Repo/release:** export limpio y público con MIT, README, CHANGELOG, LICENSE y notas; zip con `BloodMoonPerf/` (ModInfo, DLL, config) + docs, sin `0Harmony.dll`, fuentes ni logs; `SHA256SUMS`; release marcada prerelease. Sin `.scratch`, saves, logs, IPs ni SteamIDs.
- **Calendario:** D0 30-nov contratos/handoff; D1 1-dic scaffold/build/config/Diagnostics + save; D2 2-dic P0 + banco A/B; D3 3-dic P5 L2 + P3/P4/NoSyncLoad off; D4 4-dic P5 1/3/4 + smoke visual + RC; D5 5-dic campaña 3 pasadas/brazo + smoke + zip; D6 6-dic release antes de 20:00 COT y BM 22:00. Gates G1-G5 y líneas de corte en §12.
- **Banco:** 3 pasadas/brazo, control = mismo DLL con la capa off, save día 120, cupo 30 (BZH=32 recortado), tormenta, 10 min, cliente a 4 hilos. El save del baseline no está en esta máquina: es el bloqueo principal; si el banco no reproduce la firma, P0 se juzga en BM real y el beta no reclama 1.0.0.
- **Smoke:** 1 host + 1 cliente, 10 min de BM, join/leave, muerte/ragdoll, loot, tormenta, sin crash ni corrupción; criterio en §13.1.
- **Defaults beta:** `DrainReady` on solo si G2 pasa; `NoSyncLoad` off; P3/P4 off; `Visual.Level` = 2 si pasa, si no 1, si no 0; Diagnostics off.
- **No-go:** P0 falla, crash/corrupción, default no medido, falta smoke/zip/SHA/LICENSE/docs o datos internos. P0 es no-go absoluto; P3/P5 que fallan se publican apagados.
- **Rollback/soporte:** config y carpeta del mod; límites documentados.
