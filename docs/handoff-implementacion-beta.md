# Handoff: implementar y publicar BloodMoonPerf 0.9.0-beta.1

**Estado:** contrato cerrado. Este documento es el prompt operativo para el agente que implementa; no es código de producción.
**Fecha:** 30-nov-2026.
**Ventana:** beta pública antes del domingo 6-dic-2026, 20:00 COT; smoke de join a las 21:00; Luna de Sangre 22:00–22:30 COT.
**Juego:** 7 Days to Die V3.4.0 (b10), Linux, Mono.
**Fuentes primarias:** `.scratch/bloodmoon-perf-release/research/01-superficie-cola.md`, `02-superficie-visual.md`, `03-scaffold-build.md`, `04-runbook-banco.md`; `docs/protocolo-medicion.md`; mapa anterior `.scratch/bloodmoon-perf/map.md`.

> Regla de oro: si el código y este documento discrepan, gana este documento. Si el juego instalado no coincide con las firmas o el hash, el mod se apaga; no se improvisa un parche.

---

## 0. Decisiones que no se reabren sin el usuario

1. Se publica una **beta/RC usable**, no la 1.0.0. La 1.0.0 exige tres pasadas de 7-8 jugadores y no se finge.
2. **P0 se divide en dos flags:** `DrainReady` (seguro) y `NoSyncLoad` (experimental, riesgo de null).
3. **P3, P0 y P5 de cola/animación solo en cliente puro.** Host/SP y dedicado quedan inertes para la cola; P5 nivel 3 puede aplicar a zombis locales de host/SP.
4. **P3 y P4 no son defaults del beta.** Se implementan detrás de flags, apagados, y solo se encienden si la evidencia los respalda. `NoSyncLoad` tampoco es default.
5. **P5 nivel 2 es el candidato a default** si pasa rendimiento y smoke. Nivel 1 (ragdoll) es experimental y apagado. Nivel 3 es para host/SP. Nivel 4 es un modo de test, nunca default.
6. **Versión:** `0.9.0-beta.1`; `ModInfo Version=0.9.0` (numérica); tag `v0.9.0-beta.1`; zip `BloodMoonPerf-0.9.0-beta.1.zip`.
7. **Distribución:** repo público `srnoob2570/7D2D-bloodmoon-perf`, licencia MIT, GitHub Release marcado como prerelease. Export limpio: no se publica `.scratch`, `.commit`, logs, saves, los 26 mods, IPs ni SteamIDs.
8. **No-go:** si P0 `DrainReady` pierde entidades, duplica callbacks o degenera el frame >2%, no hay release. Si falta el smoke mínimo, no hay release público. Si falta el banco, se puede publicar solo con aprobación explícita del usuario y etiquetado como “sin evidencia de banco”; por defecto, no.

---

## 1. Contexto y fuentes

### 1.1 Instalación de referencia

| Dato | Valor |
| --- | --- |
| Juego | `/home/srnoob/.local/share/Steam/steamapps/common/7 Days To Die` |
| Ensamblado | `7DaysToDie_Data/Managed/Assembly-CSharp.dll` |
| SHA-256 de `Assembly-CSharp.dll` | `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2` |
| Serial del juego | `Constants.cVersionInformation.SerializableString == "V.3.40.10"` |
| Harmony | `Mods/0_TFP_Harmony/0Harmony.dll`, HarmonyX 2.13.0.0 |
| C# decompilado | `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` (23 MB); usar las líneas de los research, no las de decompilaciones viejas |
| IL de respaldo | `/tmp/opencode/b10il/assembly-csharp.il` |
| Compilador | `mcs` 6.14.1 |

`/tmp/opencode` es efímero. Si la decompilación desapareció, regenerarla con el decompilador mínimo descrito en el mapa o trabajar con el IL; no commitearla.

### 1.2 Documentos que mandan

- `docs/protocolo-medicion.md`: definiciones de 1% low, 0,1% low, frame máximo, pasadas, restauración de save, overhead.
- `research/01`: firmas, líneas, semántica de la cola, 311 llamadas a `World.GetEntity`, 30 desreferencias inseguras, tabla de parches.
- `research/02`: puntos visuales, niveles, cámara, restauración, riesgos.
- `research/03`: scaffold, build, `ModInfo`, config, roles, hash, ciclo del mod.
- `research/04`: runbook del banco, save, `SandboxCode`, `pp`, `taskset`, evidencia, bloqueo del save.

---

## 2. Objetivo, alcance y no-objetivos

### 2.1 Objetivo

Publicar una beta pública de `BloodMoonPerf` que un grupo de 2-8 personas pueda instalar en clientes Linux/Windows de 7DTD b10 y usar en la Luna de Sangre del domingo 6-dic-2026, con:

- build reproducible y DLL cargable;
- P0 `DrainReady` medido y seguro;
- P5 nivel 2 medido y con smoke visual, si pasa;
- flags experimentales apagados y documentados;
- Diagnostics opcional;
- README, config, LICENSE MIT, CHANGELOG, zip y SHA-256;
- evidencia de banco y smoke registrada, sin afirmar la 1.0.0.

### 2.2 No-objetivos

- No se implementa P1, P6 ni P7.
- No se promete rendimiento de servidor dedicado ni de host/SP.
- No se toca gameplay, IA, loot, recetas ni balance.
- No se da soporte a EAC activo: con EAC, `SkipWithAntiCheat=true` hace que el mod se omita; el usuario debe jugar sin EAC.
- No hay hot reload: cambiar config exige reiniciar.
- No se publica la 1.0.0 ni se simulan las tres pasadas reales.
- No se publican los 26 mods, saves, logs ni datos personales.

### 2.3 Definición de “beta usable”

La beta es usable si:

1. El cliente carga el mod sin excepciones y muestra `[BMP]` con versión, rol y flags.
2. Un cliente puro puede entrar a un dedicado, jugar una BM de 10 minutos y salir sin crash ni entidad perdida visible.
3. La config permite apagar todo y volver al comportamiento vanilla.
4. El zip se instala copiando una carpeta y se desinstala borrándola.
5. La release dice exactamente qué se midió y qué no.

---

## 3. Vocabulario del contrato

| Término | Definición operativa |
| --- | --- |
| **Cliente puro** | Proceso no dedicado, con mundo cargado y `World.IsRemote() == true`. Es el único rol donde P0/P3/P4 aplican. |
| **Host/SP** | Proceso no dedicado con `World.IsRemote() == false`; el servidor corre en el mismo proceso. P5 nivel 3 puede aplicar a zombis locales; la cola no se toca. |
| **Dedicado** | `GameManager.IsDedicatedServer == true`. El mod carga pero no registra parches de gameplay; es inerte. |
| **Handle** | `EntityAsyncManager.EntityCreateHandle`, con `op` (`EntityFactory.CreateEntityOperation`), `IsCompleted`, `Entity`, `Id`. |
| **Listo** | `handle.op.IsLoadingComplete == true`; `TryComplete()` puede completar. |
| **Completado** | `handle.IsCompleted == true`; `CompleteEntity` ya corrió (o se marcó antes de fallar). |
| **Completar** | `TryComplete()` → `CompleteEntity()` → callback → `OnCreateEntityRequestFinalized`. |
| **Profundidad de cola** | `requestQueue.Count`; O(1), sin allocación. |
| **Profundidad de mapa** | `requestIdMap.Count`; O(1), sin allocación. |
| **Brazo** | Configuración medida: control, DrainReady, DrainReady+P3, P5 nivel 2, etc. |
| **Pasada** | Una corrida de 10 minutos con save restaurado y evidencia propia. |
| **1% low / 0,1% low** | Percentiles de frame time del protocolo; no inventar otra definición. |
| **Fail-closed** | Ante duda de versión, firma, config o parche, la feature queda apagada; nunca se aplica a medias. |

---

## 4. Layout del repositorio y build

### 4.1 Árbol

