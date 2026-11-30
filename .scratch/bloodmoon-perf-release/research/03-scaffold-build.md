# Research 03 — Scaffold, build y Mod API

**Ticket:** `.scratch/bloodmoon-perf-release/issues/03-scaffold-build.md`  
**Juego:** 7 Days to Die V3.4.0 (b10), LinuxPlayer 64-bit, Unity 2022.3.62f2, Mono  
**Fecha:** 30-nov-2026  
**Método:** código decompilado de b10, inspección de las DLL instaladas y prueba real de compilación + carga en dedicado. Sin implementar el mod.

**Marcas de evidencia**

| Marca | Significado |
|---|---|
| **[C]** | Verificado en código decompilado o en metadatos de una DLL de la instalación. |
| **[R]** | Reproducido en esta máquina (compilación, carga, log). |
| **[E]** | Documentación externa (Harmony). |
| **[H]** | Supuesto o no verificado en esta sesión. |

Las referencias `Assembly-CSharp.cs:NNN` apuntan a `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs` (799.639 líneas, generado el 30-nov-2026 a partir de b10). El IL de respaldo está en `/tmp/opencode/b10il/assembly-csharp.il`.

---

## 0. Resumen para decidir

1. **El scaffold es viable y está probado.** `mcs` 6.14.1 compila un DLL `IModApi` contra `Assembly-CSharp.dll`, `LogLibrary.dll`, `0Harmony.dll`, `UnityEngine.CoreModule.dll` y `netstandard.dll`; el dedicado lo cargó y ejecutó `InitMod` en **1,49 s** desde el arranque. [R]
2. **Se puede parchear `Assembly-CSharp` desde el mod.** El probe parcheó `GameManager.get_IsDedicatedServer` con Harmony y el prefijo se ejecutó (`hits=1`, `owners=bloodmoonperf.probe`). El mod existente `NoAugerRecoil` ya parchea `EntityPlayerLocal.OnFired` en esta misma instalación. [R][C]
3. **`IModApi` solo tiene `InitMod`.** No hay `Shutdown` ni descarga de mods. El cierre ordenado se hace con `ModEvents.GameShutdown`; el juego también invoca `WorldShuttingDown`, `GameStarting` y `GameStartDone`. [C]
4. **`ModInfo.xml` V2 es obligatorio.** Raíz `<xml>`, `Name` y `DisplayName` obligatorios; `Version` numérica opcional; `SkipWithAntiCheat=true` para que el cliente con EAC activo lo omita en vez de rechazarlo. La raíz `<ModInfo>` (V1) se rechaza. [C][R]
5. **Harmony lo aporta `0_TFP_Harmony`.** El juego fuerza `TFP_Harmony` al primer lugar antes de `InitModCode`; su `InitMod` carga `0Harmony.dll` (HarmonyX 2.13.0.0). El mod referencia `Mods/0_TFP_Harmony/0Harmony.dll` y no debe empaquetar otra copia. [C][R]
6. **La config va en la raíz del mod, no en `Config/`.** `mod.Path/settings.xml` se lee con `XmlFile` o `XDocument`. Falta → `FileNotFoundException`; XML malformado → `Log.Error` + `Loaded=false` (el parámetro `_throwExc` de `XmlFile` **se ignora**). No hay reload: reinicio. [R][C]
7. **Rol en `InitMod`: usar `GameManager.IsDedicatedServer`.** En el dedicado vale `true`; `ConnectionManager.Instance` existe pero `IsServer/IsClient/IsSinglePlayer` valen `false` en ese momento porque la red aún no arrancó. El rol de servidor real llega en `ModEvents.GameStarting.AsServer`. [R][C]
8. **Versión: constantes + hash, fail-closed.** b10 expone `V 3.4.0 (b10)` / `V.3.40.10`; el SHA-256 de `Assembly-CSharp.dll` es `749676b9…`. Verificado desde dentro del juego. Si no coincide, no parchear. [R]
9. **Empaquetado:** `ModInfo.xml` + DLL(s) en la raíz de la carpeta. El loader carga **todos** los `.dll` de la raíz (no recursivo); un DLL roto tumba el mod. Instalar en `~/.local/share/7DaysToDie/Mods/BloodMoonPerf/`; el dedicado también lee `<juego>/Mods/` (legacy). [C][R]
10. **Sin bloqueos para el scaffold.** Único hueco: no se probó la carga en cliente con display en esta sesión; el loader es el mismo y el log de cliente existente demuestra que esa ruta carga mods. [R][H]

---

## 1. Entorno verificado

| Elemento | Valor |
|---|---|
| Instalación | `/home/srnoob/.local/share/Steam/steamapps/common/7 Days To Die` |
| Binario | `7DaysToDie.x86_64` (Linux, Mono; `7DaysToDie_EAC` es el wrapper EAC) |
| Managed | `<juego>/7DaysToDie_Data/Managed/` |
| Datos de usuario Linux | `~/.local/share/7DaysToDie/` (`GetDocumentPath()` = `LocalApplicationData` → `~/.local/share`; luego `7DaysToDie`) [C] |
| Mods de usuario | `~/.local/share/7DaysToDie/Mods/` [R] |
| Mods legacy | `<juego>/Mods/` (la ruta `Application.dataPath/../Mods`) [C][R] |
| Harmony | `Mods/0_TFP_Harmony/0Harmony.dll`, assembly **2.13.0.0**; wrapper `TfpHarmony.dll`, `ModInfo` **1.1.0.4** [C][R] |
| Compilador | `/usr/bin/mcs`, Mono C# 6.14.1.0 [R] |
| Runtime | Mono JIT 6.14.1 [R] |
| `Assembly-CSharp.dll` | 11.773.440 bytes, SHA-256 `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2` [R] |
| `LogLibrary.dll` | SHA-256 `46f703dc8d7907db81437e33c752da882a1351610269512c2272510d8bfda667` [R] |
| `0Harmony.dll` | SHA-256 `c349e1a3fd13fa5a9facc9805a5e160161b14489f46f6bdd38202b8e124f78df` [R] |
| `TfpHarmony.dll` | SHA-256 `71d78b990a29ecc0e0c575227e7933e2bfedca802108d8a30e8d9eb91cec1ac8` [R] |
| Log de cliente | `~/.local/share/7DaysToDie/logs/output_log_client__YYYY-MM-DD__HH-MM-SS.txt` [R] |
| Log de dedicado | el que recibe `-logfile`; `startserver.sh` usa `<dir>/output_log__YYYY-MM-DD__HH-MM-SS.txt` [C][R] |

Comandos de comprobación:

```bash
GAME="$HOME/.local/share/Steam/steamapps/common/7 Days To Die"
sha256sum "$GAME/7DaysToDie_Data/Managed/Assembly-CSharp.dll"
stat -c '%s bytes' "$GAME/7DaysToDie_Data/Managed/Assembly-CSharp.dll"
monodis --assembly "$GAME/Mods/0_TFP_Harmony/0Harmony.dll" | head -5
mcs --version
```

