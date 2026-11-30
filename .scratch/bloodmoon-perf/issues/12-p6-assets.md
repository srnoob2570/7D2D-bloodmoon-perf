# Definir el alcance de P6 (assets)

Type: grilling
Status: resolved
Blocked by: 11

## Question

¿Qué assets se van a reemplazar y con qué pipeline?

Puntos a decidir:

- Qué mallas, texturas o huesos; si se toca solo el LOD lejano o también el cercano.
- Pipeline de bundles con Unity 2022.3.62f2; shaders, materiales y referencias que deben conservarse.
- Presupuesto de memoria y de vértices; cómo se mide la mejora.
- Riesgos: bind poses, animaciones, ragdoll, actualizaciones del juego, licencias.
- Criterio para descartar P6 si el cuello no está en render/skinning.

Entregar: alcance, pipeline, presupuesto, riesgos y criterios de aceptación. No implementar.

## Answer

**Decisión:** P6 es condicional. La primera entrega es una sonda runtime que sustituye la malla del LOD2 por la del LOD3 en todos los `LODGroup` de zombi, sin assets nuevos. El bundle con mallas decimadas es el plan B, solo si la sonda pasa rendimiento y falla el criterio visual a 16 m, y solo con permiso escrito de TFP. Si la sonda falla rendimiento, P6 se cierra.

Tres ramas:

1. **Pasa rendimiento y visual:** se entrega el swap LOD2→LOD3. Cero assets, cero permisos, cero memoria extra. P6 se resuelve sin pipeline de bundles.
2. **Pasa rendimiento y falla visual:** P6 = bundle propio con LOD2 decimado de los 22 bundles de la BM, con permiso escrito de TFP; sin permiso, no se publica.
3. **Falla rendimiento:** P6 se cierra; el mapa queda en P0-P5 + P7 y se ajusta el destino.

**Por qué no solo Arlene:** el spawner `BloodMoonHorde` (`gamestages.xml`, línea 4428) usa 322 grupos `feralHordeStageGS*`; un grupo de etapa alta ronda 26 clases y Arlene es 1 de ellas (~4%). El juego tiene 38 bundles de zombi; la BM observada cargó 22. Una sonda solo-Arlene no puede mover el 1% low un 10% del total: el efecto se diluye. La sonda y el bundle, si existen, cubren todos los modelos de la BM.

**Evidencia:**

- LOD2: 5.281 vértices / 9.597 índices (~3.199 tris). LOD3: 3.466 / 5.979 (~1.993 tris). Mismo material `HD_Arlene` y 74 huesos; el LOD3 existe en los 3 LODGroups de `arlene.bundle` y no se usa en la práctica (umbral 0.0187, `PostInit` 0.003 ≈ 500 m; corte de render 90 m). Cambiar la malla del LOD2 por la del LOD3 es una asignación de referencia, sin rebuild de Avatar ni bind poses.
- 30 zombis en LOD2 ≈ 102k tris, ~162k vértices y ~60 draw calls; skinning en GPU. La geometría es modesta para una RX 6600; el cuello probable es CPU/animación/PhysX/fill rate. El techo de P6 es bajo: el LOD es una palanca fácil, pero de techo bajo.
- Las 22 mallas de `arlene.bundle` tienen `m_IsReadable=False`. En Unity 2022.3, `Mesh.AcquireReadOnlyMeshData` lanza `InvalidOperationException` si `isReadable=false`; `MeshUtility.AcquireReadOnlyMeshData` es solo Editor. No se puede simplificar en runtime desde la malla cargada.
- El material es compartido entre LOD2 y LOD3; no se tocan texturas, materiales, huesos, bind poses, animaciones ni ragdoll.

**Alcance:**

- Solo la malla del cuerpo en LOD2. No LOD0/LOD1, pelo, ojos, loot ni falling blocks.
- Todos los modelos que la BM puede spawnear (22 bundles observados), incluidos especiales (perro, buitre, araña, crawler) si tienen LOD2/LOD3. El swap es genérico; el bundle, si hace falta, se hace por modelo.
- Sin cambios de gameplay: spawns, IA, cantidad, daño y loot intactos.
- Solo cliente; el dedicado no instala nada. Fail-closed: sin LOD2/LOD3, sin coincidencia de material o de huesos, se deja el original y se registra.

**Pipeline de la sonda (runtime, sin assets):**

