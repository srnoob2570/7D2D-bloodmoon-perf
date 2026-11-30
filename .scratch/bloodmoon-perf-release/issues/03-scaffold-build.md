# Research: scaffold, build y Mod API

Type: research
Status: resolved
Blocked by: —

## Question

¿Cuál es el ciclo mínimo verificado para compilar y cargar un mod `IModApi` en V3.4.0 b10 en Linux, y qué APIs exactas usa `BloodMoonPerf` para config, rol, versión y logging?

Cubrir:

- `IModApi`/`Mod` lifecycle: `InitMod`, `Shutdown`, orden de carga, `ModInfo.xml` (campos obligatorios, `SkipWithAntiCheat`, versión), carpeta `Mods/`.
- Harmony: cómo carga `0_TFP_Harmony` (1.1.0.4), ruta de `0Harmony.dll`, cómo referenciarla, registro explícito `Harmony.Patch`, id, prioridad, unpatch. ¿Se puede parchear `Assembly-CSharp` desde el mod?
- Toolchain: comando `mcs` exacto con las referencias de la instalación (`Assembly-CSharp.dll`, `0Harmony.dll`, módulos UnityEngine, `LogLibrary.dll`, `netstandard.dll`), rutas, flags; compilar un DLL mínimo `IModApi` y verificar que el juego lo carga (o documentar el bloqueo). Sin implementar el mod.
- Config XML: cómo se lee un archivo local del mod, APIs de path, comportamiento si falta/está mal, reload.
- Logging: `Log.Out/Warning/Error`, formato, archivo; cómo evitar spam.
- Rol: `GameManager.IsDedicatedServer`, `ConnectionManager`/`SingletonMonoBehaviour` para cliente/servidor; cómo dejar el dedicado inerte.
- Versión: constantes de versión de b10, hash de `Assembly-CSharp.dll`, fail-closed si no coincide.
- ModInfo y empaquetado: qué debe contener la carpeta para que el juego la cargue.

## Deliverable

`research/03-scaffold-build.md` con comandos copiables, rutas, salida de la prueba de compilación/carga y una lista de lo verificado vs supuesto. No crear el mod ni commitear código.

## Answer

Resuelto el 30-nov-2026. El scaffold es viable y está probado en esta máquina:

- **Build:** `mcs 6.14.1` compila un DLL `IModApi` con `Assembly-CSharp.dll`, `LogLibrary.dll`, `0Harmony.dll`, `UnityEngine.CoreModule.dll` y `netstandard.dll`; sin `netstandard.dll` falla con `CS0012`. C# 8+ no compila.
- **Carga y Harmony:** el dedicado cargó el DLL y ejecutó `InitMod` a los 1,49 s. `0_TFP_Harmony` aporta HarmonyX 2.13.0.0; el probe parcheó `GameManager.get_IsDedicatedServer` y el prefijo se ejecutó (`hits=1`, `owners=bloodmoonperf.probe`). Parchear `Assembly-CSharp` está confirmado.
- **Lifecycle:** `IModApi` solo tiene `InitMod`; no hay `Shutdown` ni descarga. Limpieza con `ModEvents.GameShutdown`/`WorldShuttingDown`; `InitMod` corre en `GameManager.Awake`, antes de datos estáticos y mundo.
- **ModInfo:** V2 obligatorio (raíz `<xml>`), `Name` y `DisplayName` obligatorios, `Version` numérica, `SkipWithAntiCheat=true`. DLL(s) y `ModInfo.xml` en la raíz; no empaquetar `0Harmony.dll`; un DLL roto tumba el mod.
- **Config:** archivo en la raíz del mod, no en `Config/`; ausente lanza `FileNotFoundException`; XML malformado deja `Loaded=false` y `XmlDoc=null`; `_throwExc` se ignora; sin reload.
- **Rol/versión:** en `InitMod` usar `GameManager.IsDedicatedServer`; `ConnectionManager` aún no tiene rol de red. b10 expone `V 3.4.0 (b10)`/`V.3.40.10`; SHA-256 de `Assembly-CSharp.dll` `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`; fail-closed si no coincide.
- **Instalación:** `~/.local/share/7DaysToDie/Mods/BloodMoonPerf/`; no tocar `<juego>/Mods/` salvo opción explícita.
- **Pendiente:** smoke de cliente con display; el loader es el mismo y el log de cliente existente demuestra la ruta, pero el probe no se ejecutó en cliente.

Detalle, comandos y evidencia en [`research/03-scaffold-build.md`](../research/03-scaffold-build.md).