---

## 2. Ciclo de vida del mod

### 2.1 Flujo real de carga

```
GameManager.Awake()                                  Assembly-CSharp.cs:520285
  └─ ModManager.LoadMods()                           :520401
       ├─ loadModsFromFolder(ModsBasePath)           :219545, :219574
       │    ModsBasePath = UserGameDataDir + "/Mods" :219531
       ├─ loadModsFromFolder(<juego>/Mods)           ruta legacy
       └─ por carpeta (orden alfabético de directorios):
            Mod.LoadDefinitionFromFolder(path)        :218933
              ├─ exige ModInfo.xml
              ├─ parseModInfoV2(...)                  :218959
              ├─ Mod.LoadMod()                        :218774
              │    ├─ duplicado por Name → warning    :218778
              │    ├─ LoadAssemblies()                :218796
              │    │    todos los *.dll de la raíz   (no recursivo)
              │    └─ DetectContents()                :218914
              └─ loadedMods.Add(Name, mod)
       ├─ mueve el mod "TFP_Harmony" al índice 0     :219555
       └─ InitModCode() por mod en ese orden          :218857, :219565
            ├─ assembly.GetTypes()                    :218868
            ├─ type.IsAssignableFrom(IModApi)         :218863
            ├─ Activator.CreateInstance(type)         :218874
            └─ modApi.InitMod(this)                   :218876
                 (excepción → Log.Error + Log.Exception; el mod sigue "cargado")
```

`IModApi` es exactamente:

```csharp
public interface IModApi
{
    void InitMod(Mod _modInstance);
}
```
[`Assembly-CSharp.cs:218634`]

`Mod` expone, entre otros: `Path` (ruta absoluta de la carpeta), `FolderName`, `Name`, `DisplayName`, `Version`, `VersionString`, `LoadState`, `AllAssemblies`. [`Assembly-CSharp.cs:218639`]

### 2.2 Orden y momento

- Las carpetas se ordenan con `Array.Sort` antes de cargar; primero se recorre la carpeta de usuario y después la legacy. [C]
- `TFP_Harmony` se mueve al principio **después** de cargar todos los assemblies y **antes** de `InitModCode`, así que su `InitMod` (y la carga de `0Harmony`) ocurre antes que el resto. [C][R]
- `InitMod` corre dentro de `GameManager.Awake`, antes de la carga de datos estáticos y de la creación del mundo. En la prueba, el primer `InitMod` apareció a los **1,49 s** del arranque del proceso. [R]
- `ConnectionManager` ya existe en `InitMod`, pero su rol de red todavía no está inicializado (ver §9). [R]
- Un `Name` repetido entre las dos carpetas de Mods hace que la segunda copia se ignore con `[MODS] Mod with same name (...) already loaded, ignoring`. [C][R]

### 2.3 Shutdown y limpieza

No existe `Shutdown` en `IModApi` ni descarga de assemblies en `ModManager`. El ciclo de vida termina con el proceso. Para limpieza ordenada:

| Evento | Cuándo | Dato | Uso |
|---|---|---|---|
| `ModEvents.GameStarting` | Antes de cargar el mundo, ya con la red iniciada | `SGameStartingData.AsServer` | Saber si este proceso actúa como servidor (SP o dedicado) o cliente. |
| `ModEvents.GameStartDone` | Mundo cargado | `SGameStartDoneData` (vacío) | Init que depende del mundo. |
| `ModEvents.WorldShuttingDown` | Al salir del mundo | `SWorldShuttingDownData` | Soltar referencias del mundo. |
| `ModEvents.GameShutdown` | `GameManager.Cleanup()` | `SGameShutdownData` | Flush de diagnóstico, `UnpatchSelf()`, cerrar archivos. |

`GameShutdown` se invoca en `GameManager.Cleanup` [`Assembly-CSharp.cs:522329`], al que llega `ApplicationQuitCo` antes de `Application.Quit()`. [`Assembly-CSharp.cs:522477`] El handler es un `ModEventHandlerDelegate<T>` estático; `RegisterHandler` asocia el mod llamante por `Assembly.GetCallingAssembly()`. [C]

Para el beta no hace falta unpatch al salir (el proceso muere), pero sí conviene unpatch al **apagar una feature en runtime** para eliminar el coste del prefijo.

---

## 3. `ModInfo.xml`

### 3.1 Formato V2

La raíz debe ser `<xml>`; si el parser encuentra un hijo `<ModInfo>` asume formato V1 y lo rechaza con `"legacy format. V2 required to load mod"`. [`Assembly-CSharp.cs:218949`, `:219046`]

Ejemplo mínimo probado [R]:

```xml
<?xml version="1.0" encoding="UTF-8" ?>
<xml>
  <Name value="BMPProbe" />
  <DisplayName value="BloodMoonPerf build probe" />
  <Description value="Compile/load probe; no gameplay changes" />
  <Author value="srnoob" />
  <Version value="0.0.1" />
  <Website value="" />
  <SkipWithAntiCheat value="true" />
</xml>
```

### 3.2 Campos y validación

| Campo | Obligatorio | Regla | Efecto si falla |
|---|---|---|---|
| `Name` | Sí | Exactamente un elemento; atributo `value` no vacío; regex `^[0-9a-zA-Z_\-]+$`; único entre mods cargados | El mod se ignora (`Could not parse` / `does not define a valid non-empty Name`). |
| `DisplayName` | Sí | Exactamente uno, no vacío | El mod se ignora. |
| `Version` | No | `System.Version.TryParse` (2–4 componentes numéricos) | Warning; `Version=null`, pero el mod carga y el log usa `VersionString`. |
| `Description` | No | Texto libre | — |
| `Author` | No | Texto libre | — |
| `Website` | No | Texto libre | — |
| `SkipWithAntiCheat` | No | Booleano parseable | Warning; se asume `false`. |

Reglas adicionales:

- Cada campo debe aparecer **exactamente una vez**; duplicarlo hace que `getElementAttributeValue` devuelva `null` y el parseo falle. [`Assembly-CSharp.cs:219025`]
- `Version` con sufijo tipo `1.0.0-beta` **no** parsea como `System.Version`. Para el beta usar `0.1.0` y poner la etiqueta en `DisplayName`/`Description`. [C]
- El nombre de la carpeta y el nombre del DLL no tienen que coincidir con `Name`; en la prueba, carpeta `BMPProbe`, DLL `BmpProbe.dll`, `Name=BMPProbe` y funcionó. [R]

### 3.3 Anti-cheat

`Mod.LoadAssemblies` solo aplica la comprobación si **no** es dedicado y el cliente tiene EAC activo: [`Assembly-CSharp.cs:218796`]