1. Al cargar el prefab o en `EntityAlive.PostInit`, localizar el `LODGroup` del cuerpo.
2. Leer los `Renderer` de LOD2 y LOD3. Verificar que el LOD3 tiene el mismo material y el mismo número de huesos (74 en Arlene; el que corresponda en cada modelo).
3. Asignar `sharedMesh` del LOD3 al `SkinnedMeshRenderer` de LOD2. No instanciar mallas, no tocar huesos, no rebuild del Avatar.
4. Config on/off; por defecto off. Log de modelos cambiados y saltados.
5. Medir en BM real de 8 jugadores, 3 pasadas por brazo, mismo save, con y sin swap; 1% low, 0,1% low, frame máximo y picos; captura visual a 16 m y 30 m.
6. Si el `sharedMesh` del LOD3 no comparte bindposes/huesos y deforma, el modelo se salta; el swap no se fuerza.

**Pipeline del bundle (plan B):**

1. Extraer las mallas LOD2 de los 22 bundles con UnityPy/AssetStudio (solo lectura; no redistribuir el original).
2. Decimar en Blender (colapso) o Unity Mesh Simplifier preservando UVs, normales, tangentes y pesos de hueso. Objetivo ≤2.000 tris (igualar LOD3); si el visual a 16 m no llega, subir hasta 2.800 y volver a medir; nunca superar el LOD2 original.
3. Importar en Unity 2022.3.62f2 exacto; construir un AssetBundle de mallas (sin texturas nuevas) para el mismo target del cliente (StandaloneWindows64 bajo Proton o StandaloneLinux64 nativo; confirmar antes). Mantener el material original.
4. Cargar el bundle al inicio del mod, mapear por modelo/variante, asignar `sharedMesh` al SMR de LOD2; validar huesos, material y bounds; fallback al original.
5. Un bundle versionado; pin a V3.4.0 b10; fail-closed si el juego cambia.
6. Legal: permiso escrito de TFP antes de distribuir; sin permiso, el bundle no se publica. La sonda no usa assets derivados y no lo necesita.

**Presupuesto:**

- Frame time: ≥10% mejor 1% low o ≥25% menos picos en BM real; 1% low ≥30 FPS, 0,1% low ≥15 FPS, frame máximo ≤100 ms. La memoria es restricción, no objetivo.
- Vértices: LOD2 ≤3.199 tris original; LOD3 1.993; bundle ≤2.000 tris por malla (hasta 2.800 solo si el visual lo exige). Con LOD3, 30 zombis bajan de ~102k a ~60k tris (-40%); el ahorro de skinning es proporcional.
- Memoria: el swap no añade memoria (reutiliza la malla LOD3 ya cargada). El bundle añade ~3 MB para 22 mallas decimadas y no descarga los originales; medir RSS/VRAM antes/después. Límite: +5 MB.
- Draw calls: sin cambio; el ojo y el pelo no se tocan.

**Riesgos:**

- Visual: el LOD3 está pensado para ~500 m; a 16 m puede verse demasiado simple. El criterio visual a 16 m decide; si falla, plan B.
- Skin binding: si el LOD3 no comparte bindposes/huesos, deforma; fail-closed y verificación visual.
- Update del juego: bundles, nombres y huesos cambian; pin y fail-closed.
- Legal: derivados de assets de TFP; solo con permiso escrito. Política del foro [E], no asesoría legal.
- Compatibilidad: otros mods que reemplacen modelos de zombi; el swap debe detectar y ceder; matriz de 26 mods.
- Multiplayer: solo cliente; el servidor no ve la malla; sin desync de gameplay. EAC off.
- Herramientas: Unity 2022.3.62f2 no instalado; el bundle lo requiere. La sonda no.

**Criterio de descarte:**

- Si la sonda no mueve el 1% low ≥10% ni reduce picos ≥25% en la BM real, P6 se cierra; no se construye el bundle.
- Si pasa rendimiento pero el visual a 16 m es inaceptable y no hay permiso de TFP, P6 se cierra igualmente.
- Si el juego se actualiza y rompe el swap, P6 se apaga; no se persigue.

**Aceptación:**

- Sonda: BM real 8 jugadores, 3 pasadas por brazo, mismo save; 1% low ≥30 FPS, 0,1% low ≥15 FPS, frame máximo ≤100 ms; mejora ≥10% en 1% low o ≥25% menos picos vs 1.0.0; sin regresión visual perceptible a 16 m (captura comparativa); log de cobertura; sin crashes.
- Bundle (si aplica): misma barra + carga sin errores, fallback correcto, memoria +≤5 MB, compatibilidad 26 mods y permiso escrito archivado.

**Consecuencias en el mapa:** P6 deja de ser «reemplazar assets» y pasa a ser «swap LOD3 primero; bundle solo si el visual falla y hay permiso». La sonda pertenece a la campaña post-mapa (`## Out of scope`), no a un ticket nuevo. Si falla, P6 se cierra y el destino se ajusta a P0-P5 + P7.