```text
src/
  BloodMoonPerfMod.cs        # IModApi, lifecycle, rol, versión, config, Harmony
  Config.cs                  # parseo y validación; inmutable
  Diagnostics.cs             # CSV, contadores, flush
  QueuePatches.cs            # P0/P3/P4: Update, EnsureEntity, StartCreateEntity, finalización
  VisualPatches.cs           # P5: StartRagdoll, AvatarZombieController.Update/LateUpdate, EModelBase.LateUpdate
  Visibility.cs              # cámara, frustum, bounds conservador
BloodMoonPerf/
  ModInfo.xml
  config.xml
  BloodMoonPerf.dll          # salida de build; ignorada por git
scripts/
  build.sh
  install.sh
  package.sh
docs/
  handoff-implementacion-beta.md   # este documento; no se publica
  instalacion.md                   # documentación pública
  configuracion.md                 # documentación pública
README.md
LICENSE
CHANGELOG.md
.gitignore
```

Mantener `src/` plano. No crear `.csproj`, `bin/`, `obj/` ni submódulos.

### 4.2 Build

`scripts/build.sh` debe:

1. Resolver `GAME` (por defecto la ruta de Steam) y `MANAGED`.
2. Fallar con un mensaje claro si falta `Assembly-CSharp.dll`, `LogLibrary.dll`, `0Harmony.dll`, `netstandard.dll`, `UnityEngine.CoreModule.dll`, `UnityEngine.AnimationModule.dll` o `System.Xml.Linq.dll`.
3. Compilar con `mcs`, sin `0Harmony.dll` propio.
4. Copiar `ModInfo.xml` y `config.xml` a `BloodMoonPerf/` si no están.
5. No copiar `.pdb`, fuentes ni DLLs de terceros.

Comando de referencia (adaptar rutas si cambian):

```bash
GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
MANAGED="$GAME/7DaysToDie_Data/Managed"
HARMONY="$GAME/Mods/0_TFP_Harmony/0Harmony.dll"
OUT="BloodMoonPerf/BloodMoonPerf.dll"

mcs -target:library -langversion:latest -optimize+ -warn:4 \
  -out:"$OUT" \
  -lib:"$MANAGED" -lib:"$(dirname "$HARMONY")" \
  -r:Assembly-CSharp.dll \
  -r:LogLibrary.dll \
  -r:0Harmony.dll \
  -r:UnityEngine.CoreModule.dll \
  -r:UnityEngine.AnimationModule.dll \
  -r:netstandard.dll \
  -r:System.Xml.Linq.dll \
  src/*.cs
```

Notas verificadas:

- Sin `netstandard.dll` falla con `CS0012`.
- `mcs` 6.14 no compila C# 8+; usar C# 7.3 o inferior.
- `UnityEngine.AnimationModule.dll` es necesario para `Animator`/`AnimatorCullingMode`.
- `Camera`, `Plane` y `GeometryUtility` están en `CoreModule`; no añadir `PhysicsModule` salvo que el código use colliders.
- El assembly queda en versión `0.0.0.0`; la versión visible es la de `ModInfo.xml`. Opcional: `[assembly: AssemblyVersion("0.9.0.0")]`.

### 4.3 `ModInfo.xml` (V2)

La raíz V2 es `<xml>`, no `<ModInfo>`. Cada campo es un elemento con atributo `value`. `Version` debe ser numérica; la etiqueta beta va en `DisplayName` y en el log.

```xml
<?xml version="1.0" encoding="UTF-8" ?>
<xml>
  <Name value="BloodMoonPerf" />
  <DisplayName value="BloodMoonPerf 0.9.0 beta 1" />
  <Description value="Cliente: cola de entidades y animacion de zombis. Beta; leer README." />
  <Author value="srnoob" />
  <Version value="0.9.0" />
  <Website value="https://github.com/srnoob2570/7D2D-bloodmoon-perf" />
  <SkipWithAntiCheat value="true" />
</xml>
```

- `Name` y `DisplayName` son obligatorios; `Name` solo `[0-9a-zA-Z_-]`.
- `SkipWithAntiCheat=true` para que un cliente con EAC omita el mod limpiamente.
- No incluir `0Harmony.dll`; lo aporta `0_TFP_Harmony`.
- No usar `Config/`: la config propia va en la raíz del mod.

### 4.4 Instalación y empaquetado

Cliente Linux:

```bash
mkdir -p "$HOME/.local/share/7DaysToDie/Mods/BloodMoonPerf"
cp BloodMoonPerf/ModInfo.xml BloodMoonPerf/config.xml BloodMoonPerf/BloodMoonPerf.dll \
  "$HOME/.local/share/7DaysToDie/Mods/BloodMoonPerf/"
```

Dedicado: copiar la misma carpeta a `<juego>/Mods/BloodMoonPerf/` o al `Mods` del `-UserDataFolder`; el mod debe quedar inerte. En el banco, el dedicado se lanza con `Mods` vacío (vanilla), salvo que el runbook diga lo contrario.

`scripts/install.sh` recibe `MODS_DIR` (por defecto el del cliente) y copia los tres archivos; no borra otros mods.

`scripts/package.sh`:

```bash
mkdir -p dist
rm -f "dist/BloodMoonPerf-0.9.0-beta.1.zip"
zip -r "dist/BloodMoonPerf-0.9.0-beta.1.zip" \
  BloodMoonPerf/ModInfo.xml BloodMoonPerf/config.xml BloodMoonPerf/BloodMoonPerf.dll \
  README.md LICENSE
sha256sum "dist/BloodMoonPerf-0.9.0-beta.1.zip" > "dist/SHA256SUMS.txt"
```

El zip contiene la carpeta `BloodMoonPerf/` y los docs de usuario. No contiene fuentes, `.pdb`, `0Harmony.dll`, saves ni logs.

---

## 5. Ciclo de vida y fail-closed

### 5.1 `InitMod`

`InitMod` corre en `GameManager.Awake`, antes de que exista el mundo. Orden obligatorio:

1. Log `[BMP] init version=0.9.0-beta.1 game=<serial> dedicated=<bool>`.
2. Leer `GameManager.IsDedicatedServer` (válido en este punto). No usar `ConnectionManager.IsServer/IsClient` aquí: todavía valen `false`.
3. Verificar `Constants.cVersionInformation.SerializableString == "V.3.40.10"`. Si no coincide, log de error y `return` sin parches.
4. Calcular SHA-256 de `typeof(GameManager).Assembly.Location` y comparar con `749676b9...`. Si no coincide o `Location` está vacío, log de error y `return` sin parches.
5. Cargar `config.xml` desde `mod.Path`. Si falta, usar defaults y advertir; si está malformado o el root no es `BloodMoonPerf`, log de error y `return` sin parches.
6. Validar flags y dependencias (§6.1). Una feature inválida se apaga; no se aplica a medias.
7. Si es dedicado: registrar solo el log de rol y `ModEvents.GameShutdown` para flush; no registrar parches de cola ni visuales. El dedicado queda inerte.
8. Si no es dedicado: crear `new Harmony("com.srnoob.bloodmoonperf")`, resolver los métodos de las features habilitadas y registrar solo esas. Nunca `PatchAll`.
9. Registrar `ModEvents.GameStarting` (log de `AsServer`), `WorldShuttingDown` (soltar referencias) y `GameShutdown` (flush, `UnpatchSelf`).
10. Log de una línea por feature: `on/off`, motivo, cantidad de parches.

No lanzar excepciones desde `InitMod`: el loader las captura pero el mod queda a medio inicializar. Envolver el cuerpo en `try/catch`, loguear y dejar el mod inerte.

### 5.2 Rol en runtime

`InitMod` no puede saber si un proceso no dedicado es host/SP o cliente puro. Por eso:

- Los parches de cola/visual se instalan en todo proceso no dedicado, pero cada prefijo consulta `IsPureClient()` en runtime:
  ```text
  GameManager.Instance != null
  && GameManager.Instance.World != null
  && GameManager.Instance.World.IsRemote()
  ```
- Si el mundo aún no existe, el prefijo devuelve `true` (comportamiento vanilla).
- En host/SP, `World.IsRemote()` es `false`: P0/P3/P4 quedan inertes. P5 nivel 3 puede aplicar a zombis locales; niveles 1/2 no.
- En dedicado no se instalan parches; no hay costo por frame.

### 5.3 Matriz fail-closed

