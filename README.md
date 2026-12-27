# Gungeon Armory Sandbox

Mod sandbox y consola de pruebas para **Enter the Gungeon** (Windows x64, Unity Mono) basado en **BepInEx 5**.

Permite abrir una ventana superpuesta dentro del juego para dar armas u objetos por ID/nombre, usar un buscador visual con filtros, revelar mapas, inspeccionar tu inventario con el desglose de maldición, activar munición infinita o modo dios, y generar paquetes aleatorios por categoría.

> **Aviso:** Este es un proyecto **no oficial** creado únicamente para pruebas y uso en un solo jugador. No está afiliado, respaldado ni patrocinado por **Dodge Roll** ni **Devolver Digital**. Requiere una copia legítima de *Enter the Gungeon*. Este repositorio **no incluye archivos del juego, binarios compilados ni copias de BepInEx**, y el mod **no modifica** los archivos originales del juego (`Assembly-CSharp.dll`, `EtG.exe`, etc.).

## Características y controles

- **`F2`**: abre o cierra el panel del mod (`CONSOLA` y `BUSCADOR VISUAL`) liberando el cursor del juego.
- **`F3`**: alterna el cursor por software dibujado por el mod (útil si el cursor del sistema no aparece en pantalla completa).
- **Buscador visual**: filtra todo el catálogo en tiempo real por nombre, tipo (`Arma`, `Pasivo`, `Activo`) y calidad (`S`, `A`, `B`, `C`, `D`, etc.) para entregar o spawnear con un clic.
- **Barra de botones rápidos**: acceso directo a acciones frecuentes (`Pack Aleat.`, `Purificar`, `Equipo`, `Mapa`, `Munición`, etc.).

## Comandos de consola

| Comando | Descripción |
| --- | --- |
| `give <id \| nombre>` | Entrega directamente un arma u objeto al jugador. |
| `spawn <id \| nombre>` | Genera un arma u objeto en el suelo cerca del jugador. |
| `list <texto>` / `search <texto>` | Busca armas u objetos en el catálogo cargado. |
| `ammo` | Rellena la munición y el cargador de las armas actuales. |
| `infammo [on \| off]` | Activa/desactiva munición infinita (incluye armas de haz como *Mourning Star*). |
| `god [on \| off]` | Activa/desactiva invulnerabilidad (modo dios). |
| `heal` | Cura completamente al jugador. |
| `armor [n]` | Añade armadura (por defecto `1`). |
| `keys [n]` | Añade llaves (por defecto `1`). |
| `money [n]` | Añade casquillos/dinero. |
| `blanks [n]` | Añade fogueos (*blanks*). |
| `map` / `reveal` | Revela todas las salas del piso actual. |
| `map on` / `map off` | Activa/desactiva el revelado automático al cambiar de piso. |
| `inv` / `inventory` / `equipo` / `items` | Muestra armas, objetos, recursos y el **desglose y total de maldición** (avisa si `>= 10`). |
| `cleanse` / `purify` / `purificar` / `uncurse` | Deja la maldición en `0`, reinicia el medidor de vasijas malditas y elimina a *Lord of the Jammed* si estaba activo. |
| `curse [0 \| -n \| +n \| valor]` | Consulta, suma, resta o fija puntos de maldición (elimina a *Lord of the Jammed* si baja de `10`). |
| `pack` / `kit` / `random` / `loadout` | Entrega un conjunto aleatorio (`1` arma S, `1` objeto S, `2` armas A/B/C, `2` objetos A/B/C, `+5` llaves, `+10` blanks, `+3` armor y `+5` contenedores de vida). Usa `pack clear` para limpiar antes de dar el paquete. |
| `clear` | Limpia el registro de la consola del mod. |
| `help` | Muestra la lista de comandos disponibles. |

## Requisitos

1. Una instalación legítima de **Enter the Gungeon** para Windows (x64, Unity Mono).
2. **BepInEx 5.x (x64)** instalado en la carpeta del juego. Descárgalo desde los lanzamientos oficiales: <https://github.com/BepInEx/BepInEx/releases>
3. **Windows .NET Framework 3.5** (`C:\Windows\Microsoft.NET\Framework64\v3.5\csc.exe`) para compilar `GungeonArmoryMod.cs` contra CLR `v2.0.50727`.
4. **Node.js** para ejecutar el script de compilación e instalación.

## Compilación e instalación

Asegúrate de que el juego (`EtG.exe`) esté cerrado antes de instalar o actualizar la DLL.

En PowerShell, dentro de la carpeta del repositorio:

```powershell
$env:ETG_DIR = "D:\games\EnterTheGungeon"
node build-and-install.mjs
```

El script compila `GungeonArmoryMod.cs` en `dist\GungeonArmoryMod.dll` y lo copia a `<ETG_DIR>\BepInEx\plugins\GungeonArmoryMod.dll`.

Al abrir el juego, puedes confirmar que el plugin cargó revisando `<ETG_DIR>\BepInEx\LogOutput.log` (`Gungeon Armory Sandbox v1.0.8 cargado`).

## Desinstalación

Para quitar únicamente el mod:

```powershell
.\uninstall.ps1
```

Para eliminar también BepInEx de la carpeta del juego:

```powershell
.\uninstall.ps1 -RemoveBepInEx
```

Si tu juego está en otra ruta, pasa `-GameDir "RUTA\A\EnterTheGungeon"`.

## Historial de versiones

- **`v1.0.0`**: Lanzamiento inicial con consola `F2`, buscador visual y comandos sandbox (`give`, `spawn`, `list`/`search`, `ammo`, `infammo`, `god`, `heal`, `armor`, `keys`, `money`, `blanks`, `clear`, `help`).
- **`v1.0.1`**: Desbloqueo del cursor mientras el panel está abierto (`CursorOverride`, `ClipCursor`) y cursor por software con `F3`.
- **`v1.0.2`**: Comando `map` / `reveal` para revelar el piso actual y modo automático `map on` / `map off`.
- **`v1.0.3`**: Comando `inv` (`inventory` / `equipo` / `items`) para inspeccionar el equipamiento y recursos actuales.
- **`v1.0.4`**: Comando `pack` (`kit` / `random` / `loadout` y `pack clear`) para generar conjuntos aleatorios por categoría.
- **`v1.0.5`**: Corrección de `infammo` y `ammo` para armas de haz que consumen munición mediante `LoseAmmo` (como *Mourning Star*).
- **`v1.0.6`**: Desglose de maldición por arma/objeto, maldición total y aviso de *Lord of the Jammed* en `inv`, además de rutas portables en `build-and-install.mjs` y documentación en `README.md`.
- **`v1.0.7`**: Comandos `cleanse`/`purify` y `curse [0|-n|+n|valor]` más botón rápido `Purificar` (reorganizado en 2 filas) para quitar o ajustar maldición sin altares y eliminar a *Lord of the Jammed* si baja de `10`.
- **`v1.0.8`**: Aislamiento completo de entrada (`BraveInput`, `GungeonActions`, `SetInputOverride`, `SuppressThisClick`, `FlushAll` y guardia de 4 frames tras cerrar) para evitar que pulsar `Ejecutar` o cualquier botón del panel dispare armas en la habitación.

## Licencia

Distribuido bajo licencia **MIT**. Consulta el archivo [LICENSE](LICENSE).
