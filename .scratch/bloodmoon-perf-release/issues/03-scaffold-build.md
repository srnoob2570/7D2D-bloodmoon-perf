# Research: scaffold, build y Mod API

Type: research
Status: open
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