| Falla | Acción |
| --- | --- |
| Serial o hash no coincide | No parchear; mod inerte; log de error. |
| `config.xml` ausente | Defaults (todo off), warning; el mod sigue. |
| `config.xml` malformado o root incorrecto | No parchear; log de error. |
| `0Harmony` ausente o versión incompatible | No parchear; log de error. |
| Método/firma de una feature ausente | Esa feature queda off; las demás siguen; log de error. |
| P3 habilitado sin `DrainReady` | P3 off; warning. |
| P4 habilitado sin P3 | P4 off; warning. |
| P5 nivel 4 sin `AllowTestMode` | P5 nivel 0; error. |
| Ruta de Diagnostics no escribible | Diagnostics off; warning. |
| Excepción runtime en prefijo P5 | Ejecutar original, contar, log una vez; tras 10 errores, nivel off. |
| Excepción runtime en P0/P3 | Reencolar lo no procesado y propagar; contar; tras 3 errores, `DrainReady` off. |
| Cola crece sin drenar con P3 | Tras 5 s con `queue_depth > 512` y `budget_stops > 0`, P3 off; log de error. |

No se recarga la config. Cambiar un flag exige reiniciar el proceso.

### 5.4 Limpieza

- `WorldShuttingDown`: soltar referencias al mundo, cámara y listas; no tocar entidades.
- `GameShutdown`: flush del CSV, cerrar `StreamWriter`, `UnpatchSelf()`, log de resumen.
- No retener `Entity`, `EModelBase`, `EntityCreateHandle` ni `World` después del apagado.
- No hacer pooling de entidades ni de modelos.

### 5.5 Logging

- Prefijo `[BMP]`.
- Una línea por transición: init, rol, config, feature on/off, parche faltante, primer error, resumen de shutdown.
- Nunca por frame, por entidad ni por ítem.
- No loguear `handle.DebugInfo` en el scheduler: `ecd.ToString()` aloca.
- `Log.Out` para información, `Log.Warning` para config/feature apagada, `Log.Error` para fail-closed.

---

## 6. Contrato de cola (P0/P3/P4)

### 6.1 Tabla de parches

Todos los parches se registran con `Harmony.Patch` explícito, prioridad `Priority.Normal`, id `com.srnoob.bloodmoonperf`. Resolver el `MethodInfo` con `AccessTools.Method` y comprobar `null` antes de parchear.

| ID | Objetivo | Firma / línea | Tipo | Se instala si | Runtime | Propósito |
| --- | --- | --- | --- | --- | --- | --- |
| Q1 | `EntityAsyncManager.Update` | `public void Update()` — `:130267` | Prefijo que devuelve `false` | `DrainReady` o P3 o P4 | Cliente puro | Reemplaza el FIFO estricto por drenaje de listos, presupuesto y fairness. |
| Q2 | `EntityAsyncManager.EnsureEntity` | `public void EnsureEntity(int _entityId)` — `:130295` | Prefijo que devuelve `false` | `NoSyncLoad` | Cliente puro | Quita `WaitForComplete`; completa solo si ya está listo. |
| Q3 | `EntityAsyncManager.StartCreateEntity` | `public EntityCreateHandle StartCreateEntity(EntityCreationData _ecd, Action<EntityCreateHandle> _onComplete = null)` — `:130255` | Postfijo | P4 | Cliente puro | Clasifica el handle recién encolado. |
| Q4 | `EntityAsyncManager.OnCreateEntityRequestFinalized` | `public void OnCreateEntityRequestFinalized(int id)` — `:130306` (publicized private) | Postfijo | P4 | Cliente puro | Limpia la categoría del handle finalizado. |
| Q5 | `EntityAsyncManager.CompletePendingCreateTasks` | `public void CompletePendingCreateTasks()` — `:130312` | Prefijo + postfijo | `DrainReady` o P4 | Cliente puro | Marca `_queueClearing`, impide reencolar durante el vaciado, limpia categorías. |
| Q6 | `EntityCreateHandle.WaitForComplete` | `public void WaitForComplete()` — `:130230` | Prefijo + postfijo | Diagnostics | No dedicado | Cuenta y mide sync loads reales; no cambia comportamiento. |
| Q7 | `GameManager.gmUpdate` | `private void gmUpdate()` — call site `:521043` | Postfijo | Diagnostics | No dedicado | Muestreo 1 Hz del CSV; no cambia comportamiento. |

No se parchean `World.GetEntity`, `TryComplete` ni `CompleteEntity`. `EnsureEntity` es el único punto necesario para `NoSyncLoad`; `World.GetEntity` tiene 311 llamadores y parchearlo amplía la superficie sin ganancia.

### 6.2 Q1: `DrainReady`

**Semántica.** El `Update` vanilla solo mira la cabeza: si no está lista, hace `break` y bloquea a todos los de detrás. `DrainReady` procesa un snapshot acotado de la cola y permite que un handle listo detrás de una cabeza lenta se complete.

**Algoritmo (pseudocódigo normativo):**

```text
Prefix(EntityAsyncManager m):
  if !config.DrainReady or !IsPureClient(): return true
  if _inUpdate: _reentrant_skips++; return false
  _inUpdate = true
  try:
    n = m.requestQueue.Count
    if n == 0: return false
    ensure snapshot array capacity >= n
    m.requestQueue.CopyTo(snapshot, 0)
    repeat n times: m.requestQueue.Dequeue()
    started = Stopwatch.GetTimestamp()
    i = 0
    while i < n:
      if _queueClearing: break
      h = snapshot[i]
      if h == null: i++; continue
      if h.IsCompleted:
        P4_RemoveCategory(h)
        i++; continue
      if config.P3 and elapsed_ms(started) >= budget_ms:
        counters.budget_stops++
        break
      t0 = Stopwatch.GetTimestamp()
      try:
        completed = h.TryComplete()
      catch:
        counters.exceptions++
        for j = i to n-1: m.requestQueue.Enqueue(snapshot[j])
        rethrow
      record_completion_time(elapsed_ms(t0))
      if completed:
        P4_RemoveCategory(h)
      else:
        m.requestQueue.Enqueue(h)
      i++
    for j = i to n-1:
      if !_queueClearing: m.requestQueue.Enqueue(snapshot[j])
    return false
  finally:
    _inUpdate = false
```

**Invariantes:**

1. Se procesan como máximo los `n` handles del snapshot. Los handles encolados durante callbacks quedan en `requestQueue` y no se visitan hasta el siguiente frame.
2. La rama `IsCompleted` se conserva: un handle completado por `EnsureEntity` sigue en la cola y debe descartarse sin volver a llamar a `CompleteEntity`.
3. `TryComplete` se llama como máximo una vez por handle y por pasada. Si devuelve `false`, el handle se reencola y se reintenta en el siguiente frame.
4. `OnCreateEntityRequestFinalized` se ejecuta exactamente una vez por handle completado, dentro del `finally` de `TryComplete`; el scheduler no lo duplica.
5. Si `TryComplete` lanza, se reencolan el handle actual y los no procesados, y la excepción se propaga. No se traga la excepción.
6. Si `_queueClearing` está activo, no se reencola nada; el vaciado de apagado manda.
7. No se toca `requestIdMap` directamente. Solo `TryComplete`/`EnsureEntity` lo modifican.
8. No se asigna memoria por frame después del warmup del array. El array crece solo cuando la cola supera su capacidad.
9. El callback de un handle puede llamar a `StartCreateEntity` o a `World.GetEntity`; el scheduler no asume que la cola no cambió.
10. El orden deja de ser FIFO estricto: un handle no listo puede ser adelantado por uno listo. Es el objetivo de P0, no un bug.

**Caso `CompletePendingCreateTasks`:** Q5 pone `_queueClearing=true` antes del vaciado y lo baja en el postfijo. Si se llama desde un callback, Q1 deja de procesar y no reencola; el apagado limpia el mapa. No se debe intentar completar después del vaciado.

**Reentrancia:** si un callback volviera a llamar a `Update`, el guard `_inUpdate` devuelve `false` sin hacer nada y cuenta `reentrant_skips`. El vanilla no lo hace; es una defensa.

### 6.3 Q2: `NoSyncLoad`

**Semántica.** El vanilla `EnsureEntity` hace `WaitForComplete()` y fuerza `Resources.Load`/`CompleteNow` en el hilo principal. `NoSyncLoad` deja de esperar: si el handle ya está listo, lo completa; si no, lo deja pendiente y `World.GetEntity` devuelve `null`.

**Algoritmo:**

