# SNES games in C#

Write Super Nintendo games in C#, with IntelliSense and a debugger, and get a real `.sfc` ROM.

![Visual Studio Code stopped at a breakpoint in a game, with the local variables, and the game running in the emulator](docs/screenshot.png)

> **Early version.** It works on Macs with Apple silicon only, and names and behaviour can still change.

```
C# ──Roslyn──▶ C ──816-tcc──▶ 65816 assembler ──wla-dx──▶ game.sfc ──▶ Mesen
```

## Start

```sh
./setup.sh                                    # once: downloads the tools, packs Snes.Sdk into artifacts/packages
dotnet run --project Examples/10-Platformer   # builds the ROM and plays it
```

You need a Mac with Apple silicon and the .NET 10 SDK.

**VS Code / VSCodium** with [DotRush](https://github.com/JaneySprings/DotRush): `Cmd+Shift+B` runs the game of the open file, `F5` runs DotRush's active project. Hovering over anything from `Snes` shows its documentation, and things the console cannot do are underlined as `SNES…` errors while you type.

**Keys in the emulator:** arrows, `A` = B, `S` = A, `Z` = Y, `X` = X, `Q`/`W` = L/R, `D` = Start, `E` = Select. Game controllers work too.

## Examples

| | Shows |
|---|---|
| `01-HelloWorld` | Video mode, text, the bare main loop |
| `02-Controls` | Held, pressed and released buttons, two players |
| `03-Backgrounds` | Two scrolling layers, parallax, a sprite in front of a layer or behind it |
| `04-VideoModes` | Modes 0, 1 and 3: layers against colours |
| `05-SpritesAndTiles` | The same picture as a sprite, at any pixel, and as a tile, in the grid of a layer; hearts on the text layer |
| `06-Audio` | Music, sound effects, volume, panning |
| `07-Mode7` | Rotation and zoom; a landscape in perspective |
| `08-Effects` | HDMA gradient and wave, window, colour math, mosaic, brightness |
| `09-SaveData` | Battery-backed saves |
| `10-Platformer` | A complete small game: levels that scroll in all directions, slopes, lifts, doors, a cave, a camera and transitions of its own. A good start for your own game |
| `11-Fonts` | Your own font from a picture, text in several colours |
| `12-SpcMusic` | A player for `.spc` files; add your own to its `music` folder |
| `13-Camera` | A large world with three levels: 7 screens to the right, 3 down, 8 to the right. A linear and a following camera, and the slide from one level to the next, like in Mega Man |

## A new game

```sh
dotnet new install artifacts/packages/Snes.Templates.1.0.0.nupkg      # once
dotnet new snes -o ~/MyGame --sdk-source "$PWD/artifacts/packages"
cd ~/MyGame
dotnet run
```

The template has a small game (title, player, coins, music), a `.gitignore`, and a `.vscode` folder in which `Cmd+Shift+B` plays and `F5` debugs the game. `--sdk-source` writes a `nuget.config` that points to the local package; leave it out inside this folder, or if the source is already known. Outside this folder the emulator has to be in `/Applications`, or named in `SNES_EMULATOR` or `<SnesEmulator>`: `tools/mesen/Mesen.app` works.

After a change in `Snes.Templates`, build `Snes.slnx` and install the package again with `--force`.

### Without the template

```sh
dotnet new console -o MyGame
cd MyGame
dotnet add package Snes.Sdk
dotnet run
```

That is all: the package brings the compiler, the assembler, the engine and the editor support. Inside this folder `nuget.config` points to the local package. Elsewhere, name the source once:

```sh
dotnet nuget add source /path/to/SNES-devkit/artifacts/packages --name snes
```

The unchanged template already works, because `Console.WriteLine` writes to the screen. Top-level statements are fine for a real game too; local functions can share their variables. The [package readme](Snes.Sdk/README.md) has a small example. Projects with `<ImplicitUsings>enable</ImplicitUsings>`, like this one, get only `using System;` from it: `using Snes;` is always written in the file.

### Namespaces and class libraries

The engine is in the namespace `Snes`, so files start with `using Snes;`. Namespaces cost nothing. In the ROM, names have only the class: `Platformer.Player.Body` is `Player_Body`, for example for `--read`. If two namespaces have a class with the same name, the second one gets a number, `Player_Body_2`.

Give a namespace another name than your classes and those of the engine. Inside `namespace Sprites;`, the name `Sprites` no longer means the class of the engine.

Code for several games can go into a class library:

```sh
dotnet new classlib -o MyLibrary
dotnet add MyLibrary package Snes.Sdk
dotnet add MyGame reference MyLibrary
```

The translator needs source code, so the game compiles the files of the library together with its own. That has three effects: only the parts that the game uses get into the ROM, `internal` members are visible to the game, and libraries that exist only as a `.dll` or NuGet package do not work. Pictures, music and sounds belong in the project of the game.

### Assets

This is the short version. [docs](docs/README.md) explains all settings of the [project file](docs/project-file.md), [tiles](docs/tiles.md), [large levels](docs/levels.md), [backgrounds](docs/backgrounds.md) and [palettes](docs/palettes.md) step by step.

Add assets in the project file:

```xml
<SnesBackground Include="assets/sky.png" Colors="16" Palette="1" />
<SnesTiles Include="assets/player.png" Size="16" />
<SnesMusic Include="assets/song.it" />
<SnesMusic Include="music/*.spc" />
<SnesFont Include="assets/letters.png" />
<SnesTiles Include="assets/hud.png" Size="8" Colors="4" />
```

They appear as `Assets.Sky`, `Assets.Player`, `Assets.Song` and so on.

| Item | File | Options |
|---|---|---|
| `SnesBackground` | PNG up to 512x512. 15 colours per 8x8 tile, several palettes if needed | `Colors` 4, 16, 256; `Palette` 0-7; `Priority` |
| `SnesTiles` | PNG with a grid of square tiles: frames of sprites, tiles of a level, hearts and frames. 15 colours, up to 16 KB. With `Colors="4"` for the text layer: `Size="8"`, up to 256x256 pixels, 160 different tiles, 3 colours per tile, 9 in the picture | `Size` 8, 16, 32, 64; `Colors` 16, 4; `Palette` 1-3 (only for `Colors="4"`); `PaletteGroup`: files with the same group name share one palette of 15 colours |
| `SnesMode7` | PNG up to 1024x1024, 256 different 8x8 tiles | |
| `SnesMusic` | Impulse Tracker `.it`, up to 8 channels, with instruments; about 58 KB with all effects | |
| `SnesMusic` | `.spc` file, see below | |
| `SnesFont` | PNG with 128x48 pixels: 16x6 characters of 8x8 in ASCII order from the space on, 3 colours | |
| `SnesSound` | `.wav`, up to 15 short effects | |
| `SnesBinary` | Any file, up to 32 KB | |

Properties: `SnesTitle`, `SnesSramKilobytes`, `SnesRegion` (`NTSC`, `PAL`, `JAPAN`), `SnesRom` (default `bin/<name>.sfc`), `SnesEmulator`.

### Hearts, bars and frames

`Text` and `TextTiles` draw on the same grid of 32x28 cells with 8x8 pixels:

```csharp
static TextTiles icons;

icons.Load(Assets.Hud);                                 // in Start, after Screen.Start
for (byte i = 0; i < 3; i++)
    icons.Draw(2 + i, 1, i < lives ? FullHeart : EmptyHeart);
icons.Draw(10, 1, LargeHeart, width: 2, height: 2);     // 16x16 pixels
icons.DrawFrame(2, 15, 28, 10, Frame);                  // around a message
Text.Draw(2, 1, "   ");                                 // spaces erase tiles
```

Tiles are numbered line by line from the top left of the picture. They stay on the screen, so draw them only after a change. Their colours replace the text styles 1 to 3; `Palette="2"` leaves style 1 to the text.

| To show | use |
|---|---|
| Hearts, bars, icons, windows at a fixed place | `TextTiles`. Tiles with `Size="8" Colors="4"` |
| Things that move freely | `SpriteTiles`. Tiles of any size with 16 colours |
| The level | `Tilemap`. Tiles with `Size="16"`; `SetTile` changes a tile |
| A whole picture | `Backgrounds.Load` with a `SnesBackground` item |

The first three use `SnesTiles`. A sprite has no picture of its own: it shows one of the tiles, and `hero.Draw(x, y, frame)` chooses which. `Colors` is there because the console has fewer colours on the text layer. If an asset does not fit, the editor says what to change.

### Music from .spc files

An `.spc` file is a copy of the sound processor's memory while a song plays: player program, instruments and notes. Most collections of SNES music use this format. `Audio.PlayMusic(Assets.MySong)` plays it like a module, with these differences:

- It replaces the sound driver, so `Audio.Play`, `SetVolume` and `Pause` do nothing until an `.it` module plays again. Use modules for songs that play together with sound effects.
- Loading takes about a second. Do it while a scene starts.
- A song needs about 40 KB. Songs from the same game share their player and instruments.
- The song needs 265 free bytes of sound memory. Warning `SNES104` means that its player has an unknown main loop: the song plays, but the game cannot change to another one afterwards.

To hear a whole folder: `dotnet run --project Examples/12-SpcMusic -p:MusicFolder=/path/to/spc`

Related files that are something else: `.brr` is a single instrument and `.txt` (MML) the source of a song, both for AddMusicK, which makes the `.spc`. `.pcm` is CD-quality audio for the MSU-1, an add-on chip of some flash cartridges and emulators; the SDK does not use it.

### Helpers for routine work

| | |
|---|---|
| `Video.Width`, `Video.Height` | The screen in pixels, 256x224: `x.Limit(0, Video.Width - 16)` |
| `Screen.Start(layers, backdrop)` | Mode 1 with text and sprites, ready for pictures |
| `SpriteTiles` | `hero.Load(Assets.Hero)` finds free memory and a palette, `hero.Draw(x, y, frame, flipX)` needs no tile numbers |
| `Game.Cycle(4, 8)`, `Game.Every(60)`, `Game.Restart()` | Simple animations, regular events, the same scene again |
| `Pad.Horizontal()`, `Pad.VerticalPressed()` | The D-pad as -1, 0 or 1 |
| `speed.MoveTowards(0, 2)`, `x.Limit(0, 240)`, `y.Approach(target, 3)`, `volume.Change(-1, 0, 127)`, `menu.Rotate(1, count)` | Extension methods for variables that change step by step |
| `Countdown` | A timer: `Start(180)`, then `if (timer.Tick())` |
| `SaveFile.Read(out save)`, `SaveFile.Write(save)` | Saves with a checksum; recognizes an empty cartridge |
| `Body` | A box with a position in pixels and a speed in 1/16 pixels: `Place`, `Move`, `Overlaps` |
| `VramQueue` | Changes pictures and colours in video memory while the game runs |
| `Text.Center`, `ClearRow`, `SetColors`, `UseStyle` | Text layout and colours |
| `Effects.Landscape(horizon)` | Mode 7 in perspective |

### Levels, collisions, cameras, transitions

The engine has parts, not rules. It does not know what a coin is, how the camera behaves, or how a scene ends: that is code of your game. `Examples/10-Platformer` has one way to do each of these, in a file of its own that you can change.

**The map** scrolls to any position. It can have 512 columns and any number of rows, one byte each, and there can be one on BG1 and another one on BG2.

```csharp
static byte[] cells = new byte[128 * 42];   // tile numbers; fill them from a file, or calculate them
static Tilemap map;

map.Start(Layer.Bg1, Assets.Tiles, cells, columns: 128, rows: 42, palette: 2);
map.Shapes = shapes;                        // for collisions: one TileShape for each tile number
map.Show(0, 0);                             // in Start, while the screen is off

map.ScrollTo(cameraX, cameraY);             // in Update
if (map.TileAt(x, y) == Coin) map.SetTile(x, y, Air);
```

`map.Styles` gives tile numbers a palette of their own, mirrors them or puts them in front of the sprites.

**Collisions** look at the shape of a tile: solid, a platform that is open from below, slopes of 45 degrees, and gentle ones. For other slopes, put your own heights into `map.Heights`.

```csharp
body.SpeedY.MoveTowards(96, 4);             // gravity
map.Move(ref body);                         // stops at walls, floors and ceilings, and walks on slopes
if (body.OnGround) body.SpeedY = 0;         // what a contact means is up to you: stop, bounce, slide, break the block
```

`Move` is a short method made of public ones. To build something else, use them directly:

| | |
|---|---|
| `map.MoveX(ref body, pixels)`, `map.MoveY(ref body, pixels)` | One direction. For lifts, wind, being pushed |
| `body.StepX()`, `body.StepY()` | The whole pixels of the speed in this frame |
| `map.FloorBelow(x, y, distance)` | Looks down for a floor: shadows, enemies that notice an edge |
| `map.IsSolid(x, y)`, `map.ShapeAt(x, y)`, `map.SlopeAt(x, y)` | Single points: bullets, sight |
| `a.Overlaps(b)`, `a.Overlaps(x, y, width, height)` | Bodies with each other, or with the area of a door, a sign, a sword |

All of `TileCollision` are extension methods. Write your own in the same way and they look like a part of the engine.

**A camera** is two numbers that you calculate. `x.Limit(heroX - 140, heroX - 100)` leaves the hero some space, `x.Approach(target, 3)` follows softly, and another `Limit` stops at the end of the level. `Examples/13-Camera` has two complete ones for a large world with several levels, and `Camera.cs` of the platformer one that looks ahead.

**A transition** is a method that takes some frames. `Game.Leave` runs before the next scene loads, and `Game.Enter` when its first frame is ready. They fade until you assign something else; `null` switches at once.

```csharp
Game.Leave = () => {
    for (byte size = 0; size < 16; size++) { Video.Mosaic(size, Layers.Bg1 | Layers.Bg2); Game.Hold(); }
};
```

`Game.Hold()` shows the same picture for another frame. For a circle there is `Effects.Spotlight` with `Window.BlackOutside`, see `Transitions.cs`. If `Game.Run` itself does not fit, write your own loop with `Game.NextFrame()`.

**Animated tiles**, or a hero with more pictures than fit into video memory: `VramQueue.Copy(Assets.Water.Tiles + offset, address, bytes)`. About 2 KB fit into a frame; what does not fit waits for the next one.

### Debugging

Press F5 with "Debug the active project in the emulator". DotRush needs no changes: `debugServer` in `launch.json` sends the editor to a debugger inside the SDK, which `dotnet run -- --debug 4711` starts.

- Breakpoints with conditions, hit counts and log messages; step over, into and out of; pause; the call stack; locals, fields, arrays and structs, also changing them.
- Watches know names, fields, elements, numbers and operators, for example `slimes[i].X > 100`. Methods and properties cannot be evaluated.
- Code of the SDK is skipped. `"justMyCode": false` steps into it, and `"stopAtEntry": true` stops at the first statement.
- Code and fields that the game does not use are not in the ROM, so they have no breakpoints and no values.
- Needs Mesen and the Debug configuration. The ROM itself is as fast as without debugging; `<SnesDebug>false</SnesDebug>` leaves the information out. Mesen shows its script window next to the game.
- While the game stands at a breakpoint, end it from the editor, not by closing the emulator.

How it works: the translator marks each C# statement, `snesc` turns the marks into labels and writes their addresses to `bin/<game>.debug.json`, and a script in Mesen stops the game there. See `Snes.Build/Debugger`.

## What C# means here

There is no .NET on the console: no garbage collector, no heap, 108 KB of RAM for variables, and a 16-bit processor.

- **`int` and `uint` have 16 bits**, `long` and `ulong` have 32. This is the one place where the same code can behave differently than in .NET: `300 * 300` overflows. Constants that do not fit are errors.
- Use static classes, static fields, structs, enums, constants, `ref`/`in`/`out`, `switch` expressions, lambdas without captured variables, and `$"…"` in `Text.Draw`.
- Not available: classes with instances, `List`, LINQ, strings as data, `float`, exceptions, `async`, generics of your own. Use the `Fixed` class instead of fractions.
- Arrays are static fields with a fixed size. `static readonly` arrays with values are stored in the ROM; all others are in RAM.
- Nothing is allocated or freed while the game runs. Every static field has its own place in RAM for the whole game, also in levels that do not use it. To use memory again, overwrite it: `10-Platformer/Enemies.cs` keeps all kinds of enemies in one array and clears it when a level starts.
- Nothing checks array indices on the console. Writing behind the end changes another variable.
- Pass structs with `ref` or `in`, and work on array elements with `ref var enemy = ref enemies[i];`. It is faster, too.
- Multiplication is slow and division is very slow. Prefer shifts and tables. `byte` is not faster than `ushort`.
- Video memory can only be written while the screen is off or during the vertical blank. `Game.Run` and its scenes take care of it.

### What ends up in the ROM

Only what the game uses: methods and fields that nothing reaches from `Main`, unused assets and unused parts of the SDK stay out. So does code that can never run, for example behind `const bool Cheats = false;`, with everything that only this code needs.

Small properties cost nothing in Release builds: `body.CenterX` is written in place of the call if the property is one short expression (`=>`) without method calls. Methods are always called, and so are all properties in Debug builds, where you can step into them. So measure the speed of a game with `dotnet run -c Release`.

`dotnet build -c Release` also leaves out `#if DEBUG` code, local variables that are never read, and the file for the debugger. Otherwise both configurations make the same code: short methods are not inlined, and a field that only gets values stays (the compiler warns about private ones, CS0414). Both write `bin/<name>.sfc`, so the last build wins.

### Memory

Every build prints what the game needs:

```
Platformer net10.0 succeeded (4.5s) → Examples/10-Platformer/bin/Platformer.sfc
    ROM   75.0 (256) of 4096 KB
    RAM   2.9 of 44 KB fast, 0 of 64 KB large
```

- **ROM** is what the game uses, in parentheses the size of the cartridge and the file, and the largest possible cartridge. The build chooses the size: 256 KB, 512 KB, 1 MB, 2 MB or 4 MB.
- **RAM** is exact, because all variables have a fixed place: those of your game and of the engine. The console has 128 KB. The stack and PVSnesLib take 20 KB of it, and the rest has two areas.

| Area | Size | |
|---|---|---|
| `RamArea.Fast` | 24 KB + 20 KB | All variables, as long as they fit |
| `RamArea.Large` | 64 KB | Arrays with initial values, and what you put there |

If the fast area is full, the build moves the largest variables to the large one. To decide yourself, use an attribute:

```csharp
[Ram(RamArea.Large)] static byte[] map = new byte[0x4000];
[Ram(RamArea.Fast)] static Enemy[] enemies = new Enemy[16];   // never moves
```

Large arrays lose nothing in the large area: `map[i]` takes the same time in both. Only single variables, and elements with a constant index such as `map[3]`, are slightly slower there. One array can have up to 32 KB, and up to 24 KB in the fast area. `static readonly` arrays with values need no RAM, they stay in the ROM.

Video memory is not in the list, because the running game decides what it loads. `dotnet build -tl:off` shows how much each picture takes; each layer and all sprites together have 16 KB, see below.

The translated C is in `obj/Debug/net10.0/snes/game.c`. The emulator's debugger (Debug menu) shows your method and field names.

### Video memory of the engine

| Word address | |
|---|---|
| `0x0000` | Sprites, 16 KB |
| `0x2000` | BG1 tiles, 16 KB |
| `0x4000` | BG2 tiles, 16 KB |
| `0x6000` / `0x6800` | Font / text map (BG3) |
| `0x7000` / `0x7800` | BG1 map / BG2 map |

Palette 0 belongs to the text, so pictures start at palette 1. `Backgrounds.LoadAt` and `Sprites.Setup` accept other addresses.

### Calling C or assembler

Add `<SnesNative Include="fast.c" />` (or `.asm`) to the project and declare the function:

```csharp
[Native("my_function")] static extern ushort MyFunction(ushort value);
[Native("(REG_HVBJOY & 1)")] static extern bool PadsBusy();   // or an expression, with {0}, {1} for arguments
```

All of [PVSnesLib](https://github.com/alekmaul/pvsneslib) can be reached this way.

## Folders

| | |
|---|---|
| `Snes.Runtime` | `Snes.dll`: the hardware API that the editor sees |
| `Snes.Engine` | The engine, in the same C# as the games: sprites, text, maps, collisions, effects, audio, and a main loop |
| `Snes.Roslyn` | Source generator (C# to C, `Assets` class) and analyzer |
| `Snes.Build` | `snesc`: converts assets, builds ROMs, starts the emulator |
| `Snes.Sdk` | Packs all of this and the toolchain into the NuGet package |
| `Snes.Templates` | The template for `dotnet new snes` |
| `Snes.Tests` | Tests the finished package: the same code on .NET and on the emulated console, all examples, new projects with and without the template |
| `Snes.Art` | Draws the pictures and fonts, and composes the music |
| `Examples` | Use the package like any other project |
| `artifacts` | Built: `packages` is the local NuGet source, `bin` has the assemblies |
| `tools` | Downloaded by `setup.sh`: PVSnesLib and the emulator |

After a change in a `Snes.*` project, `dotnet build Snes.slnx -c Release` writes the package again and removes the old one from NuGet's cache. Reload the editor window to use a new analyzer. For games outside this folder, also run `dotnet build-server shutdown`: background processes of MSBuild remember the old package. `dotnet test Snes.Tests -c Release` runs the tests.

## Emulator

`dotnet run` uses `SnesEmulator` from the project, then the `SNES_EMULATOR` variable, then `tools/mesen` in a folder above the game, then Mesen or ares in `/Applications`. The emulator is not in the package: it is large and needs a place for its settings and saves.

For tests, a game can run without a window:

```sh
dotnet run -- --shot picture.png --frames 300 --input "100-160:right+b" --read Program_score:2
```

## Licences

This project is under the [MIT licence](LICENSE). The `Snes.Sdk` package also contains works of others, among them programs under the GPL and LGPL: see [ATTRIBUTION.md](ATTRIBUTION.md). The MIT-licensed PVSnesLib library becomes part of every ROM.

All pictures, fonts, music and sounds were made for this project: `Snes.Art` draws and composes them. That includes the built-in font, which becomes part of the ROMs.
