# Definir arquitectura cliente/servidor y empaquetado

Type: grilling
Status: resolved
Blocked by: —

## Question

¿Cómo se empaqueta y se divide el mod entre cliente y servidor dedicado?

Puntos a decidir:

- Un mod con un solo ensamblado y detección de rol, o ensamblados separados para cliente y servidor.
- Qué parches viven en cada lado y cómo se evita ejecutar lógica de servidor en el cliente o al revés.
- Configuración compartida, valores por defecto y sincronización de ajustes.
- Version mismatch cliente/servidor: bloquear, avisar o degradar.
- Instalación en el dedicado, en los clientes y en una partida de prueba; compatibilidad con los 26 mods.
- Puntos de extensión y reglas de seguridad para no romper el juego si un método cambia.

Entregar: estructura de carpetas/ensamblados, responsabilidades por lado, configuración, reglas de compatibilidad y riesgos. No implementar.

## Answer

**Estado: resuelto.** Decisión de planificación; no se implementa.

### Decisión

- **Alcance efectivo: solo cliente.** P0, P3, P4 y P5 parchean únicamente el cliente. El dedicado no ejecuta ninguna feature: si el DLL se instala allí, `InitMod` detecta `GameManager.IsDedicatedServer` y no aplica parches; solo registra `[BMPERF] inactivo en dedicado`. El paquete es el mismo para ambos lados, pero el servidor no es requisito de instalación para P0-P5. P1 (precarga en dedicado) queda fuera de este mapa.
- **Ensamblado único.** `BloodMoonPerf.dll`, namespace `BloodMoonPerf`, clase `BloodMoonPerfMod : IModApi`, id Harmony `com.srnoob.bloodmoonperf`. Sin ensamblado de servidor. `ModInfo.xml` con `Name=BloodMoonPerf` y `SkipWithAntiCheat=true`.
- **Detección de rol.** `GameManager.IsDedicatedServer` es estático y está disponible en `InitMod`; el propio cargador de mods lo usa antes de inicializar código. En dedicado: no se aplica ninguna familia, log y salida. En cliente/host/SP: se aplican las familias del cliente.
- **Familias de parcheo fail-closed.** Dos:
  - `Queue`: una sola familia sobre `EntityAsyncManager.Update` y `EnsureEntity`, porque P0/P3/P4 comparten esos métodos y no pueden ser parches independientes. El modo lo decide la config: P0 solo (drena todos los handles listos), P0+P3 (presupuesto de finalización de 2 ms), P0+P3+P4 (round-robin por categoría dentro del presupuesto). Si P0 está apagado, la familia no se aplica.
  - `Visual`: parches de P5 (ragdoll, animación remota y cosmético local) según `P5Level` 0-3. Nivel 0 no aplica ningún parche.
  - Cada familia se aplica en su propio `try/catch`; si falta un target o un campo privado, se desactiva esa familia con `Log.Error` y el resto sigue. `InitMod` no propaga una excepción por una familia.
  - Registro explícito con `Harmony.Patch`, no `PatchAll`. Prioridad `Priority.Normal`. Prefijos inertes por defecto (`return true`) cuando la feature está apagada. Acceso a privados con `AccessTools` y validación de null.
  - Tras parchear, `Harmony.GetPatchInfo(target)` lista los owners y deja un warning si otro mod toca el mismo método. No se bloquea; se documenta para la matriz de compatibilidad.
- **Configuración local.** `config.xml` en la carpeta del mod, leído en `InitMod` con `System.Xml`. Sin sincronización cliente/servidor y sin recarga en caliente: cambiar flags exige reiniciar el cliente. Esquema:

```xml
<BloodMoonPerf>
  <P0 enabled="true" />
  <P3 enabled="false" />
  <P4 enabled="false" />
  <P5 level="0" />
  <Diagnostics enabled="false" />
</BloodMoonPerf>
```

  Defaults si el archivo falta o es inválido: `P0=true`, `P3=false`, `P4=false`, `P5=0`, `Diagnostics=false`; warning en el log. Validación: P3 y P4 requieren P0; P4 requiere P3; si no se cumple, se ignoran con warning. Un `P5Level` fuera de 0-3 cae a 0 con warning. Las claves desconocidas se ignoran.