```text
Prefix(EntityAsyncManager m, int id):
  if !config.NoSyncLoad or !IsPureClient(): return true
  if !m.requestIdMap.TryGetValue(id, out h): return false
  if h.IsCompleted:
    m.requestIdMap.Remove(id)      # no-op si el finally ya lo sacó
    return false
  if h.TryComplete():
    m.requestIdMap.Remove(id)
    return false
  counters.pending_null++           # el handle sigue en el mapa y la cola
  return false
```

**Invariantes:**

1. No se llama a `WaitForComplete`, `CompleteNow` ni `Resources.Load`.
2. No se loguea el warning “force spawning pending entity” por llamada.
3. Si `TryComplete` devuelve `false`, el id permanece en `requestIdMap` y el handle en `requestQueue`; no se pierde.
4. Si `TryComplete` lanza, se propaga; el `finally` del handle decide si saca el id.
5. `World.GetEntity` no se parchea: devuelve lo que haya en `Entities`, normalmente `null` mientras está pendiente.
6. **No es default del beta.** Es experimental.

**Riesgo de null.** La auditoría estática de `World.GetEntity` encontró 311 llamadas y 30 desreferencias sin guarda: 5 en la misma expresión y 25 asignaciones. La lista completa está en `research/01 §6.2`. Los caminos de cliente más críticos:

| Zona | Por qué |
| --- | --- |
| `ProjectileManager.AddProjectileItem` (`:549735`, `:549742`) | Proyectiles cuyo dueño aún está pendiente. |
| `EntityItem.OnCollectLocal` (`:141239`) | Recoger loot. |
| `EntityDrone.OnCollectLocal` (`:135920`) | Recoger dron. |
| `EntityTurret.OnCollectLocal` (`:151905`) | Recoger torreta. |
| `EntityVehicle.OnCollectLocal` (`:155264`) | Recoger vehículo. |
| `NetPackageQuestObjectiveUpdate.HandlePlayer` (`:236509`) | Paquete de objetivo en cliente. |
| Rama cliente de `NetPackageNPCQuestList.ProcessPackage` (`:233785`, `:233792`) | Diálogo/quest de trader. |
| `NetPackageQuestGotoPoint.ProcessPackage` (`:236317`) | Punto de objetivo. |

**Regla de release:**

- `NoSyncLoad=false` en la config publicada. El beta no lo enciende.
- Si se implementa para laboratorio, solo se prueba con las 8 zonas anteriores guardadas y la lista de 30 auditada; aun así no se publica encendido.
- Para la 1.0.0, o se guardan los 30 sitios (o se demuestra que son inalcanzables con un id pendiente), o `NoSyncLoad` no entra en los defaults.

### 6.4 P3: presupuesto de finalización

P3 no añade un parche: usa Q1 y el mismo snapshot.

| Regla | Valor |
| --- | --- |
| Rol | Cliente puro. |
| Requisito | `DrainReady=true`. |
| Default | `false`. |
| Presupuesto | `BudgetMilliseconds`, default 2,0; rango 0,5–5,0. |
| Medición | `Stopwatch.GetTimestamp` al empezar la pasada; se comprueba **antes** de cada `TryComplete`. |
| Tipo | Blando: un `CompleteEntity` puede exceder el presupuesto; no se interrumpe a mitad. |
| Al agotar | Se reencola el handle actual y los no procesados; `budget_stops++`; se sale sin excepción. |
| Efectividad | Solo es plena con `NoSyncLoad=true`; sin él, `EnsureEntity` sigue completando fuera del presupuesto. Diagnostics debe marcar `p3_partial=true`. |
| Fail-closed | Si `queue_depth > 512` durante 5 s con `budget_stops > 0`, P3 se apaga en runtime; no se descartan handles. |

**Invariantes:** no se pierde ningún handle; no se llama a `TryComplete` dos veces en la misma pasada; el presupuesto no cambia el orden de los que sí se completan; la excepción se propaga y se reencola.

**Aceptación:** con P3 on, el p99 de la pasada de `Update` no debe superar `budget_ms + max_completion_ms` de forma sostenida; no debe haber entidades perdidas ni excepciones; si no hay mejora medible, el default es off y no se reclama.

### 6.5 P4: fairness (opcional)

P4 es opcional. Si no se implementa antes del 4-dic, se documenta como “no incluido” y `Fairness.Enabled` queda ausente o apagado; no se finge.

| Elemento | Contrato |
| --- | --- |
| Requisito | P3 on; si P3 off, P4 off. |
| Default | `false`; nunca default del beta. |
| Categorías | `Zombie`, `Loot`, `FallingBlock`, `Item`, `Other`. |
| Clasificación | Postfijo Q3: `handle.op.ec` ya resuelto. Precedencia: falling block → item → loot → zombie → other. Zombie: `typeof(EntityZombie).IsAssignableFrom(ec.classname)` o `ec.bIsEnemyEntity`; item: `typeof(EntityItem)`; loot: `typeof(EntityLootContainer)`; falling: `typeof(EntityFallingBlock)`/`EntityFallingTree` o ids especiales. |
| Estructura | `Dictionary<EntityCreateHandle, Category>` lateral; no se guarda en el handle. |
| Limpieza | Q4 y Q5; además Q1 al completar/descartar. No debe crecer sin límite. |
| Turnos | Round-robin estático entre las cinco categorías; como máximo un completion por categoría por frame (5/frame), siempre dentro del presupuesto P3. |
| No listo | Un handle no listo en la cabeza de su categoría se rota al final de esa categoría y se pasa a la siguiente; no bloquea a las demás. |
| Nuevos | Los handles creados durante callbacks se clasifican con Q3 y se procesan en el siguiente frame. |
| Contadores | `p4_pending_<cat>`, `p4_completed_<cat>`, `p4_max_wait_frames`. |
| Aceptación | Ningún handle listo espera más de 5 frames bajo carga de banco; sin entidades perdidas; sin excepciones. Si no se cumple, P4 off. |

No hay claim de FPS para P4. Solo cambia el orden; si no hay mejora de 1% low o de picos, no se enciende.

### 6.6 Contadores de cola

| Contador | Tipo | Dónde |
| --- | --- | --- |
| `queue_depth` | int | `requestQueue.Count` al muestrear. |
| `map_depth` | int | `requestIdMap.Count` al muestrear. |
| `completed_interval`, `completed_total` | long | Q1, `TryComplete` true. |
| `skipped_interval`, `skipped_total` | long | Q1, `TryComplete` false. |
| `budget_stops_interval` | long | P3. |
| `exceptions_total` | long | Q1/Q2/P5. |
| `reentrant_skips` | long | Guard de Q1. |
| `pending_null` | long | Q2, `TryComplete` false. |
| `p3_disabled` | bool | Fail-closed de P3. |
| `complete_p50_ms`, `complete_p99_ms`, `complete_max_ms` | double | Medición de Q1; `-1` si P0 off. |
| `sync_loads_interval`, `sync_load_total`, `sync_load_ms_interval` | long/double | Q6, solo Diagnostics. |

Todos los contadores se leen/escriben en el hilo principal; no hace falta `Interlocked` salvo que se añada un hilo. No usar LINQ ni `string.Format` por frame.

---

## 7. Contrato visual (P5)

### 7.1 Niveles

| Nivel | Nombre | Default | Parches | Condición | Restauración |
| --- | --- | --- | --- | --- | --- |
| 0 | Off | Sí | Ninguno | — | — |
| 1 | Ragdoll remoto off-camera | No | Q8 `EModelBase.StartRagdoll` | Cliente puro, zombi remoto, muerto, fuera de cámara | No se restaura; el cadáver se va tras `timeStayAfterDeath`. |
| 2 | Animación remota off-camera | Candidato | Q9 `AvatarZombieController.Update`; Q10 `ResetAnimations` postfijo | Cliente puro, zombi remoto, fuera de cámara | Automática: el siguiente `Update` al volver a cámara; no hay estado persistente. |
| 3 | 2 + cosmético local | No | Q9, Q10 y Q11 `EModelBase.LateUpdate` | Nivel 2 en cliente puro; Q11 en host/SP para zombis locales, fuera de cámara, sin ragdoll | Automática en el siguiente `LateUpdate`. |
| 4 | Test de techo | No | Q9 `Update` + Q12 `LateUpdate`; `anim.enabled=false` | Cliente puro, zombi remoto, `AllowTestMode=true` | Reinicio; no es un modo de juego. |

