# Task: escribir el handoff de implementación

Type: task
Status: resolved
Blocked by: 05, 06, 07

## Question

Escribir `docs/handoff-implementacion-beta.md` como prompt operativo para el agente que implementará y publicará la beta/RC, sin código de producción.

Debe incluir:

- Contexto, fuentes y enlaces (mapa anterior, research, protocolo).
- Objetivo y no-objetivos; definición de beta/RC y del gate 1.0.0.
- Layout del repo, build/install/zip y comandos copiables.
- Arquitectura y lifecycle del mod; registro de parches; fail-closed; rol/versión.
- Contratos P0/P3/P4/P5: tablas de parches con firmas y líneas, semántica, invariantes, contadores, config, aceptación.
- Diagnostics: CSV y overhead.
- Config XML: esquema, defaults y validación.
- Runbook del banco + creación del escenario + campaña de 3 pasadas.
- Smoke con 1-2 personas.
- Release GitHub público, MIT, zip, SHA256, tag beta.
- Orden de tareas con fechas y líneas de corte.
- Aceptación/no-go, riesgos y pendientes.
- Enlaces a las decisiones de 05/06/07 y a los research.

Sin código de producción; el documento es el prompt operativo. Al cerrar, commit y mapa actualizado.

## Answer

Resuelto el 30-nov-2026. Entregado [docs/handoff-implementacion-beta.md](../../../docs/handoff-implementacion-beta.md), 1000 líneas, y se commitea con este ticket y el mapa.

Cubre: §0 decisiones que no se reabren; §1 contexto/fuentes; §2 objetivo, no-objetivos y beta usable; §3 vocabulario; §4 layout/build/`ModInfo`/install/empaquetado; §5 lifecycle y matriz fail-closed; §6 contrato de cola con tabla Q1-Q7 y pseudocódigo de `DrainReady`/`NoSyncLoad`, P3 y P4; §7 contrato visual con niveles, Q8-Q12, cámara, restauración y aceptación; §8 config XML; §9 Diagnostics con CSV y overhead; §10 banco, save, campaña y smoke; §11 release pública, export limpio, MIT, zip y SHA; §12 calendario D0-D6, gates y líneas de corte; §13 aceptación/no-go; §14 riesgos y pendientes; §15 referencias.

No se escribió código de producción. El mapa queda cerrado con 05-08 resueltos.