- `SkipWithAntiCheat=true` → `SkippedDueToAntiCheat` (el mod no se carga).
- `SkipWithAntiCheat=false` o ausente → `NotAntiCheatCompatible`, porque `AntiCheatCompatible` no se lee del XML y queda `false` por defecto. El mod **no** se carga.
- En dedicado (`GameManager.IsDedicatedServer == true`) la rama EAC se salta por completo.

Conclusión: un mod con código solo puede cargar en cliente con EAC desactivado; `SkipWithAntiCheat=true` es la opción correcta para que el cliente EAC lo omita limpiamente. Es el mismo patrón que usa `0_TFP_Harmony`. [C]

### 3.4 Contenido que detecta el loader

- `Mod.LoadAssemblies` recorre `SdDirectory.GetFiles(Path)` y carga **todos** los archivos que terminan en `.dll` (comparación `OrdinalIgnoreCase`), solo en la raíz de la carpeta. Los subdirectorios no se recorren. [C]
- Si un DLL falla al cargar, el mod entero pasa a `FailedLoadingAssembly`; no se ignoran DLLs rotos. [C]
- `DetectContents` marca `GameConfigMod=true` si existe `Path/Config/` y contiene algún archivo que no sea `XUi_Menu`, `loadingscreen.xml` o `Localization.csv`. [`Assembly-CSharp.cs:218914`, `:218927`]
- `GameConfigMod` alimenta `GameServerInfo.ModdedConfig` junto con `!StockFileHashes.HasStockXMLs()`. [`Assembly-CSharp.cs:224911`] En PC, `AllowJoinConfigModded` vale `true` por defecto, pero el flag de servidor “modded config” cambia; en consolas el chequeo es más estricto. Por eso la config propia va en la raíz, no en `Config/`. [C]

---

## 4. Toolchain: comando `mcs` exacto

### 4.1 Comando probado

```bash
GAME="$HOME/.local/share/Steam/steamapps/common/7 Days To Die"
MANAGED="$GAME/7DaysToDie_Data/Managed"
HARMONY="$GAME/Mods/0_TFP_Harmony"

mcs -target:library -langversion:latest -warn:4 \
  -out:"$PWD/BmpProbe.dll" \
  -lib:"$MANAGED" \
  -lib:"$HARMONY" \
  -r:Assembly-CSharp.dll \
  -r:LogLibrary.dll \
  -r:0Harmony.dll \
  -r:UnityEngine.CoreModule.dll \
  -r:netstandard.dll \
  -r:System.Xml.Linq.dll \
  Probe.cs
```

Salida real: `exit=0`, DLL PE32 de 6.144 bytes (probe con config) / 4.608 bytes (probe mínimo). [R]

### 4.2 Referencias

| Referencia | Ruta | Cuándo hace falta |
|---|---|---|
| `Assembly-CSharp.dll` | `7DaysToDie_Data/Managed/` | Siempre: `IModApi`, `Mod`, `GameManager`, `Constants`, `ConnectionManager`, `XmlFile`. |
| `LogLibrary.dll` | `Managed/` | `Log.Out/Warning/Error/Exception`. |
| `0Harmony.dll` | `Mods/0_TFP_Harmony/` | `HarmonyLib`, `AccessTools`, atributos de patch. |
| `UnityEngine.CoreModule.dll` | `Managed/` | `GameManager`/`MonoBehaviour` y tipos core de Unity. |
| `netstandard.dll` | `Managed/` | **Obligatoria** al referenciar `UnityEngine.CoreModule`; sin ella: `error CS0012: The type 'System.Object' is defined in an assembly that is not referenced… netstandard, Version=2.1.0.0`. [R] |
| `System.Xml.Linq.dll` | `Managed/` | `XDocument`, `XmlFile.XmlDoc`, LINQ to XML. |
| `UnityEngine.<Módulo>.dll` | `Managed/` | Solo si se usan tipos de ese módulo (`AnimationModule` para `Animator`, `PhysicsModule` para `Raycast`, etc.). |
| `Assembly-CSharp-firstpass.dll` | `Managed/` | Solo si se usan tipos de firstpass. |

`UnityEngine.dll` es un facade; no hizo falta. `mscorlib` lo aporta `mcs` por defecto.

### 4.3 Flags y límites

- `-target:library` y `-out:`; el DLL puede llamarse distinto que el assembly (`BmpProbe.dll` → assembly `BmpProbe`). [R]
- `-langversion:latest` (o el default) acepta C# 7 (`out var`, pattern matching). C# 8 (`using var`) **falla** con `error CS1525`. No usar sintaxis C# 8+. [R]
- `mcs` 6.14.1 es el compilador que corresponde al runtime Mono del juego. No hay `.csproj` en el plan. `dotnet build` no se probó; si se usa, target `net472` con referencias de la instalación, y no asumir que un assembly .NET moderno carga en Mono 6.14. [H]
- El assembly por defecto queda en versión `0.0.0.0`; el juego muestra la versión de `ModInfo.xml`, no la del assembly. Opcional: `[assembly: AssemblyVersion("0.1.0.0")]`. [R]
- No hace falta PDB. `-debug` es opcional y añade símbolos (`.mdb`); no cambia la carga.

### 4.4 `build.sh` recomendado

```bash
#!/usr/bin/env bash
set -euo pipefail

GAME="${GAME:-$HOME/.local/share/Steam/steamapps/common/7 Days To Die}"
MANAGED="$GAME/7DaysToDie_Data/Managed"
HARMONY="$GAME/Mods/0_TFP_Harmony"
OUT="${OUT:-BloodMoonPerf/BloodMoonPerf.dll}"

for f in "$MANAGED/Assembly-CSharp.dll" "$MANAGED/LogLibrary.dll" \
         "$HARMONY/0Harmony.dll" "$MANAGED/UnityEngine.CoreModule.dll" \
         "$MANAGED/netstandard.dll"; do
  [[ -f "$f" ]] || { echo "falta $f" >&2; exit 1; }
done

mcs -target:library -langversion:latest -warn:4 \
  -out:"$OUT" \
  -lib:"$MANAGED" -lib:"$HARMONY" \
  -r:Assembly-CSharp.dll -r:LogLibrary.dll -r:0Harmony.dll \
  -r:UnityEngine.CoreModule.dll -r:netstandard.dll \
  -r:System.Xml.Linq.dll \
  src/*.cs
```

Para el scaffold real, `OUT` debe apuntar a la carpeta instalable (`BloodMoonPerf/BloodMoonPerf.dll`) y el `ModInfo.xml` debe copiarse junto al DLL. No empaquetar `0Harmony.dll` ni las DLLs de Mono.Cecil: ya están en `0_TFP_Harmony` y el loader cargaría todas las de la raíz.

---

## 5. Prueba de compilación y carga

### 5.1 Procedimiento

No se copió el juego ni se tocó `Mods/` del usuario. Se ejecutó el binario instalado con datos de usuario y log en `/tmp/opencode`:

```bash
TEST=/tmp/opencode/bmp-test
GAME="$HOME/.local/share/Steam/steamapps/common/7 Days To Die"

mkdir -p "$TEST/userdata/Mods/BMPProbe" "$TEST/xdg"
cp BmpProbe.dll ModInfo.xml "$TEST/userdata/Mods/BMPProbe/"
cp "$GAME/serverconfig.xml" "$TEST/serverconfig.xml"

cd "$GAME"
XDG_CONFIG_HOME="$TEST/xdg" setsid ./7DaysToDie.x86_64 \
  -logfile "$TEST/load.log" \
  -quit -batchmode -nographics -dedicated \
  -userdatafolder="$TEST/userdata" \
  -configfile="$TEST/serverconfig.xml" \
  > "$TEST/stdout.txt" 2>&1 &
pid=$!

for i in $(seq 1 30); do
  grep -q "\[BMP\]" "$TEST/load.log" 2>/dev/null && break
  kill -0 "$pid" 2>/dev/null || break
  sleep 1
done

kill -- -"$pid" 2>/dev/null || kill "$pid" 2>/dev/null
wait "$pid" 2>/dev/null || true
```

El proceso se mata en cuanto aparece la línea del probe (4 s en la prueba); no llega a generar mundo. `-userdatafolder` redirige `Mods`, `Saves` y prefs al directorio temporal; el log confirma `Overriding default user data path to /tmp/opencode/bmp-test/userdata`. [R]

### 5.2 Salida real (recortada)

```
2026-11-30T07:07:30 1.167 INF [MODS] Start loading from: '/tmp/opencode/bmp-test/userdata/Mods'
2026-11-30T07:07:30 1.177 INF [MODS]     Loaded assembly BmpProbe (in /tmp/opencode/bmp-test/userdata/Mods/BMPProbe/BmpProbe.dll)
2026-11-30T07:07:30 1.178 INF [MODS]     Loaded Mod: BMPProbe (0.0.1)
2026-11-30T07:07:30 1.178 INF [MODS] Start loading from: '/home/srnoob/.local/share/Steam/steamapps/common/7 Days To Die/7DaysToDie_Data/../Mods'
2026-11-30T07:07:30 1.189 INF [MODS] Initializing mod code
2026-11-30T07:07:30 1.204 INF [MODS]       [Harmony] Init done
2026-11-30T07:07:30 1.487 INF [BMP] init name=BMPProbe folder=BMPProbe path=/tmp/opencode/bmp-test/userdata/Mods/BMPProbe
2026-11-30T07:07:30 1.487 INF [BMP] version=V 3.4.0 (b10) serial=V.3.40.10
2026-11-30T07:07:30 1.487 INF [BMP] dedicated=True
2026-11-30T07:07:30 1.494 INF [BMP] patched dedicated=True hits=1 owners=bloodmoonperf.probe
2026-11-30T07:07:30 1.510 INF [MODS] Loading done
```

El probe hacía, en `InitMod`:

1. `new Harmony("bloodmoonperf.probe").Patch(AccessTools.Method(typeof(GameManager), "get_IsDedicatedServer"), prefix)`.
2. Llamaba a `GameManager.IsDedicatedServer`; el prefijo incrementaba `hits`.
3. `Harmony.GetPatchInfo(original).Owners` devolvía `bloodmoonperf.probe`.

Eso prueba simultáneamente: el DLL se carga, `InitMod` se ejecuta, Harmony está disponible y se puede parchear `Assembly-CSharp` desde el mod. [R]

### 5.3 Config: falta, malformado y válido

En una segunda pasada del probe:

```
[BMP] cm null=False server=False client=False single=False
[BMP] missing threw FileNotFoundException
ERR Failed parsing XML (/tmp/opencode/bmp-test2/userdata/Mods/BMPProbe/bad.xml):
EXC Unexpected end of file has occurred. The following elements are not closed: Setting, Config. Line 4, position 1.
[BMP] bad loaded=False docNull=True
[BMP] good loaded=True value=42
```

- `new XmlFile(mod.Path, "missing.xml", false, true)` lanza `FileNotFoundException` porque `SdFile.OpenRead` está fuera del `try` interno. [R][C]
- `new XmlFile(mod.Path, "bad.xml", false, true)` **no** lanza aunque `_throwExc=true`: el constructor llama a `load(_directory, Filename)` sin propagar `_throwExc`, y el `load(Stream)` captura, loguea y deja `Loaded=false`, `XmlDoc=null`. [R][C]
- Un XML válido se lee sin problema (`value=42`). [R]

### 5.4 Hash desde dentro del juego

```
[BMP] asm location=/home/srnoob/.local/share/Steam/steamapps/common/7 Days To Die/7DaysToDie_Data/Managed/Assembly-CSharp.dll
[BMP] sha256=749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2
[BMP] harmony=2.13.0.0
```

El SHA-256 calculado dentro del proceso coincide con `sha256sum` del archivo. `Assembly.Location` no está vacío en Linux dedicado. El cálculo tardó ~0,1 s entre las dos líneas de log (incluye I/O y logging); es un coste único de arranque, no de frame. [R]

### 5.5 Limpieza

Los directorios `/tmp/opencode/bmp-test*`, `/tmp/opencode/bmp-probe*` y `/tmp/opencode/mcs-test` se eliminaron al terminar. No se creó copia del juego. La prueba escribió logs, prefs y datos de usuario dentro de `/tmp/opencode`; el `Saves/sdcs_profiles.sdf` y `serveradmin.xml` que generó el dedicado quedaron dentro del `-userdatafolder` temporal y se borraron con él. No se tocaron saves ni `Mods/` del usuario. [R]

### 5.6 Cliente

No se lanzó el cliente con display en esta sesión. El log de cliente existente (`~/.local/share/7DaysToDie/logs/output_log_client__2026-11-30__06-50-28.txt`) muestra el mismo loader y 26 mods cargados, incluido `NoAugerRecoil` (mod con Harmony y parche a `EntityPlayerLocal.OnFired`). [R] La ruta de carga es la misma (`GameManager.Awake` → `ModManager.LoadMods`), así que el riesgo de que el probe no cargue en cliente es bajo, pero queda como smoke pendiente. [H]

---

## 6. Harmony

### 6.1 Cómo se carga `0_TFP_Harmony`