Los niveles no son acumulativos salvo el 3, que incluye el 2. El nivel 1 es independiente: si se quiere ragdoll y animación a la vez, no hay nivel para eso; se documenta la limitación.

### 7.2 Tabla de parches visuales

| ID | Objetivo | Firma / línea | Tipo | Condición | Efecto |
| --- | --- | --- | --- | --- | --- |
| Q8 | `EModelBase.StartRagdoll` | `public bool StartRagdoll(float stunTime)` — `:162418` (publicized private; **devuelve bool**) | Prefijo con `ref bool __result` | Nivel 1, cliente puro, `entity is EntityZombie`, `entity.isEntityRemote`, `entity.IsDead()`, fuera de cámara | `__result=false; return false;` aborta el ragdoll. |
| Q9 | `AvatarZombieController.Update` | `public override void Update()` — `:20923` | Prefijo `return false` | Nivel 2: cliente puro, remoto, fuera de cámara. Nivel 4: cliente puro, cualquier remoto | Nivel 2: no ejecuta `base.Update`, timers ni Animator lógico. Nivel 4: deshabilita `anim.enabled` una vez y salta la actualización. |
| Q10 | `AvatarZombieController.ResetAnimations` | `public override void ResetAnimations()` — `:21054` | Postfijo | Nivel ≥2, cliente puro, remoto | Reafirma `anim.cullingMode = CullUpdateTransforms`; nunca `CullCompletely`. |
| Q11 | `EModelBase.LateUpdate` | `public virtual void LateUpdate()` — `:162096` | Prefijo `return false` | Nivel ≥3, zombi local (`!isEntityRemote`), fuera de cámara, `!IsRagdollActive`, `!ragdollIsBlending` | Ahorra crouch/look-at; no toca Animator. |
| Q12 | `AvatarZombieController.LateUpdate` | `public void LateUpdate()` — `:20986` (publicized protected) | Prefijo `return false` | Nivel 4, test, remoto | Evita tocar un Animator deshabilitado; solo test. |

`AvatarZombieController.LateUpdate` **no se parchea en los niveles 1-3**. Es el que sostiene muerte, levantada y nozzle particles; saltarlo en juego normal rompe el estado. En nivel 4 se salta solo porque es un test de techo, nunca default.

### 7.3 Detección de cámara

No existe `Entity.getBounds()` verificada en b10. Usar un bounds conservador:

```text
IsCameraVisible(Entity e):
  player = GameManager.Instance?.World?.GetPrimaryPlayer()
  cam = player?.playerCamera
  if cam == null or e == null: return true
  if planes == null: planes = new Plane[6]
  GeometryUtility.CalculateFrustumPlanes(cam, planes)
  center = e.position + Vector3.up * 1.0f
  bounds = new Bounds(center, new Vector3(6f, 6f, 6f))   # 3 m de semiextensión
  return GeometryUtility.TestPlanesAABB(planes, bounds)
```

Reglas:

- `EntityPlayerLocal.playerCamera` está en `:144139`; no usar `Camera.main`.
- Si `player`, `cam`, `World` o `e` son null, **visible = true** y no se salta nada.
- Si el cálculo lanza, visible = true; contar `visual_errors`; tras 10 errores, nivel off.
- No usar `Renderer.isVisible` como sustituto de la cámara: su semántica runtime no está verificada.
- No asignar `Plane[6]` por frame; reutilizar el array. `Bounds` es struct, no aloca.
- El cubo de 3 m es deliberadamente conservador: mejor no saltar un zombi en el borde que hacerlo desaparecer.

### 7.4 Nivel 1: ragdoll remoto

- Solo se salta `StartRagdoll` de un zombi **muerto**, **remoto** y **fuera de cámara**. Los knockdowns y stuns no se tocan.
- `StartRagdoll` devuelve `bool`; el prefijo debe asignar `__result=false` además de devolver `false`. Devolver `false` sin asignar `__result` deja el valor por defecto, que en un bool es `false`, pero asignarlo es explícito y obligatorio por contrato.
- Saltarlo deja el cadáver en su última pose. No se reintenta al volver a cámara porque `OnDeath` no se repite. El cadáver desaparece tras `timeStayAfterDeath` (~10 s en BM).
- Aceptación visual: el smoke debe incluir un cadáver off-camera que luego entre en cámara; si se ve inaceptable, nivel 1 no se publica. Documentar el límite.
- Host/SP: `isEntityRemote == false`; el ragdoll local se conserva. Dedicado: inerte.
- No se congela el ragdoll ni se sustituye por `StartDeathAnimation` en el beta; esas variantes quedan fuera.

### 7.5 Nivel 2: animación remota

- Prefijo Q9: si el zombi es remoto y está fuera de cámara, no ejecutar `Update`. Se congela el estado de animación y los timers (`actionTimeActive`, `attackPlayingTime`, `timeSpecialAttack2Playing`, `timeRagePlaying`).
- `LateUpdate` se mantiene: actualiza layer state, nozzle particles, muerte y levantada. No se salta.
- Al volver a cámara, el siguiente `Update` reanuda; no hay estado persistente que restaurar. Puede haber un salto de pose; el smoke lo evalúa.
- Q10 reafirma `CullUpdateTransforms` en `ResetAnimations` para que un knockdown no deje el Animator en `AlwaysAnimate`. Nunca `CullCompletely`.
- Solo cliente puro: en host/SP los zombis son locales; Q9 no les aplica.
- Es el candidato a default del beta si pasa rendimiento y smoke.

### 7.6 Nivel 3: cosmético local

- Prefijo Q11 de `EModelBase.LateUpdate` para zombis **locales** (`!isEntityRemote`), fuera de cámara, sin ragdoll (`!IsRagdollActive`) y sin blending (`!ragdollIsBlending`).
- Ahorra `CrouchUpdate` y `LookAtUpdate`; no toca el Animator ni el LOD.
- En cliente puro no hay zombis locales: el nivel 3 se comporta como el 2. En host/SP es donde aporta.
- Al volver a cámara, el siguiente `LateUpdate` reanuda; el `lookAtBlendPer` puede saltar; aceptable.
- No apagar SMR, pelo, ojo, LOD ni `CopyChunksToUnity`; esas palancas están fuera de alcance.

### 7.7 Nivel 4: test de techo

- Requiere `AllowTestMode=true` y `Level=4`; si falta, nivel 0 y error.
- Para cada zombi remoto: deshabilitar `anim.enabled` una vez y saltar `Update` y `LateUpdate`.
- Mide el techo de CPU de la animación; puede romper muerte, ragdoll y levantada. No se usa en la BM del grupo, no es default y no se publica como recomendado.
- Requiere reinicio para volver a un nivel normal; no hay restauración en caliente.
- Documentar el resultado como “test”, nunca como mejora de gameplay.

### 7.8 Contadores y aceptación visual

| Contador | Qué mide |
| --- | --- |
| `ragdolls_skipped_interval` | Ragdolls saltados por Q8. |
| `anim_updates_skipped_interval` | `Update` saltados por Q9. |
| `late_updates_skipped_interval` | `LateUpdate` saltados por Q11/Q12. |
| `test_animators_disabled` | Animators deshabilitados en nivel 4. |
| `visual_errors` | Excepciones/fallos de cámara; si crece, nivel off. |

Aceptación:

- Rendimiento: 10% mejor en 1% low **o** 25% menos picos (p99/máximo) contra el control, con el mismo escenario y al menos una pasada válida; idealmente 3.
- Visual: sin T-pose, sin zombis congelados en cámara, sin cadáveres de pie en cámara, sin pérdida de zombis, sin crash; el retorno a cámara se recupera en ≤1 s.
- Si falla visual, el nivel no se publica; si falla rendimiento, off.
- El default es el nivel más alto que pase **rendimiento y visual**, con preferencia 2; 1 solo si 2 falla y 1 pasa; 0 si ninguno.

---

## 8. Config XML

### 8.1 Esquema

Archivo: `BloodMoonPerf/config.xml`, en la raíz del mod. Sin `Config/` y sin hot reload.

