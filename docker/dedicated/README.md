# Servidor dedicado local con Docker (pruebas manuales)

Levanta un servidor dedicado de **7 Days to Die V3.4.0 (b10)** reutilizando los archivos locales del juego en modo solo lectura (`GAME_DIR`), montando `BloodMoonBags` y `BloodMoonPerf` desde el repositorio y cargando tus mods compartidos desde `EXTRA_MODS_DIR` (`~/.local/share/7DaysToDie/Mods` por defecto, para compatibilidad con mods de red/texturas como `PaintUnlocked` o `OcbCustomTextures`).

## 1. Preparar `.env`

```bash
cp .env.example .env
```

En `.env` configura tu `ADMIN_STEAM_ID` (SteamID64, por ejemplo `7656119...`) para entrar con permisos de administrador (`permission_level="0"`). Si no lo sabes de antemano, puedes omitirlo, conectarte una vez al servidor y revisar tu ID en los logs (`docker compose logs | grep -E "Steam|EOS"`) o darte admin por Telnet.

Asegúrate de haber compilado e instalado los mods en tu cliente Linux antes de conectarte:

```bash
scripts/build.sh
scripts/install.sh
```

## 2. Arrancar el servidor

```bash
docker compose up -d --build
docker compose logs -f
```

Espera a ver en el log:

- `[BMB] init version=1.3.2 game=V.3.40.10`
- `[BMB] bolsas on ...`
- `StartGame done` / `Server started` (o `docker compose ps` en estado `healthy`)

## 3. Conectarse como admin desde el cliente

1. Inicia **7 Days to Die sin EAC** (desde Steam → *Show game launcher* → desmarca *Use Easy Anti-Cheat*).
2. Ve a **Join a Game** → **Connect to IP**:
   - IP: `127.0.0.1`
   - Puerto: `26900`
3. Dentro del juego abre la consola (`F1`) y verifica tus permisos con `dm` o `cm`:
   - `dm` (Debug Menu), `cm` (Creative Menu)
   - `settime 7 21 50` para saltar justo antes de la Blood Moon del día 7 (22:00)
   - `se` / `se 0 zombieArleneFeral 10` para generar oleadas de prueba
   - `giveself bmpBagCollectorChest 1` (con `cm` o comando) para colocar el cofre recolector

## 4. Consola del servidor (Telnet / Web)

- **Telnet** (solo `localhost`): `telnet 127.0.0.1 8081` (contraseña por defecto: `testadmin`), o por `nc`:
  ```bash
  { sleep 0.5; printf 'testadmin\r\n'; sleep 0.5; printf 'gettime\r\n'; sleep 0.5; printf 'exit\r\n'; } | nc -w 3 127.0.0.1 8081
  ```
  - Ejemplo para dar admin manual en vivo: `admin add <nombre_jugador> 0`
  - Para forzar guardado: `saveworld`
- **Web Dashboard** (solo `localhost`): <http://127.0.0.1:8080>
- **Logs y saves**: quedan en `.docker-data/logs/` y `.docker-data/Saves/`.

## 5. Iterar tras cambiar código

```bash
scripts/build.sh
scripts/install.sh
docker compose restart
```

## 6. Parar o limpiar

```bash
docker compose down        # guarda el mundo via Telnet y detiene el contenedor
rm -rf .docker-data/Saves  # opcional: reiniciar el save desde cero
```
