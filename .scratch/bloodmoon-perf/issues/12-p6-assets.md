# Definir el alcance de P6 (assets)

Type: grilling
Status: open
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