- `0_TFP_Harmony/ModInfo.xml` declara `Name=TFP_Harmony`, `Version=1.1.0.4`, `SkipWithAntiCheat=true`.
- La carpeta contiene `0Harmony.dll` (assembly 2.13.0.0), `TfpHarmony.dll`, Mono.Cecil/MonoMod y `System.ValueTuple.dll`.
- `ModManager.LoadMods` mueve el mod llamado `TFP_Harmony` al índice 0 antes de `InitModCode`. [`Assembly-CSharp.cs:219555`]
- `TfpHarmony.ModInit.InitMod` configura `HarmonyLib.Tools.Logger.ChannelFilter` y llama a `initHarmony`; el log muestra `[Harmony] Init done` antes del `InitMod` de los demás mods. [C][R]
- El assembly `BmpProbe` referencia `0Harmony` 2.13.0.0; se resolvió porque `TFP_Harmony` ya había cargado `0Harmony` cuando `InitModCode` hizo `GetTypes()`. No poner código Harmony en un module initializer/static constructor que corra antes de `InitMod`: la dependencia puede no estar resuelta todavía. [R][C]
- Si `0_TFP_Harmony` no está presente, el mod que referencia Harmony fallará al iterar tipos (`ReflectionTypeLoadException`, warning) o al cargar el assembly. Es un prerrequisito del juego, no empaquetar otra copia. [C][H]

### 6.2 API disponible (HarmonyX 2.13.0.0)

| Llamada | Firma / uso |
|---|---|
| `new Harmony(string id)` | ID único, reverso-DNS; aparece en `PatchInfo.Owners`. |
| `PatchAll()` / `PatchAll(Assembly)` / `PatchAll(Type)` | Escanea clases anotadas y aplica todos los patches del assembly/tipo. |
| `Patch(MethodBase original, HarmonyMethod prefix, postfix, transpiler, finalizer, ilmanipulator)` | Registro explícito; los argumentos son opcionales. |
| `UnpatchSelf()` | Quita todos los patches de esta instancia (`Harmony`). |
| `UnpatchAll(string harmonyID)` | Quita todos los patches de un ID. |
| `Unpatch(MethodBase original, HarmonyPatchType type, string harmonyID)` | Quita selectivamente. |
| `Harmony.GetPatchInfo(MethodBase)` | Devuelve `PatchInfo` con `Owners`, prefijos, postfijos, etc.; útil para diagnóstico y para fallar si el patch no se aplicó. |
| `AccessTools.Method` / `PropertyGetter` | Resolver métodos por reflexión; comprobar `null` antes de parchear. |

[Fuente: `monodis --method 0Harmony.dll`; firmas verificadas.] [C]

### 6.3 ID, prioridad y orden

- ID recomendado: `srnoob.bloodmoonperf` (o uno por subsistema si se quiere unpatch selectivo: `srnoob.bloodmoonperf.queue`, `.visual`).
- `[HarmonyPriority(int)]` fija la prioridad; el default es `Priority.Normal = 400`. `[HarmonyBefore("id")]` / `[HarmonyAfter("id")]` ordenan respecto a otros mods. Las anotaciones también valen a nivel de clase. [E]
- No hace falta prioridad especial si el mod no compite con otro patch sobre el mismo método. Si otro mod (p. ej. un perfilador) parchea el mismo método, usar `HarmonyBefore/After` o una prioridad explícita y verificar el orden con `GetPatchInfo`.
- `HarmonyPriority` no cambia el coste del prefijo; solo el orden. Para rendimiento, lo que importa es no parchear métodos que no se van a usar y salir temprano del prefijo.

### 6.4 ¿Se puede parchear `Assembly-CSharp`?

Sí. Evidencia:

- El probe parcheó `GameManager.get_IsDedicatedServer` y el prefijo se ejecutó (`hits=1`). [R]
- `Mods/NoAugerRecoil/NoAugerRecoil.cs` usa `new Harmony("noaugerrecoil.client").PatchAll()` y un `[HarmonyPrefix]` sobre `EntityPlayerLocal.OnFired`; el DLL carga en cliente en esta instalación. [R][C]
- `TfpHarmony` también parchea código del juego. [C]

Caveats:

- Los patches son globales al AppDomain; no hay aislamiento por mod. Dos mods que parchean el mismo método se componen; el orden depende de prioridad/anotaciones.
- Métodos pequeños pueden quedar inlined por el JIT de Mono; un patch sobre el método original no afecta a los call sites ya inlined. Para instrumentación de rendimiento, elegir métodos con cuerpo real (Update, tick, carga) y verificar que el prefijo se ejecuta. [H]
- Unpatch en caliente solo en puntos seguros (evento, comando de consola), nunca desde dentro del propio patch.
- No activar `Harmony.DEBUG` en release: escribe mucho y cambia el coste medido. `TFP_Harmony` ya configura su logger; no pisar la configuración global sin motivo.

---

## 7. Config XML

### 7.1 Ruta y formato

- La carpeta del mod se obtiene de `mod.Path` en `InitMod`; es absoluta y sin barra final (verificado: `/tmp/.../Mods/BMPProbe`). [R]
- Config propia: `Path.Combine(mod.Path, "settings.xml")` en la **raíz** del mod. No usar `Config/` salvo que se quiera que el mod sea tratado como config mod (§3.4).
- Formato: XML con raíz propia; no tiene que ser `<xml>`. Ejemplo:

```xml
<?xml version="1.0" encoding="UTF-8" ?>
<BloodMoonPerf>
  <General enabled="true" verbose="false" />
  <Queue maxParallel="2" />
  <Visual maxLights="64" />
</BloodMoonPerf>
```

### 7.2 Lectura y errores

Dos opciones:

**A. `XmlFile` del juego**

```csharp
string dir = mod.Path;
string file = "settings.xml";
if (!SdFile.Exists(Path.Combine(dir, file)))
{
    Log.Warning("[BMP] no settings.xml; usando defaults");
    return Settings.Default;
}
var xf = new XmlFile(dir, file);
if (!xf.Loaded || xf.XmlDoc == null)
{
    Log.Error("[BMP] settings.xml inválido; usando defaults");
    return Settings.Default;
}
// xf.XmlDoc.Root...
```

Comportamiento verificado:

| Caso | Resultado |
|---|---|
| Archivo ausente | `new XmlFile(...)` lanza `FileNotFoundException`; hay que comprobar `SdFile.Exists` o capturar. [R] |
| XML malformado | El constructor **no lanza** aunque `_throwExc=true`; loguea `ERR Failed parsing XML (<ruta>):` + `EXC` con línea/posición, deja `Loaded=false` y `XmlDoc=null`. [R] |
| XML válido | `Loaded=true`; `XmlDoc` disponible. [R] |

El parámetro `_throwExc` del constructor `XmlFile(string, string, bool, bool)` no se propaga a `load(...)`; es un quirk del juego, no confiar en él. [`Assembly-CSharp.cs:603449`, `:603560`] [C]

**B. `XDocument` directo (recomendado para fail-closed)**

```csharp
try
{
    using (var stream = SdFile.OpenRead(path))
    {
        var doc = XDocument.Load(stream, LoadOptions.SetLineInfo);
        // validar y mapear
    }
}
catch (Exception e)
{
    Log.Error("[BMP] no se pudo leer " + path);
    Log.Exception(e);
    return Settings.Default; // o desactivar features
}
```