```xml
<?xml version="1.0" encoding="utf-8"?>
<BloodMoonPerf>
  <Queue DrainReady="false" NoSyncLoad="false" />
  <CompletionBudget Enabled="false" BudgetMilliseconds="2.0" />
  <Fairness Enabled="false" />
  <Visual Level="0" AllowTestMode="false" />
  <Diagnostics Enabled="false" IntervalSeconds="1.0" />
</BloodMoonPerf>
```

| Elemento / atributo | Tipo | Default | Validación | Efecto |
| --- | --- | --- | --- | --- |
| `Queue.DrainReady` | bool | `false` | `true/false` | Q1; P0 seguro. |
| `Queue.NoSyncLoad` | bool | `false` | `true/false` | Q2; experimental. |
| `CompletionBudget.Enabled` | bool | `false` | `true/false` | P3; requiere `DrainReady`. |
| `CompletionBudget.BudgetMilliseconds` | double | `2.0` | 0,5–5,0; inválido → 2,0 | Presupuesto blando. |
| `Fairness.Enabled` | bool | `false` | `true/false` | P4; requiere P3. |
| `Visual.Level` | int | `0` | 0–4; fuera → 0 | Nivel P5. |
| `Visual.AllowTestMode` | bool | `false` | `true/false` | Habilita nivel 4. |
| `Diagnostics.Enabled` | bool | `false` | `true/false` | CSV. |
| `Diagnostics.IntervalSeconds` | double | `1.0` | 0,5–60; inválido → 1,0 | Frecuencia de fila. |

Reglas:

- Si falta el archivo: defaults, warning, el mod sigue.
- Si el XML está malformado, el root no es `BloodMoonPerf` o un atributo obligatorio tiene un valor no parseable: **no parchear**, log de error. `XmlFile` no lanza en XML malformado; comprobar `Loaded`/`XmlDoc`.
- Si un elemento opcional falta: default.
- Si hay elementos/atributos desconocidos: warning y se ignoran.
- Duplicados: usar el primero y advertir; no reventar.
- `P3.Enabled && !DrainReady` → P3 off.
- `P4.Enabled && !P3.Enabled` → P4 off.
- `Visual.Level == 4 && !AllowTestMode` → nivel 0.
- No escribir la config desde el mod; no hay hot reload.

### 8.2 Defaults de desarrollo y de release

- `BloodMoonPerf/config.xml` en el repo: **todo off** (desarrollo y control).
- La config del zip se edita al cerrar la campaña, con los ganadores medidos:
  - `DrainReady=true` solo si G2 pasa y no hay regresión >2%.
  - `NoSyncLoad=false` siempre en el beta.
  - P3/P4 `false` salvo decisión explícita con evidencia; por defecto, off.
  - `Visual.Level` = nivel más alto que pase; candidato 2.
  - `Diagnostics=false`.
- La release notes deben listar los defaults exactos y por qué.

---

## 9. Diagnostics

### 9.1 Activación y archivo

- `Diagnostics.Enabled=true` en config; requiere reinicio.
- Archivo: `<mod.Path>/diagnostics/BloodMoonPerf-<yyyyMMdd-HHmmss>.csv`.
- Crear el directorio; si falla, Diagnostics off y warning.
- `StreamWriter` con `CultureInfo.InvariantCulture`, separador `,`, cabecera una vez.
- Frecuencia: cada `IntervalSeconds` (default 1,0), muestreada desde Q7.
- Flush cada 10 filas y en `GameShutdown`/`WorldShuttingDown`.
- No usar `DebugInfo`, `ecd.ToString()` ni concatenación por frame.
- `StringBuilder` reutilizado; sin LINQ.

### 9.2 Columnas

| Columna | Tipo | Fuente |
| --- | --- | --- |
| `timestamp_utc` | ISO-8601 | `DateTime.UtcNow` |
| `frame` | int | `Time.frameCount` |
| `mod_version` | string | `0.9.0-beta.1` |
| `game_version` | string | `V.3.40.10` |
| `dedicated` | bool | `GameManager.IsDedicatedServer` |
| `world_remote` | bool | `World.IsRemote()` |
| `p0_drain` | bool | config |
| `p0_nosync` | bool | config |
| `p3_enabled` | bool | config + runtime |
| `p3_partial` | bool | `P3 && !NoSyncLoad` |
| `p3_budget_ms` | double | config |
| `p4_enabled` | bool | config + runtime |
| `p5_level` | int | config |
| `p5_test` | bool | `Level==4` |
| `queue_depth` | int | `requestQueue.Count` |
| `map_depth` | int | `requestIdMap.Count` |
| `completed_interval` | long | Q1 |
| `completed_total` | long | Q1 |
| `skipped_interval` | long | Q1 |
| `budget_stops_interval` | long | P3 |
| `sync_loads_interval` | long | Q6 |
| `sync_load_total` | long | Q6 |
| `sync_load_ms_interval` | double | Q6 |
| `complete_p50_ms` | double | Q1; `-1` si no hay datos |
| `complete_p99_ms` | double | Q1; `-1` si no hay datos |
| `complete_max_ms` | double | Q1 |
| `exceptions_total` | long | Q1/Q2/P5 |
| `pending_null` | long | Q2 |
| `reentrant_skips` | long | Q1 |
| `p3_disabled` | bool | P3 |
| `ragdolls_skipped_interval` | long | Q8 |
| `anim_updates_skipped_interval` | long | Q9 |
| `late_updates_skipped_interval` | long | Q11/Q12 |
| `test_animators_disabled` | long | Q9 |
| `visual_errors` | long | P5 |

`p50/p99`: ring buffer de 1024 tiempos de completion; al escribir la fila, copiar y ordenar; resetear el intervalo. Es una asignación a 1 Hz, aceptable solo con Diagnostics on.

### 9.3 Overhead y `pp`

- Diagnostics off por default; no debe añadir parches ni asignaciones por frame.
- Overhead aceptable: ≤2% en 1% low o p99/máximo, medido con el mismo brazo, Diagnostics off vs on. Si supera, default off y documentar.
- `pp` sigue siendo la fuente de FPS y frame time; el CSV es un side stream de contadores. `pp` no tiene columnas de cola.
- `pp` manual no genera `perf_aggregate.csv`; usar el raw/`perf_analysis` del runbook y filtrar la ventana, como indica `research/04`.

---

## 10. Banco, campaña y smoke

### 10.1 Autoridad

El procedimiento detallado está en `research/04-runbook-banco.md` y `docs/protocolo-medicion.md`. Esta sección fija las decisiones y los gates; no reemplaza los comandos del runbook.

### 10.2 Escenario

- Dedicado local **vanilla** (sin los 26 mods), `taskset 4-11`, `-UserDataFolder` aislado, EAC off, telnet/puertos según runbook.
- Cliente local con los 26 mods de rendimiento + `BloodMoonPerf`, `taskset 0-3`.
- Save de día 120; BM forzada con `settime 120 21 55`; `BloodMoonEnemyCount=32` con 1 jugador → cupo 30 (`FastMin(30,32)`); tormenta `weather storm 1 pine_forest`; 10 minutos.
- `OptionsGfxLimitFpsInGame` fijo (60 en el baseline del 29/11); misma resolución, mismos settings, misma escena.
- `pp` activo; evidencia en `mediciones/<fecha>/<brazo>/run_NN/`: config, CSV de Diagnostics, raw/CSV de `pp`, logs, `medicion.md`, `hashes.txt`.

### 10.3 Save

- El save del baseline (Zucoduza/chocolatitos, 524 MB) **no está en esta máquina**. D1 debe resolverlo:
  1. Pedirlo al host y verificar hash/tamaño; o
  2. Crear un save nuevo de día 120 con el escenario del runbook y declararlo “baseline nuevo”.
- Sin save no hay banco reproducible. No se inventan números ni se reutilizan los del baseline remoto.
- Si se usa un baseline nuevo, la comparación es contra su propio control; no se afirma que reproduce la firma de 8 jugadores.
- Restaurar el snapshot antes de cada pasada; hashear `main.ttw`; no reutilizar un save modificado.

### 10.4 Brazos y pasadas

Mínimo para el beta:

