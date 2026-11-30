# Grilling: contrato de implementación (esqueleto, build, config, diagnostics, cola)

Type: grilling
Status: open
Blocked by: 01, 03

## Question

Cerrar el contrato que el agente implementador seguirá sin ambigüedad para el esqueleto, el build, la config, Diagnostics y la cola P0/P3/P4.

Decisiones a tomar:

- Layout del repo y artefactos; build/install/zip; `ModInfo.xml`; versión inicial.
- Ciclo del mod y registro de parches fail-closed; qué se patchea, cuándo, cómo se apaga; dedicado inerte.
- Config XML: esquema exacto (`P0`, `P3`, `P4`, `P5`, `Diagnostics`), defaults, validación, archivo faltante, sin hot reload.
- Diagnostics: CSV (columnas, tipos, frecuencia, flush), contadores de cola y presupuesto, overhead ≤2%, coexistencia con `pp`.
- Semántica P0/P3/P4 reconciliada: `EnsureEntity` nunca completa; `Update` drena todo si P3 off; presupuesto 2 ms si on; P4 round-robin y categorización; qué handle se considera listo; orden FIFO relajado; contadores; excepciones.
- Guardas de null en llamadores de `World.GetEntity`; qué cambia P0 y qué no; comportamiento si falta un campo/método (fail-closed).
- Rol/versión; logs; límites de seguridad.
- Checks de aceptación del contrato (banco/smoke) y qué evidencia produce.

## Deliverable

Respuestas en el ticket + tabla de contrato (parche, firma, semántica, invariante, contador, check). Sin código de producción. Al cerrar, `Status: resolved` y enlace al handoff cuando exista.
