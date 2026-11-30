# Task: escribir el handoff de implementación

Type: task
Status: open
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