| Brazo | Config | Objetivo |
| --- | --- | --- |
| A — control | mismo DLL, todo off | Baseline y overhead del mod. |
| B — P0 DrainReady | `DrainReady=true`; resto off | Seguridad y win de cola. |
| C — P5 nivel 2 | `Level=2`; cola off | Win visual/CPU. |
| D — P3 | `DrainReady=true`, `NoSyncLoad=true`, `CompletionBudget=true` | Solo laboratorio; no default. |
| E — combinación | ganadores de B/C | Defaults del release, si hay tiempo. |

- 3 pasadas por brazo, alternando A/B/C para deriva térmica; restaurar save y hashear.
- Si el tiempo solo permite 1 pasada, el beta puede publicarse con evidencia limitada, pero la release lo dice y no se llama 1.0.0.
- Si el banco no reproduce la firma (`Zom: 0` y FPS ≤15, o ≥300 sync loads), P0 se juzga en la BM real; el beta solo tiene evidencia de banco+smoke y no reclama el gate 1.0.0.

### 10.5 Análisis

- 1% low ≥30 FPS; 0,1% low ≥15 FPS; frame máximo ≤100 ms (protocolo).
- P5: 10% mejor 1% low o 25% menos picos, más visual aceptable.
- P0/P3: seguridad primero; si no hay win, se publica off y se documenta.
- No mezclar pasadas con distinto save, resolución, límite de FPS o cantidad de mods.
- Registrar la firma del baseline: sync loads, `Zom: 0`, muestras ≤15 FPS, RSS, entidades.

### 10.6 Smoke con 1-2 personas

- 1 host + 1 cliente (dos procesos o dos máquinas), 10 minutos de BM en un save de prueba.
- Probar: join/leave, muerte de zombi y ragdoll, recoger loot, tormenta, cambiar de cámara, volver a un cadáver off-camera, salir y volver a entrar.
- Pass: sin crash, sin excepción `[BMP]`, sin entidad perdida visible, sin corrupción de save, FPS estable, el cliente puede desinstalar el mod y volver a vanilla.
- Registrar logs, config, versión, hash del DLL y un `medicion.md` con hora, roles y resultado.
- Si no hay smoke, no hay release público; se puede hacer un dry-run privado, pero no se publica como beta usable.

### 10.7 Defaults del release

| Flag | Default beta | Condición |
| --- | --- | --- |
| `DrainReady` | on solo si G2 pasa | Sin pérdida de entidades ni regresión >2%. |
| `NoSyncLoad` | off | Experimental; nunca beta. |
| P3 | off | Solo laboratorio; sin claim. |
| P4 | off | Opcional; sin claim. |
| `Visual.Level` | 2 si pasa; si no, 1 si pasa; si no, 0 | Rendimiento + visual. |
| Diagnostics | off | Overhead ≤2% si se enciende. |

---

## 11. Release pública

### 11.1 Versión y artefactos

- `ModInfo Version=0.9.0`; `DisplayName=BloodMoonPerf 0.9.0 beta 1`; log `0.9.0-beta.1`.
- Tag: `v0.9.0-beta.1`.
- Zip: `dist/BloodMoonPerf-0.9.0-beta.1.zip`.
- `dist/SHA256SUMS.txt` con el hash del zip.
- GitHub Release marcado como **prerelease**; no “latest” estable.

### 11.2 Export limpio

El repo local tiene `.scratch`, `.commit`, research interno, logs y evidencia. No se publica nada de eso.

Crear un directorio temporal, copiar solo:

```text
src/
BloodMoonPerf/ModInfo.xml
BloodMoonPerf/config.xml
scripts/
docs/instalacion.md
docs/configuracion.md
README.md
LICENSE
CHANGELOG.md
.gitignore
```

No copiar: `.scratch/`, `.commit/`, `docs/handoff-implementacion-beta.md`, `docs/investigacion-tecnica.md`, `docs/protocolo-medicion.md`, `research/`, `mediciones/`, logs, saves, `dist/`, `BloodMoonPerf/BloodMoonPerf.dll` (el DLL va en el zip, no en el repo fuente), `0Harmony.dll`, `.pdb`.

Auditar antes de publicar:

```bash
grep -RInE "181\.209\.200\.110|/home/srnoob|Zucoduza|chocolatitos|steamid|7656119" \
  /tmp/bmp-public || true
```

Redactar cualquier IP, ruta personal, nombre de save o SteamID. Si aparece una credencial, parar y no publicar.

### 11.3 Documentos públicos

- `README.md`: qué hace, estado beta, instalación, configuración, defaults, límites, requisitos (b10, sin EAC), cómo reportar, licencia, aviso de que la 1.0.0 no está validada.
- `docs/instalacion.md`: cliente Linux/Windows, dedicado inerte, desinstalación, rollback.
- `docs/configuracion.md`: tabla de flags, defaults, dependencias, ejemplos, “reiniciar tras cambiar”.
- `CHANGELOG.md`: `0.9.0-beta.1` con Added/Changed/Fixed/Removed, sin promesas.
- `LICENSE`: MIT, año 2026, autor `srnoob`.
- Release notes: evidencia de banco (si existe), smoke, defaults, límites conocidos, hash, enlace a issues.

### 11.4 Crear el repo y el release

Con `gh` autenticado como el usuario correcto:

```bash
cd /tmp/bmp-public
git init
git add .
git commit -m "BloodMoonPerf 0.9.0-beta.1"
gh repo create srnoob2570/7D2D-bloodmoon-perf --public --source=. --remote=origin --push
```

Si el repo ya existe, añadir el remoto y hacer push; no forzar historia. Si `gh auth status` falla, parar y pedir al usuario; no crear el repo con otra cuenta.

Release:

```bash
gh release create v0.9.0-beta.1 \
  dist/BloodMoonPerf-0.9.0-beta.1.zip \
  dist/SHA256SUMS.txt \
  --title "BloodMoonPerf 0.9.0-beta.1" \
  --notes-file RELEASE_NOTES.md \
  --prerelease
```

Verificar:

```bash
gh release view v0.9.0-beta.1
gh release download v0.9.0-beta.1 --pattern "*.zip" --dir /tmp/bmp-verify
sha256sum -c SHA256SUMS.txt
```

El historial local (`main`, `.scratch`, `.commit`) se conserva; el repo público es un export nuevo.

### 11.5 Rollback y soporte

- Desinstalar: borrar `Mods/BloodMoonPerf/`; reiniciar.
- Apagar una feature: editar `config.xml`, reiniciar; no hay hot reload.
- Restaurar save: usar el snapshot previo; el mod no escribe saves.
- Soporte: issues con log `[BMP]`, config, versión del juego, hash del DLL, rol y pasos. Nunca pedir el save completo ni credenciales.
- Si un usuario reporta crash, pedir el log y reproducir con todo off antes de culpar al mod.

---

## 12. Orden de tareas y calendario

Un ticket por sesión; reclamar con `Status: claimed`; commit por unidad. No mezclar research, implementación y release en el mismo commit.

| Día | Fecha | Trabajo | Gate |
| --- | --- | --- | --- |
| D0 | lun 30-nov | Cerrar contratos 05/06/07 y escribir este handoff; mapa actualizado. | Contratos sin huecos; commit. |
| D1 | mar 1-dic | Scaffold, build, `ModInfo`, config, lifecycle, Diagnostics, carga en cliente y dedicado; crear/validar save día 120. | **G1:** DLL compila, carga, `InitMod` loguea, dedicado inerte, cliente puro loguea rol. |
| D2 | mié 2-dic | P0 `DrainReady`; banco A/B; corregir. | **G2:** sin entidades perdidas; sin excepción; regresión ≤2%; evidencia. |
| D3 | jue 3-dic | P5 nivel 2; P3/P4/NoSyncLoad detrás de flags off; banco C. | **G3:** P5 L2 pasa rendimiento y no rompe el smoke básico. |
| D4 | vie 4-dic | P5 niveles 1/3/4 (off), smoke visual, docs draft, RC local. | **G4:** build RC, config defaults, docs, sin bloqueos. |
| D5 | sáb 5-dic | Campaña 3 pasadas/brazo, smoke 1-2 personas, defaults, zip, SHA, dry-run de release. | **G5 go/no-go.** |
| D6 | dom 6-dic | Verificación final, publicación GitHub antes de 20:00 COT, smoke de join 21:00, BM 22:00–22:30. | Release público + BM usable. |

