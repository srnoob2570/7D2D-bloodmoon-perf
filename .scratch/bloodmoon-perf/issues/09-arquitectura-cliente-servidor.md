# Definir arquitectura cliente/servidor y empaquetado

Type: grilling
Status: claimed
Blocked by: —

## Question

¿Cómo se empaqueta y se divide el mod entre cliente y servidor dedicado?

Puntos a decidir:

- Un mod con un solo ensamblado y detección de rol, o ensamblados separados para cliente y servidor.
- Qué parches viven en cada lado y cómo se evita ejecutar lógica de servidor en el cliente o al revés.
- Configuración compartida, valores por defecto y sincronización de ajustes.
- Version mismatch cliente/servidor: bloquear, avisar o degradar.
- Instalación en el dedicado, en los clientes y en una partida de prueba; compatibilidad con los 26 mods.
- Puntos de extensión y reglas de seguridad para no romper el juego si un método cambia.

Entregar: estructura de carpetas/ensamblados, responsabilidades por lado, configuración, reglas de compatibilidad y riesgos. No implementar.
