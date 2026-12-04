# Referencias

`Assembly-CSharp.decompiled.cs` no se versiona (23 MB, código con copyright de The Fun Pimps). Se copia desde `7D2D-perf/references/` o se regenera desde la instalación local.

| Dato | Valor |
| --- | --- |
| Ensamblado | `7DaysToDie_Data/Managed/Assembly-CSharp.dll` |
| SHA-256 del ensamblado | `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2` |
| Serial | `Constants.cVersionInformation.SerializableString == "V.3.40.10"` |
| Fichero | `Assembly-CSharp.decompiled.cs`, 799 577 líneas, 23 MB, un solo archivo |
| SHA-256 del `.cs` | `6061b921723ae480f066572366dd2f0af49bd6d5fff9998ae77979d6d54bfae0` |

Anclas de línea verificadas en esta copia:

- `Constants.cVersionInformation`: 517371
- `ModManager`: 219498; `ModManager.LoadMods()`: 219552
- `GameManager`: 519634; `GameManager.Awake()`: 520328
- `Entity`: 107714; `EntityAlive`: 122306; `EntityEnemy`: 137822
- `EntityAlive.VisiblityCheck`: 124830; `Update`: 126110; `NotifyRootMotion`: 126182
- `AvatarZombieController`: 20745; `AvatarRootMotion`: 20158
- `World`: 340491; `EntityAsyncManager`: 130170
- `AIDirectorBloodMoonParty`: 113157; `entityEnemy.timeStayAfterDeath /= 3`: 113011 y 113465

Regenerar con la misma salida (ilspycmd 8.2.0.7535, `DOTNET_ROLL_FORWARD=Major` en .NET 8):

```bash
ilspycmd --disable-updatecheck "7DaysToDie_Data/Managed/Assembly-CSharp.dll" > references/Assembly-CSharp.decompiled.cs
```

Las líneas citadas en los research de `.scratch/bloodmoon-perf-release/` provienen de otra salida de `ilspycmd` (799 639 líneas, SHA-256 `3d4556ef…`) que ya no existe; hay un desfase de decenas de líneas en algunas zonas. Las anclas de esta copia están arriba: localizar el método por nombre con `grep -n`, no reutilizar el número de línea del research.

## Árbol dividido por tipo

`Assembly-CSharp-src/` es la misma decompilación, un `.cs` por tipo con subcarpetas de namespace, hecha con `-p`. No se versiona.

```bash
ilspycmd -p --nested-directories --disable-updatecheck \
  -r "7DaysToDie_Data/Managed" -o references/Assembly-CSharp-src \
  "7DaysToDie_Data/Managed/Assembly-CSharp.dll"
```

4 422 archivos (~22 MB de código) en 23 s. Los números de línea de los research de `docs/investigacion-tecnica.md` casan con esta salida, no con el archivo único; úsala para leer código y el archivo único solo para citas de línea viejas.

| Tipo | Archivo:línea |
| --- | --- |
| `EntityAlive.timeStayAfterDeath` | `EntityAlive.cs:2261-2263` |
| `EntityAlive.VisiblityCheck` | `EntityAlive.cs:2538` |
| `AIDirectorBloodMoonParty` (`timeStayAfterDeath /= 3`) | `AIDirectorBloodMoonParty.cs:314` |
| `World.SetEntitiesVisibleNearToLocalPlayer` | `World.cs:2463` |
| `LoadManager.Init` (`forceLoadSync = false`) | `LoadManager.cs:1001-1003` |
| `GameManager.gmUpdate` | `GameManager.cs:1636` |

## CodeGraph

`.codegraph/` en la raíz indexa el repo entero (4 430 archivos, ~98 800 nodos) y se autoignora. Regenerar tras actualizar el árbol:

```bash
codegraph init --local-only -y .
```

Con el índice, `codegraph explore "<símbolos o pregunta>"` (CLI) o la tool MCP `codegraph_codegraph_explore` con `projectPath` de la raíz devuelven fuente y rutas de llamada sin grep manual.