### 12.1 Líneas de corte

- **Si D1 no está verde:** no hay base para medir; se recorta P3/P4 y se intenta solo P0+P5 L2. Si tampoco hay build, no hay release.
- **Si D2 falla P0 `DrainReady` (pérdida/duplicado/regresión >2%):** no hay release; P0 es el seguro y su fallo es no-go.
- **Si D2 es neutro:** P0 se publica off; el beta puede seguir con P5 si hay evidencia.
- **Si D3 falla P5 L2:** se prueba nivel 1; si tampoco, P5 0 y el beta queda como P0/Diagnostics.
- **Si D4 no hay smoke:** no hay release público; se puede dejar RC privada y pedir aprobación.
- **Si D5 no hay banco:** no se publica como beta con evidencia; se puede publicar solo con aprobación explícita y etiqueta “sin banco”. Por defecto, no.
- **Si D5 no hay zip/SHA/docs:** no hay release.
- **Si el save no aparece:** crear baseline nuevo en D1; si no se puede, no hay banco y aplica la línea anterior.

### 12.2 Orden técnico

1. Scaffold + build + `ModInfo` + config + lifecycle.
2. Diagnostics mínimo (CSV, contadores, sin overhead).
3. P0 `DrainReady`; banco A/B.
4. P5 nivel 2; banco C; smoke visual.
5. P3/P4/NoSyncLoad detrás de flags, off; solo laboratorio.
6. P5 niveles 1/3/4, off; smoke.
7. Campaña, defaults, zip, SHA, docs.
8. Release GitHub y smoke de join.

No empezar por P4 ni por P5 nivel 1. El orden protege el deadline: primero lo seguro y medible.

---

## 13. Aceptación y no-go

### 13.1 Beta: definición de terminado

- [ ] Build reproducible con `scripts/build.sh`; DLL carga en cliente; `InitMod` loguea versión, hash, rol y flags.
- [ ] Dedicado carga el mod y queda inerte; no hay parches de cola/visual.
- [ ] Config ausente → defaults; config malformada → mod inerte; dependencias P3/P4/Level4 validadas.
- [ ] P0 `DrainReady` sin pérdida de entidades, sin doble callback, sin excepción; regresión ≤2%; evidencia A/B.
- [ ] P5 nivel 2 (o el nivel que pase) con evidencia de rendimiento y smoke visual; límites documentados.
- [ ] `NoSyncLoad`, P3 y P4 apagados en la config publicada; documentados como experimentales.
- [ ] Diagnostics off; si se enciende, overhead ≤2%.
- [ ] Smoke 1 host + 1 cliente, 10 min de BM, join/leave, muerte/ragdoll, loot, tormenta, sin crash ni corrupción.
- [ ] README, instalación, configuración, CHANGELOG, LICENSE MIT, release notes.
- [ ] Zip con `BloodMoonPerf/` (ModInfo, DLL, config) + docs; sin `0Harmony.dll`, sin fuentes, sin logs.
- [ ] SHA-256 publicado y verificado tras descargar.
- [ ] Repo público sin `.scratch`, sin IPs, sin SteamIDs, sin saves, sin logs.
- [ ] Release marcada prerelease; no se afirma 1.0.0.

### 13.2 1.0.0: gate posterior

- 3 pasadas de 7-8 jugadores en BM real, save restaurado, mismas condiciones.
- 1% low ≥30 FPS, 0,1% low ≥15 FPS, frame máximo ≤100 ms.
- P0/P3/P4/P5 medidos con defaults; P0 seguro; P3 solo si `NoSyncLoad` está guardado y validado; P5 nivel más alto que pase.
- Sin crashes, sin entidades perdidas, sin corrupción; evidencia pública.
- Si no se cumple, se queda en beta; no se cambia la definición.

### 13.3 No-go

- Pérdida o duplicación de entidades, o excepción no controlada, en P0.
- Crash o corrupción de save en smoke.
- Defaults que encienden una feature no medida.
- Falta de smoke, zip, SHA, LICENSE o docs.
- Secretos, IPs, SteamIDs o saves en el repo público.
- Pretender que el banco de 1 cliente es el gate de 7-8.

---

## 14. Riesgos y pendientes

| Riesgo | Impacto | Mitigación |
| --- | --- | --- |
| `NoSyncLoad` devuelve null en 30 call sites | Crash al recoger loot/proyectiles/quests | Default off; no beta; guardas y auditoría para 1.0.0. |
| P3 no controla host/SP (`Chunk`/`SleeperVolume`/`CompletePendingCreateTasks`) | Presupuesto bypass en host/SP | P3 solo cliente puro; host/SP/dedicado inertes. |
| `TryComplete` marca completado antes de fallar | Entidad perdida silenciosa | No cambiar el orden; reencolar solo si no está completado; smoke y contadores. |
| `CompleteEntity` puede no crear entidad | Callback con null | Mismo comportamiento vanilla; no ocultar; logs; P0 no lo empeora. |
| 26 mods parchean los mismos métodos | Orden/conflicto imprevisible | Prioridad Normal; smoke con los 26; documentar; si hay conflicto, off. |
| Save del baseline ausente | Sin comparación con la firma real | Pedir al host o baseline nuevo; no inventar; beta sin claim 1.0.0. |
| Banco de 1 cliente no reproduce 8 jugadores | P0 no medible | Juzgar en BM real; beta con evidencia limitada. |
| `pp` no mide la cola | Sin telemetría de FPS+cola integrada | CSV propio; `pp` como fuente de FPS; no mezclar. |
| Cliente headless sin auto-join | Smoke requiere GUI/manos | Planificar 1-2 personas; no automatizar el join. |
| Wayland/Steam/EAC | El cliente no carga o el mod se omite | Probar con EAC off; documentar; `SkipWithAntiCheat`. |
| P5 nivel 1 deja cadáveres de pie | Visual inaceptable | Solo off-camera; smoke; si falla, no se publica. |
| P5 nivel 2 congela timers | Ataque/estado raro al volver | Smoke; si falla, off; nivel 3 no es alternativa en cliente puro. |
| P5 nivel 4 rompe muerte/ragdoll | Test inválido | Solo test, `AllowTestMode`, nunca default, reinicio. |
| `Renderer.isVisible` no es cámara | Culling incorrecto | No usarlo; frustum con `playerCamera`; bounds conservador; null → visible. |
| Repo público con datos internos | Privacidad/seguridad | Export limpio; grep de IPs/SteamIDs; revisar antes de push. |
| Deadline 6-dic | Release incompleta | Líneas de corte; defaults off; no fingir gate. |
| Decompilación en `/tmp` | Fuente perdida | Regenerar o usar IL; no commitear. |

### 14.1 Pendientes explícitos

- Implementar y validar el save de día 120 (D1). Sin él no hay banco.
- Verificar en runtime el orden de `ConnectionManager.Update` vs `GameManager.Update`; no está fijado en el código.
- Verificar el tick de `SleeperVolume` en cliente puro; P3 no lo toca, pero el banco debe saberlo.
- Verificar el comportamiento de `StartRagdoll` sin ragdoll en un cliente real (pose del cadáver, PhysX).
- Verificar el coste real de `AvatarZombieController.Update`/`LateUpdate` con 30 zombis; el research es estático.
- Verificar la compatibilidad con los 26 mods; no auditados.
- Decidir si P4 se implementa o se documenta como no incluido; por defecto, no incluido.

---

## 15. Referencias

- `docs/protocolo-medicion.md`
- `.scratch/bloodmoon-perf-release/map.md`
- `.scratch/bloodmoon-perf-release/research/01-superficie-cola.md`
- `.scratch/bloodmoon-perf-release/research/02-superficie-visual.md`
- `.scratch/bloodmoon-perf-release/research/03-scaffold-build.md`
- `.scratch/bloodmoon-perf-release/research/04-runbook-banco.md`
- `.scratch/bloodmoon-perf/map.md` (decisiones P0-P7 del esfuerzo anterior)
- `docs/investigacion-tecnica.md` (contexto; sus líneas no son las de b10)

---

**Fin del contrato.** El agente que implemente debe actualizar este documento solo si el usuario cambia una decisión; los cambios de implementación que no alteren el contrato se registran en el ticket y en el CHANGELOG, no aquí.
