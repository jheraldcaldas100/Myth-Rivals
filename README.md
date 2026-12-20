# Myth Rivals

Autobattler 1v1 de mitologías. Primera versión: arena griega contra un bot.

## Jugar
- **Navegador:** con la versión web ya compilada en `builds/web`, ejecuta esto y abre http://localhost:8123
  ```powershell
  node tools/servir-web.js
  ```
- **Unity:** abre `unity/MythRivals` con Unity 6000.7.1f1, abre `Assets/Scenes/Juego.unity` y pulsa Play.
  Pon la ventana Game en vertical (1080x1920).

## Estructura
- `data/griega.json`: campeones, tropas, hechizos y reglas. **El balance se ajusta aquí**; Unity lo copia solo
  al dar a Play y al compilar.
- `src/MythRivals.Core`: reglas en C# puro (combate, draft, partida y bot). Unity lo usa como paquete local.
- `unity/MythRivals`: el juego. Solo muestra y recoge toques; no decide resultados.
- `tools/MythRivals.Sim`: simulador de partidas para medir el balance.
- `tests/MythRivals.Tests`: pruebas de cada mecánica.

En el JSON, 1000 de distancia es una casilla y los tiempos que terminan en `Ms` van en milisegundos.

## Cambiar el arte
Las figuras actuales se dibujan por código (`Art.cs`) y son provisionales. Para reemplazar una, añade un PNG
importado como Sprite en `unity/MythRivals/Assets/Resources/Arte` con su clave:
- Tropas y hechizos: su `id` del JSON (`hoplitas`, `egida`...).
- Campeones: `zeus`, y por rama y nivel `zeus_tormenta_2`, `zeus_tormenta_3`, `medusa_petrificadora_2`...

El PNG debe ser cuadrado y con "Pixels Per Unit" igual a su ancho, para que mida lo mismo que la figura provisional.

## Comandos
```powershell
dotnet test tests/MythRivals.Tests
```
```powershell
dotnet run -c Release --project tools/MythRivals.Sim -- 4000 1 - partidas
```
Parámetros: número de partidas, semilla, ruta del JSON (`-` usa el incluido) y modo:
`partidas`, `duelos`, `cartas`, `hechizos`, `sesgo` o `todo`.

Unity sin abrir el editor, desde Git Bash y con el proyecto cerrado:
```bash
tools/unity.sh probar   # juega una partida completa pulsando botones; capturas en artifacts/unity/capturas
tools/unity.sh web      # genera builds/web
```
Dentro de Unity, la versión web también se genera en el menú Myth Rivals.

## Reglas
- Mazo: 1 campeón, 4 tropas y 3 hechizos. Tablero: 5 columnas y 4 filas por jugador.
- 4 vidas. Se pierde 1 por ronda y 2 desde la ronda 5 (Showdown). Toda partida dura de 4 a 6 rondas.
- 2 elecciones por ronda entre 3 cartas. En la ronda 1 solo salen tropas.
- Rama del campeón gratis en la ronda 2. Su nivel 3 puede salir desde la ronda 4.
- Máximo 8 grupos. Mejorar una tropa afecta a todos sus grupos.
- Al colocar, se ve al rival como quedó en la ronda anterior.
- A los 30 s de combate, todos pierden vida cada segundo, cada vez más, para forzar el final.
- Si ambos ejércitos caen a la vez, gana quien hizo más daño.

## Cómo se conectan las reglas y Unity
`Match` maneja la partida: `ChooseBranch`, `Pick`, `Move`, `StartCombat` y `EndCombat`.
`Combat.Step()` avanza 1/20 s. Después, `Units` da las posiciones y la vida, y `Events` lo ocurrido en ese
paso (ataques, rayos, petrificaciones) para lanzar animaciones y efectos. La misma semilla con las mismas
acciones da siempre el mismo combate.

## Balance medido (12 000 partidas, mazos al azar, mismo bot)
Victorias: Zeus 50,7 %, Medusa 49,3 %. Ramas entre 47,9 % y 51,5 %. Tropas entre 47,3 % y 52,9 %.
Son datos de un bot sencillo: sirven para detectar desequilibrios grandes, no reemplazan probar con personas.