Con `XDocument` se controla el `try/catch`, se evita el log duplicado y se puede distinguir ausente/malformado. Requiere `-r:System.Xml.Linq.dll`. [R]

`SdFile.Exists`/`SdFile.OpenRead` son envoltorios de `File.Exists`/`File.OpenRead` para archivos normales; en Linux el casing es sensible. [`Assembly-CSharp.cs:284411`, `:284489`] Usar el nombre exacto (`settings.xml`).

### 7.3 Reload

No hay reload automático. `InitMod` se ejecuta una vez por proceso; el juego no relee la config del mod. Para el beta: **reiniciar** cliente/servidor. Hot reload está fuera del alcance del mapa. Si más adelante hace falta, implementar un comando de consola que relea el archivo y sustituya un objeto inmutable; no hacer polling por frame con `ModEvents.GameUpdate`. [C]

### 7.4 Defaults y fail-closed

- Config ausente o inválida → defaults conservadores (features off) y un solo `Log.Warning`/`Log.Error` con la ruta.
- Valores fuera de rango → clamp + warning una vez.
- Si una feature de rendimiento requiere un valor válido, es mejor desactivarla que arrancar con un valor inventado.
- No lanzar desde `InitMod`: el loader captura la excepción, pero el mod queda a medio inicializar y sigue “cargado”. [C]

---

## 8. Logging

### 8.1 API

`LogLibrary.dll` expone `Log` (static); decompilación de la DLL de esta instalación (hash en §1):

```csharp
Log.Out(string);
Log.Out(string format, params object[] values);
Log.Warning(string);
Log.Warning(string format, params object[] values);
Log.Error(string);
Log.Error(string format, params object[] values);
Log.Exception(Exception);
```

- `Log.Out` → nivel `INF`; `Warning` → `WRN`; `Error` → `ERR`; `Exception` → `EXC` + stack trace.
- `Log.Out(format, args)` usa `string.Format` con la cultura actual. Para números de rendimiento, formatear con `CultureInfo.InvariantCulture` antes de concatenar; si no, en locales con coma decimal el log cambia.
- `Log.Exception` escribe el mensaje y el stack; usarlo una vez por excepción, no por frame.

### 8.2 Formato y archivo

Línea real del dedicado:

```
2026-11-30T07:07:30 1.167 INF [BMP] ...
```

Prefijo generado por `Log`: `yyyy-MM-ddTHH:mm:ss`, uptime con milisegundos, nivel (`INF/WRN/ERR/EXC`), mensaje. [R][C]

| Contexto | Archivo |
|---|---|
| Dedicado | El que se pasa a `-logfile`. `startserver.sh` usa `<dir>/output_log__YYYY-MM-DD__HH-MM-SS.txt`. [C][R] |
| Cliente Linux | `~/.local/share/7DaysToDie/logs/output_log_client__YYYY-MM-DD__HH-MM-SS.txt` (observado). [R] |
| Consola | `Log` también escribe a `Console.WriteLine` y a los `additionalOutputPaths` que añade el juego. [C] |

`Log.AddOutputPath(path)` añade un archivo, pero `Log.WriteLine` abre el archivo en cada escritura; no usarlo en rutas calientes. Para el mod, el log del juego es suficiente.

### 8.3 Evitar spam

- Un `Log.Out` por transición de estado (init, feature on/off, versión no soportada), no por frame, entidad o ítem.
- Diagnóstico periódico: agregar contadores y emitir **una** línea cada N segundos, nunca una por zombi.
- Guardar los logs verbosos detrás de `if (verbose)` antes de construir el string; `Log.Out` siempre formatea y escribe.
- Rate-limit de warnings: recordar el último timestamp y no repetir el mismo aviso más de una vez cada N segundos.
- No loguear dentro de un prefijo que se ejecuta por frame salvo que sea un contador sin formato; mejor acumular y volcar desde `GameUpdate` o un timer.

---

## 9. Rol cliente/servidor

### 9.1 Valores reales en `InitMod` (dedicado)

```
[BMP] dedicated=True
[BMP] cm null=False server=False client=False single=False
```

- `GameManager.IsDedicatedServer` → `true`. Es un getter estático que escanea `GameStartupHelper.GetCommandLineArgs()` buscando `-dedicated` y cachea el resultado. [`Assembly-CSharp.cs:520049`] Es seguro en `InitMod`.
- `SingletonMonoBehaviour<ConnectionManager>.Instance` → no `null`, pero `IsServer`, `IsClient` e `IsSinglePlayer` → `false`, porque `ProtocolManager` todavía no arrancó el servidor ni el cliente. [`Assembly-CSharp.cs:221837`, `:221891`] No usar esos flags para decidir el rol en `InitMod`. [R]
- `SingletonMonoBehaviour<T>.Instance` es un campo estático que se asigna en `Awake`; puede ser `null` antes de que exista el singleton. Guardar siempre. [`Assembly-CSharp.cs:591180`] [C]

### 9.2 Hooks correctos

| Necesidad | Hook / condición |
|---|---|
| “¿Este proceso es el dedicado?” en `InitMod` | `GameManager.IsDedicatedServer` |
| “¿Este proceso actúa como servidor?” (SP host o dedicado) | `ModEvents.GameStarting` → `SGameStartingData.AsServer`; se calcula con `ConnectionManager.Instance.IsServer` después de arrancar la red. [`Assembly-CSharp.cs:520613`] |
| “¿Ya hay mundo?” | `ModEvents.GameStartDone` |
| “¿Es single-player?” | `ConnectionManager.Instance.IsSinglePlayer` después de arrancar la red (`IsServer && ClientCount()==0`); no en `InitMod`. |
| “¿Es cliente puro?” | `!GameManager.IsDedicatedServer` y, tras conectar, `ConnectionManager.Instance.IsClient`. |
| Limpieza | `ModEvents.GameShutdown` |

En single-player, `IsDedicatedServer=false` pero el servidor corre en el mismo proceso (`AsServer=true`). Por eso “no dedicado” **no** significa “solo cliente”. [C]

### 9.3 Dejar el dedicado inerte

Para una feature exclusivamente visual/cliente:

```csharp
public void InitMod(Mod mod)
{
    bool dedicated = GameManager.IsDedicatedServer;
    Log.Out("[BMP] init role={0}", dedicated ? "dedicated" : "client");
    if (dedicated)
    {
        // No aplicar patches de cliente; el DLL ya está cargado y este es el único coste.
        return;
    }
    // ... version guard, config, patches de cliente ...
}
```

Para features de servidor, aplicar los patches de servidor siempre (o en `GameStarting` cuando `AsServer=true`) y no condicionarlas a `ConnectionManager` en `InitMod`. Si el mod es cliente+servidor, separar los dos conjuntos de patches y no registrar los de cliente en dedicado. [C][R]

---

## 10. Versión y fail-closed

### 10.1 Constantes de b10

