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