- **Versión y actualizaciones.** No hay bloqueo por versión. Al arrancar se registran `VersionInformation.LongString` (juego) y la versión del `ModInfo`. La compatibilidad se resuelve por target: si un método o campo desaparece tras un update, la familia se apaga y el resto del mod sigue funcionando. No hay handshake cliente/servidor porque no hay estado compartido.
- **Instalación y banco de pruebas.** Cliente: `Mods/BloodMoonPerf/` con `ModInfo.xml`, `BloodMoonPerf.dll` y `config.xml`. Todos los clientes del banco llevan el mod. Dedicado: vanilla en todas las mediciones; un smoke test único con el DLL instalado para verificar que no parchea y que registra inactivo. Host/SP: lleva el mod como cliente; P5 usa la rama local ya decidida.
- **Estructura del repo.** `src/`, `BloodMoonPerf/` (salida instalable), `scripts/build.sh` y `scripts/install.sh`, siguiendo la convención de `SilentTasks`. `mcs` contra `Assembly-CSharp.dll`, `0Harmony.dll`, `UnityEngine.CoreModule.dll`, `UnityEngine.AnimationModule.dll`, `UnityEngine.PhysicsModule.dll`, `LogLibrary.dll` y `netstandard.dll`; las referencias exactas se ajustan al compilar. Sin `.csproj`.
- **Puntos de extensión.** Una tabla de familias (`Queue`, `Visual`) con `Enabled` y `Apply(Harmony)`. Una futura feature de servidor (P1) se añadiría como tercera familia `Server`, condicionada por `IsDedicatedServer`; no se crea ahora. Sin plugin system ni interfaces adicionales.
- **Reglas de seguridad.** No se tocan métodos de otros mods; no se reemplazan `Entity.Update`, `EntityAlive.LateUpdate` ni `AvatarZombieController.LateUpdate`; no se usan transpilers salvo necesidad medida; no se cachean `MethodInfo` sin validar; no se ejecuta código de servidor en cliente ni al revés. Prefijo de log: `[BMPERF]`.

### Consecuencias

- La release P0-P5 no necesita servidor: el dedicado es vanilla y el paquete es inerte si se copia allí.
- El destino del mapa se ajusta: P1 fuera hasta medir P0; P6/P7 siguen tras la release base.
- La matriz de compatibilidad con los 26 mods sigue siendo obligatoria; la arquitectura garantiza degradación ante un target perdido, no corrección del comportamiento.

### Criterios de aceptación (arquitectura)

1. En dedicado, el log muestra `[BMPERF] inactivo en dedicado` y ningún método tiene el owner `com.srnoob.bloodmoonperf`.
2. En cliente con `P0=true`, `EntityAsyncManager.Update` y `EnsureEntity` están parcheados; con `P0=false`, no.
3. Con `P5Level=0` no hay ningún parche de la familia `Visual`.
4. `P4=true` con `P3=false` se ignora con warning; `P3=true` con `P0=false` se ignora con warning.
5. `config.xml` ausente o malformado usa los defaults y deja warning; el juego no cae.
6. Si falta un target de una familia, esa familia se apaga y la otra sigue.
7. `mcs` compila con las referencias listadas y el DLL carga en cliente y en dedicado.
8. Smoke test en dedicado: cero parches del mod, cero excepciones nuevas.

### Riesgos

- `EntityAsyncManager` es privado; `AccessTools` puede fallar tras un update. Fail-closed lo cubre, pero P0 puede desaparecer en silencio si nadie revisa el log.
- `Harmony.GetPatchInfo` no detecta parches aplicados después del nuestro; el warning es informativo, no una garantía.
- Un prefijo que devuelve false en `Update` puede saltar prefijos de otros mods sobre el mismo método. Ninguno de los 26 instalados referencia `EntityAsyncManager`, pero la matriz debe confirmarlo en cada versión.
- La config es local por cliente: dos clientes pueden correr flags distintas; para medir hay que verificar el archivo en cada uno.
- El dedicado vanilla no valida la inertidad en cada run; solo el smoke test.

### Límites con otros tickets

- **10 (medición):** protocolo, banco y umbrales; este ticket solo fija cómo se instala y qué flags existen.
- **11 (release):** decide los valores finales de los flags, el orden de activación y el rollback; aquí queda el mecanismo.
- **03 (P1):** cerrado fuera de alcance; una feature de servidor futura sería una familia nueva y un ticket nuevo.
- **P6/P7:** fuera de esta release; no cambian el ensamblado.
