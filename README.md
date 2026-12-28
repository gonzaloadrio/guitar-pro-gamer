# Guitar Pro Gamer .NET

C# / Godot 4.7 (.NET) port of [`guitar-pro-gamer`](../../guitar-pro-gamer), with a new **3D Rocksmith-style play screen**.

Guitar amp + viewer + game to learn Guitar Pro songs with your real guitar (plug it into the audio interface):
the notes and chords travel down a neon fretboard towards the hit plane, the app listens to your guitar (pitch / chord
detection) and scores you.

* Formats: `.gp3 .gp4 .gp5 .gpx .gp` (also drag & drop) and converted songs (`.rsong`). All your songs live in one folder, `GuitarProGamer/songs` inside your music folder (change it under **Manage**): the examples shipped with the app are copied there, and so are conversions and any file or folder you add or drop. The library also lists Rocksmith `.psarc` packages found there and in the Steam `dlc` folder on Linux. Under **Filters**, choose **Playable** or **Not converted**. Conversion reads guitar or bass arrangements in XML or, if there is none, in the compiled SNG format of official packages. Packages that bundle several songs (such as `songs.psarc`) are not supported.
* Modes: *Listen and watch*, *Learn* (waits for you) and *Challenge* (timing + pitch scoring, stars, XP and levels).
* Built-in amp with presets, guided tuner, chord-change trainer, spectrogram, loop of bars, speed control, backing audio for converted songs.
* Languages: English and Spanish (Settings).

## Run

Requirements: Godot 4.7 **.NET** (`godot-mono`), the .NET SDK (10) and PulseAudio / PipeWire.

```
dotnet build                      # or open GuitarProGamer.sln in Rider and build
godot-mono --path .               # or open the project in the Godot editor
```

> **Arch/CachyOS note:** if `dotnet build` fails with *“Workload set version … has missing manifests”* (a broken system
> workload install, unrelated to this project) either run `sudo dotnet workload repair`, or build with
> `MSBuildEnableWorkloadResolver=false dotnet build` (the same variable works when launching Rider / Godot).
> `NuGet.config` points to the offline `Godot.NET.Sdk` packages shipped with the `godot-mono` package.

## Controls

* `Space` play / pause · `Esc` pause menu · `Ctrl+F` search songs.
* The colored tail behind a fret number shows how long to let the string ring. Pick each repeated note again unless it is tied (shown in parentheses).
* Drag up/down over the highway to move through the song · mouse wheel = one beat · `Ctrl` + wheel = note spacing.
* In the library or song search, choose **Preview** to see a miniature fretboard at normal speed and hear the recording or the selected track’s guide notes. Pause, drag the timeline or open the **Bar** menu to jump to a section. **Close** or `Esc` returns to the song card without changing your practice session.
* Bar strip (top): click = jump, drag = choose a block to repeat, double-click = clear it.

## Code layout (`src/`)

| Folder | Contents |
|---|---|
| `Core/` | `Cfg` (settings + progress JSON), `I18n` / `I18nEs` (translations, printf-style formatter) |
| `Songs/` | song model, Guitar Pro readers (`GpBinary`, `GpifReader`), `TrackBuilder`, chords, catalog, `.rsong` I/O |
| `Audio/` | `AudioEngine` (amp chain on Godot buses), `Dsp` (FFT, YIN), `Analyzer` (thread), `SynthBank` (click + guide) |
| `Game/` | `SongPlayer`, `GameSession`, `GameJudge` (scores what you play), chord helpers |
| `Convert/` | `.psarc` reader, Rocksmith XML / SNG arrangement parsers and converter |
| `Ui/` | `Main` (root), `Highway3D` (the 3D highway), `HudOverlay`, `GameScreen`, menu / library / result screens, dialogs |
| `Tests/` | `SelfTest` (parsers, DSP, round trips, `.psarc` conversion) |

Shaders live in `shaders/` (neon gems, frames, floor, animated backdrop and menu poster lighting).
Menu styling lives in `src/Ui/Stage.cs` and `src/Ui/UiSkin.cs`. The artwork and Fira Sans fonts ship in `art/` with the [font license](art/OFL.txt).
The UI is built in code (no `.tscn` per screen); `scenes/Main.tscn` only hosts the `Main` node.

## Tests

```
godot-mono --headless --path . res://scenes/SelfTest.tscn                      # parsers, DSP, round trips
# Queue of 10,001 files, cancellation, 2,000 synthetic conversions and filtering
XDG_DATA_HOME="$(mktemp -d)" GPG_TEST=1 godot-mono --headless --max-fps 120 --path . -- --converter-test
godot-mono --headless --path . res://scenes/SelfTest.tscn -- "--convert=song.psarc --audio"

# simulated student feeding synthetic guitar audio through the real judge (needs a display; xvfb works)
GPG_TEST=1 xvfb-run -a godot-mono --display-driver x11 --rendering-driver opengl3 --path . -- --simaudio --screen=game   # Challenge
GPG_TEST=1 xvfb-run -a godot-mono --display-driver x11 --rendering-driver opengl3 --path . -- --simwait  --screen=game   # Learn
# screenshots
xvfb-run -a godot-mono --display-driver x11 --rendering-driver opengl3 --path . -- --screen=game --song=res://canciones/03_camino_facil_acordes_basicos.gp5 --event=40 --back=1200 --shot=/tmp/a.png --frames=60
```
`GPG_TEST=1` makes the app use `test_*.json` files so your real progress is untouched.
Other debug flags: `--lang=en|es --dlg=amp|tuner|trainer|settings|options|pause|conv|manager|search|audio --measure=N --mode=0|1|2 --sim --result --preview`.
