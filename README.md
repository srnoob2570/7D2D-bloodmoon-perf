# 7D2D Blood Moon Performance

Investigación técnica de Fase 1 para reducir las caídas de FPS durante la Luna de Sangre en **7 Days to Die V3.4.0 (b10)**.

**Estado:** Fase 1 en revisión (segunda pasada). No hay código de mod todavía. Este repositorio contiene la investigación, el protocolo de medición y la hoja de ruta; la implementación y el diseño del mapa quedan fuera de esta etapa.

## Documento principal

- [`docs/investigacion-tecnica.md`](docs/investigacion-tecnica.md) — arquitectura relevante, cuellos de botella confirmados frente a hipótesis, posibilidades reales de modificación, técnicas aplicables, herramientas, propuestas clasificadas y hoja de ruta.

## Resumen en una página

- **La primera pasada se quedó corta.** El límite de 12 zombis es **por jugador**, no total: las parties se fusionan a 80 m y el cupo por cliente es `min(30, 12 × miembros)`, así que con 8 jugadores juntos son 30 vivos; separados, 96 en total. En la sesión de Luna de Sangre del 29/11 con 7-8 jugadores, el cliente se quedó en **5,9 FPS con 0 zombis vivos**, 780 spawns forzados y 711 cargas de assets **síncronas** en el hilo principal.
- El cuello de esa sesión no era la IA ni el tick de entidades: era la **cola de instanciación de entidades**. `EntityAsyncManager.Update` solo procesa la cabeza de la cola; si esa carga no termina, todo lo demás espera. Cuando llega un paquete de red de una entidad posterior, el cliente la fuerza con `WaitForComplete` y cae a `Resources.Load` síncrono. En la BM analizada, los zombis nunca llegaron a aparecer (`Zom: 0`).
- Casi la mitad del storm no era de zombis: **235 loot containers** y **127 falling blocks** pendientes en la misma ventana. Reducir solo zombis no habría arreglado el pico.
- La hipótesis principal revisada es: **arreglar la cola FIFO / precargar assets / limitar el storm de entidades**, y solo después medir IA, animación y render. Sigue sin haber código de mod; el detalle y la evidencia están en la sección 13 del documento.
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
