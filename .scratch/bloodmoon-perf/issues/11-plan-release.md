# Definir el plan de release única P0-P5

Type: grilling
Status: resolved
Blocked by: 10

## Question

Con P0-P5 decididos, ¿cómo se entrega una sola release sin convertirse en un paquete imposible de diagnosticar?

Puntos a decidir:

- Feature flags por optimización y orden de activación; qué se puede desactivar sin reinstalar.
- Rollback y compatibilidad con saves; qué pasa si el servidor y el cliente tienen versiones distintas.
- Estrategia de pruebas: primero P0, luego P3/P4 y P5, aunque la release sea única. P1 queda fuera (ticket 03 cerrado).
- Documentación de configuración, límites conocidos y conflictos con mods.
- Criterio para no publicar si una optimización no supera su medición.
- Qué significa "release única" en la práctica: un solo paquete, no un solo interruptor.

Entregar: plan de release, flags, orden de activación, rollback y criterios de publicación. No implementar.

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **Release única = un artefacto, varias capas.** `BloodMoonPerf-1.0.0.zip` con `BloodMoonPerf/` (`ModInfo.xml`, `BloodMoonPerf.dll`, `config.xml`) y documentación. Un solo DLL con las familias `Queue` y `Visual`; cada capa se enciende por config local. No hay builds, instaladores ni versiones por capa.
- **Código congelado; config final después de medir.** El DLL que se mide es el que se publica. La config final se escribe al cerrar la campaña con los ganadores; cualquier cambio de código invalida las mediciones y reinicia la campaña. El zip se ensambla al final y su SHA256 va en las notas.
- **Versión 1.0.0.** Primera release; parches solo por un target roto tras un update del juego o por un fallo crítico. Sin features nuevas en parches. `CHANGELOG.md` desde 1.0.0.
- **Orden de activación:** P0 → P3 → P4 (opt-in) → P5 niveles 1-3. P4 se mide solo si P3 pasa y hay tiempo; nunca bloquea ni se anuncia. P5 es acumulativo: el nivel más alto que pase incluye los anteriores.
- **Un solo interruptor no es una release única.** Todos los usuarios reciben el mismo binario; la diferencia es el `config.xml`. La release no obliga a encender todo ni promete que todas las capas aporten.

### Defaults publicados

| Flag | Default en el zip | Regla |
| --- | --- | --- |
| `P0` | `true` | Base; si falla su gate, no hay release. No se puede apagar en la config publicada. |
| `P3` | `true` si pasa; `false` si no | Se enciende solo si la captura post-P0 muestra burst y P3 pasa su gate sin retroceder el 1% low. |
| `P4` | `false` | Opt-in; nunca default; sin claim. Se mide solo como diagnóstico si P3 pasa. |
| `P5` | nivel acumulativo más alto que pase (0-3) | `0` si ninguno pasa; `0` es vanilla exacto. |
| `Diagnostics` | `false` | Solo medición y soporte; no se anuncia como feature. |

- **Capa que no supera su medición:** se entrega apagada. El código queda en el DLL con el flag off y sin claim; se retira del paquete solo si rompe compatibilidad, causa crash/desync o añade mantenimiento desproporcionado. P0 es la excepción: si falla, no hay release.
- **Los defaults publicados coinciden exactamente con la config medida.** El `config.xml` del zip es la fuente de verdad. Si falta o es inválido, aplican los defaults de seguridad de 09 (`P0=true`, `P3=false`, `P4=false`, `P5=0`, `Diagnostics=false`), pero el zip debe traerlo válido.
- **P4 no recibe claim de rendimiento** aunque su medición sea positiva; se documenta como opt-in y su efecto queda en la evidencia.

### Campaña de release

1. **Congelar el DLL de 1.0.0.** Mismo binario en todos los brazos; el control es el mismo DLL con las capas off.
2. **Banco (CPU limitada, 1 cliente, save del día 120, `BloodMoonEnemyCount=30`, tormenta forzada, 10 min):**
   - Control: todo off (`P0=false`).
   - P0 solo.
   - P0+P3 (solo si P0 muestra burst).
   - P0+P3+P4 (opcional; solo si P3 pasa).
   - P5 nivel 1, 2 y 3, cada uno contra el anterior, con P0+P3 (y P4 si se midió) on.
3. **Compatibilidad y estabilidad:** los 26 mods con la config ganadora; vanilla para compatibilidad; smoke de dedicado con el DLL instalado (cero parches, log `[BMPERF] inactivo en dedicado`); round-trip de save (cargar un save viejo con el mod, quitarlo y volver a ponerlo); config ausente, malformada y con flags incoherentes.
4. **BM real (gate de release):** 7-8 jugadores, misma copia, mods congelados, ≥30 min, 3 pasadas, save restaurado, config ganadora con P4 off. Gates del ticket 10: 1% low ≥30 FPS, 0,1% low ≥15 FPS, frame máximo ≤100 ms, `Zom>0`, finalización de zombis ≥90% de la demanda, sync loads ≤10% del baseline, `inst` acotado (pico ≤ baseline +10%), sin excepciones ni corrupción, sin reducción de spawns atribuible al mod.
5. **Cierre:** escribir los defaults finales, `docs/release-1.0.md`, `CHANGELOG.md` y las notas; ensamblar el zip; publicar el SHA256.
6. **P4:** si se mide y mejora, se documenta como opt-in; si no se mide, se documenta como no validado. En ningún caso se enciende por default.

- **Si el banco no reproduce la firma**, P0 se juzga en la BM real (ticket 10). El banco filtra capas; la BM real decide la release.
- **Si una pasada se invalida** (cliente con flags distintas, crash, save distinto, dispersión >20% sin más pasadas), se repite; no se promedia con datos inválidos.

### Rollback y versiones

