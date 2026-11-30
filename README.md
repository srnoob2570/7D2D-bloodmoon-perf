# 7D2D Blood Moon Performance

Investigación técnica de Fase 1 para reducir las caídas de FPS durante la Luna de Sangre en **7 Days to Die V3.4.0 (b10)**.

**Estado:** Fase 1 cerrada. No hay código de mod todavía. Este repositorio contiene la investigación, el protocolo de medición y la hoja de ruta; la implementación y el diseño del mapa quedan fuera de esta etapa.

## Documento principal

- [`docs/investigacion-tecnica.md`](docs/investigacion-tecnica.md) — arquitectura relevante, cuellos de botella confirmados frente a hipótesis, posibilidades reales de modificación, técnicas aplicables, herramientas, propuestas clasificadas y hoja de ruta.

## Resumen en una página

- El juego ya reparte las actualizaciones de entidades y limita la IA por distancia. Con la configuración actual (**BloodMoonEnemyCount = 12**) el límite real es de **12 zombis simultáneos**, no 8: el `maxAlive="8"` que circula es el ejemplo comentado de `gamestages.xml`, mientras que las etapas altas usan `maxAlive="256"`.
- A 12 zombis, el coste del tick de entidad y de la IA es pequeño en comparación con un frame de 16,7 ms. La causa de las caídas **no está identificada** y probablemente no sea «hay demasiados zombis».
- Los sospechosos con evidencia de código son: animación/skinning con `AlwaysAnimate`, LODs poco agresivos, malla dinámica y daño a bloques, ragdolls al morir, parches de los 26 mods instalados y posibles picos de GC. Ninguno está confirmado como causa en esta partida.
- El juego incluye un capturador de rendimiento (`pp`) que registra frame time, 1% low, picos, atribución a GC y conteos de entidades. Es la primera herramienta a usar; no hace falta escribir un mod para el diagnóstico inicial.

## Medición rápida

En la consola del juego (F1), antes de la Luna de Sangre:

```text
pp start 60
```

(`60` es el FPS objetivo de la captura, no la duración; la captura sigue hasta que la pares.)

Al terminar:

```text
pp stop
```

El log indica la ruta exacta de los CSV (`PerformanceCaptures/<fecha>/`). Guarda junto a los CSV: versión del juego, lista de mods, save, hora del juego, posición y ajustes gráficos.

## Alcance

- **Fase 1 (este repositorio):** investigación y documento técnico.
- **Fase 2 (futura):** estrategia de optimización, prototipos medidos y, cuando corresponda, planificación del mapa con Wayfinder.
- No se asume que ningún mod existente resuelva el problema. Los mods de terceros se citan como evidencia y arte previo, no como dependencias.

## Estructura

```text
.
├── README.md
├── docs/
│   └── investigacion-tecnica.md
└── .gitignore
```

Cuando empiece la implementación se añadirán `src/`, `scripts/` y la carpeta del mod, siguiendo la convención de los otros proyectos 7D2D.