`Constants` [`Assembly-CSharp.cs:517297`]:

```csharp
public const int cVersionMajor = 3;
public const int cVersionMinor = 40;
public const int cVersionBuild = 10;
public static readonly VersionInformation cVersionInformation =
    new VersionInformation(VersionInformation.EGameReleaseType.V, 3, 40, 10);
```

`VersionInformation` construye: [`Assembly-CSharp.cs:554918`]

| Propiedad | Valor b10 |
|---|---|
| `ReleaseType` | `V` |
| `Major` / `Minor` / `Build` | `3` / `40` / `10` |
| `ShortString` | `V3.4.0` |
| `LongStringNoBuild` | `V 3.4.0` |
| `LongString` | `V 3.4.0 (b10)` |
| `SerializableString` | `V.3.40.10` |

Verificado en runtime: `version=V 3.4.0 (b10) serial=V.3.40.10`. [R] Ojo: `Minor` es `40`, no `4`; comparar `Minor==4` sería incorrecto. Para un gate exacto, comparar `SerializableString` o `LongString`, no `Minor`.

### 10.2 Hash

```
sha256(Assembly-CSharp.dll) = 749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2
tamaño = 11.773.440 bytes
```

Verificado con `sha256sum` y desde dentro del juego. [R] El hash cambia con cualquier actualización del juego; es el gate correcto para un mod que parchea métodos internos.

### 10.3 Guard antes de parchear

```csharp
const string ExpectedSerial = "V.3.40.10";
const string ExpectedSha =
    "749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2";

static bool IsSupportedBuild(out string reason)
{
    reason = null;
    if (Constants.cVersionInformation.SerializableString != ExpectedSerial)
    {
        reason = "game version " + Constants.cVersionInformation.SerializableString;
        return false;
    }

    string loc = typeof(GameManager).Assembly.Location;
    if (string.IsNullOrEmpty(loc) || !SdFile.Exists(loc))
    {
        reason = "Assembly-CSharp.Location vacío";
        return false;
    }

    using (var sha = SHA256.Create())
    using (var fs = SdFile.OpenRead(loc))
    {
        string hex = BitConverter.ToString(sha.ComputeHash(fs))
            .Replace("-", "").ToLowerInvariant();
        if (!string.Equals(hex, ExpectedSha, StringComparison.Ordinal))
        {
            reason = "hash " + hex;
            return false;
        }
    }
    return true;
}
```

Uso en `InitMod`:

```csharp
if (!IsSupportedBuild(out string why))
{
    Log.Error("[BMP] build no soportado (" + why + "); mod desactivado");
    return; // no crear Harmony, no parchear
}
```

Notas:

- Hacer el guard **antes** de `new Harmony(...).PatchAll()`; si ya se parcheó, `UnpatchSelf()` antes de salir.
- Si no se puede leer/hash el assembly, fallar cerrado (desactivar), no asumir.
- El hash es de `Assembly-CSharp.dll` en disco; otros mods que parchean en memoria no lo cambian.
- El coste medido fue ~0,1 s en `InitMod` (I/O + SHA-256 + logging); aceptable una vez al arranque. [R]
- Mantener una tabla de builds soportados; para el beta, solo b10. Si el juego se actualiza, el mod se desactiva hasta revisar los métodos.

### 10.4 Harmony

Verificar también la versión de `0Harmony` al cargar:

```csharp
Version hv = typeof(HarmonyLib.Harmony).Assembly.GetName().Version; // 2.13.0.0
```

Si el juego cambia la versión de HarmonyX y la API usada sigue existiendo, puede bastar un warning; si no, fallar cerrado. No confundir `ModInfo` de `TFP_Harmony` (1.1.0.4) con la versión del assembly `0Harmony` (2.13.0.0). [R]

---

## 11. Empaquetado e instalación

### 11.1 Layout mínimo

```
BloodMoonPerf/
  ModInfo.xml            # obligatorio, raíz <xml>
  BloodMoonPerf.dll      # root; el loader carga todos los *.dll de la raíz
  settings.xml           # opcional, config propia (no en Config/)
  README.md              # ignorado por el loader
  LICENSE                # ignorado
```

No incluir:

- `0Harmony.dll` (ya lo carga `0_TFP_Harmony`; duplicarlo crea identidades de assembly distintas).
- DLLs de desarrollo (Mono.Cecil, pruebas, etc.): el loader carga **todas** las `.dll` de la raíz y un fallo tumba el mod.
- `Config/` salvo que se quiera el flag `ModdedConfig`.

### 11.2 Instalación

| Ruta | Comportamiento |
|---|---|
| `~/.local/share/7DaysToDie/Mods/BloodMoonPerf/` | Ruta de usuario (`ModsBasePath`); se carga primero. Recomendada. [C][R] |
| `<juego>/Mods/BloodMoonPerf/` | Legacy; se carga después. Sirve, pero queda dentro de la instalación que Steam puede actualizar/verificar. [C][R] |
| `<userdata>/Mods/` con `-userdatafolder` | Solo para pruebas; el juego redirige toda la raíz de usuario. [R] |

Si el mod está en ambas rutas, la segunda copia se ignora por `Name` duplicado. Actualizar la copia equivocada no tiene efecto. [C][R]

### 11.3 `ModInfo.xml` del beta

```xml
<?xml version="1.0" encoding="UTF-8" ?>
<xml>
  <Name value="BloodMoonPerf" />
  <DisplayName value="BloodMoonPerf (beta)" />
  <Description value="Perf fixes for Blood Moon. Client and dedicated." />
  <Author value="srnoob" />
  <Version value="0.1.0" />
  <Website value="https://github.com/srnoob2570/7D2D-bloodmoon-perf" />
  <SkipWithAntiCheat value="true" />
</xml>
```

`Version` numérica; “beta” en `DisplayName`/`Description`. `Name` sin espacios ni puntos. [C]

### 11.4 EAC y hot reload

- Cliente con EAC activo: el mod no carga (skip o incompatible). El usuario debe lanzar sin EAC, como cualquier mod de código. [C]
- Dedicado: EAC no aplica a la carga de mods. [C]
- No hay hot reload; reiniciar tras cambiar DLL o config. Está fuera del alcance del mapa. [C]

---

## 12. Receta mínima para el scaffold

No se creó código de producción. Para el ticket de implementación, el esqueleto verificado es:

