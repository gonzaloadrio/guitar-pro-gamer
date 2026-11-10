# Guitar Pro Gamer .NET

Port a C# / Godot 4.7 (.NET) de [`guitar-pro-gamer`](../../guitar-pro-gamer), con una **pantalla de juego 3D al estilo Rocksmith**.

Ampli de guitarra + visor + juego para aprender canciones de Guitar Pro con tu guitarra de verdad (enchufada a la interfaz de audio):
las notas y los acordes bajan por un mástil de neón hacia el plano de golpeo, la app escucha tu guitarra (detección de nota / acorde) y te puntúa.

* Formatos: `.gp3 .gp4 .gp5 .gpx .gp` (también arrastrando el archivo) y canciones convertidas (`.rsong`). Los `.psarc` de Rocksmith se convierten desde la propia app.
* Modos: *Escuchar y mirar*, *Aprender* (espera a que toques) y *Reto* (puntúa tiempo y afinación, estrellas, XP y niveles).
* Ampli con presets, afinador guiado, entrenador de cambios de acordes, espectrograma, repetición de compases, velocidad y audio de fondo en canciones convertidas.
* Idiomas: inglés y español (en Ajustes).

## Arranque

Necesitas Godot 4.7 **.NET** (`godot-mono`), el SDK de .NET (10) y PulseAudio / PipeWire.

```
dotnet build                      # o abre GuitarProGamer.sln en Rider y compila
godot-mono --path .               # o abre el proyecto en el editor de Godot
```

> **Nota Arch/CachyOS:** si `dotnet build` falla con *“Workload set version … has missing manifests”* (instalación de workloads
> del sistema rota, no tiene que ver con este proyecto) ejecuta `sudo dotnet workload repair`, o compila con
> `MSBuildEnableWorkloadResolver=false dotnet build` (la misma variable sirve al lanzar Rider / Godot).
> `NuGet.config` apunta a los paquetes `Godot.NET.Sdk` sin conexión que trae el paquete `godot-mono`.

## Controles

* `Espacio` tocar / pausa · `Esc` menú de pausa · `Ctrl+F` buscar canciones.
* Arrastra arriba/abajo sobre el mástil para moverte por la canción · rueda = un pulso · `Ctrl` + rueda = separación de las notas.
* Barra de compases (arriba): clic = saltar, arrastrar = elegir un bloque a repetir, doble clic = quitarlo.

## Estructura del código (`src/`)

| Carpeta | Contenido |
|---|---|
| `Core/` | `Cfg` (ajustes y progreso en JSON), `I18n` / `I18nEs` (traducciones y formateador tipo printf) |
| `Songs/` | modelo de canción, lectores de Guitar Pro (`GpBinary`, `GpifReader`), `TrackBuilder`, acordes, catálogo, `.rsong` |
| `Audio/` | `AudioEngine` (cadena del ampli en buses de Godot), `Dsp` (FFT, YIN), `Analyzer` (hilo), `SynthBank` (metrónomo y nota guía) |
| `Game/` | `SongPlayer`, `GameSession`, `GameJudge` (puntúa lo que tocas), utilidades de acordes |
| `Convert/` | lector de `.psarc`, lector de arreglos y conversor de Rocksmith |
| `Ui/` | `Main` (raíz), `Highway3D` (el mástil 3D), `HudOverlay`, `GameScreen`, menú / biblioteca / resultados, diálogos |
| `Tests/` | `SelfTest` (lectores, DSP, ida y vuelta, conversión `.psarc`) |

Los shaders están en `shaders/` (gemas de neón, marcos, suelo, fondo animado y aurora del menú).
La interfaz se construye en código (sin un `.tscn` por pantalla); `scenes/Main.tscn` solo contiene el nodo `Main`.

## Pruebas

Ver los comandos en [README.md](README.md#tests). `GPG_TEST=1` usa ficheros `test_*.json` para no tocar tu progreso.