- **Rollback de capa:** poner el flag a `false` en `config.xml` y reiniciar el cliente. Sin reinstalar y sin tocar el save.
- **Rollback total:** restaurar la carpeta `BloodMoonPerf/` de la versión anterior y reiniciar. El mod no persiste estado propio; los saves no se migran ni se corrompen. Quitar el mod también es un rollback válido.
- **Versiones mixtas:** no hay handshake ni estado compartido. Clientes con DLL distintas no se bloquean; solo se soporta 1.0.0 y los bugs se reportan con la versión de cada cliente. El servidor dedicado queda vanilla; el paquete es inerte si se copia allí.
- **Sin recarga en caliente:** cambiar flags exige reiniciar (09). El toggle en caliente de P4 queda fuera de 1.0.0.
- **Compatibilidad de saves:** el mod no añade entidades, ítems ni datos al save; un save vanilla sigue siendo vanilla. El round-trip de save es gate de release.

### Publicación

- **Gate de release:** BM real que pase los umbrales. Sin ella no hay release pública; antes solo beta/RC al grupo de 7-8 jugadores (el propio artefacto de la BM).
- **P0 falla** (mecanismo, integridad o gate real): no se publica; se reabre el mapa y no se rebaja el listón.
- **Otra capa falla:** se publica con esa capa apagada y sin claim. La release no se bloquea por P3/P4/P5.
- **Umbral de BM no alcanzado:** no se rebaja; se reabre el mapa.
- **Documentación obligatoria:** README con instalación, config y rollback; `docs/release-1.0.md` con defaults, límites conocidos, matriz de 26 mods y evidencia de medición; `CHANGELOG.md` desde 1.0.0; notas de release con flags, defaults, SHA256 y enlace a la evidencia.
- **El canal de distribución no se decide aquí:** el artefacto es el zip con su SHA256; dónde se publica es una decisión de ejecución posterior.

### Criterio de no publicar

1. P0 no pasa su gate (mecanismo/integridad) o la BM real no alcanza los umbrales.
2. Crash o desincronización reproducible con vanilla o con los 26 mods.
3. Pérdida o duplicación de entidades, o corrupción de save.
4. BM no válida: <7 jugadores, crash, baseline sin la firma (`Zom: 0` y FPS ≤15, o ≥300 sync loads), o dispersión >20% del 1% low sin más pasadas.
5. Los defaults del `config.xml` publicado no coinciden con la config medida.
6. Una capa encendida por default no pasó su gate. Se apaga; si es P0, bloquea.
7. La documentación obligatoria falta o contradice la medición.

### Criterios de aceptación

1. Existe un zip 1.0.0 con `BloodMoonPerf/` (`ModInfo.xml`, DLL, `config.xml`) y docs; SHA256 publicado.
2. El DLL del zip es el mismo que se midió (hash idéntico al del banco y la BM).
3. El `config.xml` del zip coincide con la tabla de defaults; flags inválidos no tumban el juego.
4. `P0=true` en el zip; P3/P4/P5 según medición; `P4=false` siempre; `Diagnostics=false`.
5. En dedicado: log `[BMPERF] inactivo en dedicado`, cero parches del mod, sin excepciones nuevas.
6. Rollback de capa y total probados en un cliente; un save viejo carga antes y después.
7. Matriz de 26 mods ejecutada y documentada; conflictos con crash/desync resueltos o declarados bloqueantes.
8. BM real de 7-8 jugadores, 3 pasadas, gates del ticket 10; evidencia en `docs/release-1.0.md`.
9. `CHANGELOG.md` con 1.0.0 y las capas/defaults publicados.
10. Las capas que no pasaron están apagadas, documentadas como no-op y sin claim.

### Riesgos

- **Acceso a la BM real:** sin 7-8 jugadores y calendario no hay release; el plan no permite sustituirla por el banco. Es el riesgo de ejecución principal.
- **Deriva de configuración:** un cliente con flags distintas invalida una pasada; hay que verificar el `config.xml` en cada cliente antes de cada brazo.
- **Matriz de 26 mods:** es best-effort; un conflicto no detectado puede aparecer en producción. La arquitectura fail-closed cubre targets perdidos, no comportamiento.
- **P5 visual:** los artefactos (pose congelada, ragdoll que desaparece) pueden no verse en el banco; la BM real y la revisión visual son obligatorias antes de encender un nivel.
- **P3 backlog:** si la cola crece en la BM real, P3 se apaga; la release sigue con P0. No se sube el presupuesto sin medir.
- **Versiones mixtas:** no se bloquean; un bug con una DLL vieja puede contaminar reportes. Se pide la versión en cada reporte.
- **Update del juego:** un target perdido apaga una familia; el mod sigue, pero puede perder la mejora. Un parche solo se corta por target roto o fallo crítico.

### Límites con otros tickets

- **09 (arquitectura):** el mecanismo de flags, los defaults de seguridad y el fail-closed ya están decididos; este ticket fija los valores finales y el proceso.
- **10 (medición):** los umbrales y el protocolo se heredan; este ticket decide el gate de publicación y el orden de la campaña.
- **05/06/08 (P3/P4/P5):** las barras por capa se heredan; este ticket decide defaults, claims y qué pasa si fallan.
- **12/13 (P6/P7):** quedan desbloqueados por este ticket, pero no entran en 1.0.0; se deciden en sus propios tickets.
- **P1:** fuera; no vuelve sin una medición que lo justifique.

### Consecuencias

- La release se puede publicar con P0 solo si P3/P4/P5 fallan; no se convierte en un bloqueo.
- El artefacto es único y el mismo para todos; la diferencia entre usuarios es el `config.xml`.
- La campaña de medición y la matriz son ejecución post-mapa; el mapa termina con esta decisión y las de P6/P7.