1. **`src/`** con el código del mod; un único assembly `BloodMoonPerf.dll`.
2. **`BloodMoonPerf/ModInfo.xml`** con el ejemplo de §11.3.
3. **`BloodMoonPerf/settings.xml`** opcional, en la raíz (no `Config/`).
4. **`scripts/build.sh`** con el comando de §4.4; salida a `BloodMoonPerf/BloodMoonPerf.dll`.
5. **`scripts/install.sh`** que copie `ModInfo.xml`, el DLL y `settings.xml` a `~/.local/share/7DaysToDie/Mods/BloodMoonPerf/`; no tocar `<juego>/Mods/` salvo opción explícita.
6. **`InitMod`** en este orden:
   - `GameManager.IsDedicatedServer` → log de rol.
   - `IsSupportedBuild` (versión + hash) → fail-closed.
   - cargar `settings.xml` → defaults si falta/está mal.
   - `new Harmony("srnoob.bloodmoonperf")`.
   - patches de cliente solo si `!dedicated`; patches de servidor según la arquitectura.
   - registrar `ModEvents.GameShutdown` si hay flush/unpatch.
7. **Smoke de aceptación:**
   - `mcs` compila sin errores.
   - El dedicado loguea `Loaded Mod: BloodMoonPerf (0.1.0)`, `[BMP] ...`, y `Loading done`.
   - `Harmony.GetPatchInfo(...).Owners` contiene el ID.
   - El guard rechaza un hash falso (probar cambiando la constante en una copia local, no en producción).
   - El cliente carga el mod con EAC off (pendiente de smoke con display).

---

## 13. Verificado vs supuesto

| Afirmación | Evidencia | Estado |
|---|---|---|
| `mcs` compila contra las DLL del juego con las referencias de §4.2 | Compilación real, exit 0 | Verificado [R] |
| El dedicado carga y ejecuta un DLL `IModApi` | Log `[MODS] Loaded Mod` + `[BMP] init` | Verificado [R] |
| Harmony puede parchear `Assembly-CSharp` desde el mod | `hits=1`, `owners=...`; NoAugerRecoil | Verificado [R][C] |
| `0Harmony` es 2.13.0.0 y lo carga `TFP_Harmony` | `monodis`, log `[Harmony] Init done` | Verificado [C][R] |
| Constantes de versión b10 | Código + log runtime | Verificado [C][R] |
| SHA-256 de `Assembly-CSharp.dll` | `sha256sum` + cálculo intra-proceso | Verificado [R] |
| `ConnectionManager.IsServer/IsClient` son `false` en `InitMod` del dedicado | Log del probe | Verificado [R] |
| `GameManager.IsDedicatedServer` es `true` en `InitMod` del dedicado | Log del probe | Verificado [R] |
| Config ausente lanza `FileNotFoundException`; malformada deja `Loaded=false`; `_throwExc` se ignora | Prueba con `missing.xml`, `bad.xml`, `good.xml` | Verificado [R] |
| Rutas de Mods de usuario y legacy; duplicado por `Name` | Código + log de cliente/test | Verificado [C][R] |
| `ModInfo` V2, campos obligatorios, regex, `System.Version` | Código + un caso válido | Verificado [C][R] |
| EAC: skip/incompatible; dedicado exento | Código | Código [C], no probado con EAC on |
| `Config/` marca `GameConfigMod` y `ModdedConfig` | Código | Código [C], no probado en servidor |
| `GameShutdown` se invoca en `Cleanup` | Código (`:522329`, `:522477`) | Código [C], no probado con quit ordenado |
| Prioridad/orden de Harmony | Docs oficiales | Externo [E], no probado con dos patches |
| Carga del probe en cliente | Mismo loader; log de cliente con otros mods | Supuesto [H] |
| `Assembly.Location` en Windows dedicado | Código usa `Assembly.Load(bytes)` para mods; no probado | Supuesto [H] (target Linux) |
| Hot reload | No existe en el juego | Código [C] / fuera de alcance |

---

## 14. Bloqueos y riesgos

- **No hay bloqueo para el scaffold.** Compilar y cargar está probado en dedicado.
- **Smoke de cliente pendiente:** requiere display/sesión; el loader es el mismo y el log existente muestra mods de cliente, pero el probe no se ejecutó en cliente.
- **EAC:** cualquier mod de código exige EAC off en cliente. Si el usuario lo olvida, el mod no aparece; el log lo dice (`SkippedDueToAntiCheat`/`NotAntiCheatCompatible`).
- **Hash maintenance:** cada actualización del juego invalida el hash; el mod se desactiva hasta revisar. Es intencional para un mod que parchea internals.
- **Duplicado de instalación:** tener el mod en usuario y en `<juego>/Mods` hace que una copia se ignore; documentar una sola ruta.
- **`Config/`:** meter `settings.xml` ahí marca el servidor como `ModdedConfig`; para el beta, raíz.
- **Hot reload:** no existe; reiniciar. No implementar polling por frame.
- **`XmlFile._throwExc`:** no confiar en él; comprobar `Loaded`/`XmlDoc` o usar `XDocument`.

---

## 15. Fuentes

- `Assembly-CSharp.dll` V3.4.0 b10, decompilado en `/tmp/opencode/7dtd-src-cs/Assembly-CSharp.cs`:
  - `IModApi` `:218634`; `Mod` `:218639`; `ModEvents` `:219057`.
  - `Mod.LoadMod` `:218774`; `LoadAssemblies` `:218796`; `InitModCode` `:218857`; `DetectContents` `:218914`.
  - `ModManager` `:219491`; `ModsBasePath` `:219531`; `LoadMods` `:219545`; orden TFP_Harmony `:219555`; `AnyConfigModActive` `:219668`.
  - `GameManager.Awake` `:520285`; `ModManager.LoadMods()` `:520401`; `IsDedicatedServer` `:520049`.
  - `ConnectionManager` `:221837`; `IsServer` `:221891`; `SingletonMonoBehaviour` `:591180`.
  - `Constants` `:517297`; `cVersionInformation` `:517328`; `VersionInformation` `:554918`.
  - `XmlFile` `:603397`; constructor `:603449`; `load` `:603560`; `SdFile.OpenRead` `:284489`; `SdFile.Exists` `:284411`.
  - `GameIO.GetDocumentPath` `:578069`; `InitializeUserDataPaths` `:578105`; `GetDeviceLocalUserGameDataDir` `:578184`.
  - `GameStarting` `:520613`; `GameStartDone` `:520706`; `GameShutdown` `:522329`; `WorldShuttingDown` `:522047`.
  - `ModdedConfig` `:224911`; `AllowJoinConfigModded` `:536526`; chequeo de join `:222500`.
- `LogLibrary.dll` decompilada (clase `Log`, `MicroStopwatch`); hash en §1.
- `Mods/0_TFP_Harmony/0Harmony.dll` (assembly 2.13.0.0) inspeccionada con `monodis`; `TfpHarmony.dll` IL.
- `Mods/NoAugerRecoil/NoAugerRecoil.cs` y `.dll` (mod funcional en esta instalación).
- Logs:
  - Dedicado de prueba: `/tmp/opencode/bmp-test/load.log` (eliminado; líneas citadas literales).
  - Cliente: `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-30__06-50-28.txt`.
- Harmony docs: prioridades y anotaciones (`harmony.pardeike.net/articles/priorities.html`, `annotations.html`).
