# Project file

The project file is the `.csproj` file of your game. It has two parts:

- **Settings** of the game, such as its title.
- **Assets**: the pictures, music and sounds of the game.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <SnesTitle>MY GAME</SnesTitle>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Snes.Sdk" Version="1.0.0" />
  </ItemGroup>

  <ItemGroup>
    <SnesTiles Include="assets/hero.png" Size="16" />
    <SnesBackground Include="assets/sky.png" />
    <SnesMusic Include="assets/song.it" />
  </ItemGroup>
</Project>
```

## Settings

All of them are optional. They go into `<PropertyGroup>`.

| Setting | What it does | Values | If you leave it out |
|---|---|---|---|
| `SnesTitle` | The name inside the ROM. Emulators can show it | Up to 21 letters, digits and signs. It is saved in capital letters | Name of the project |
| `SnesSramKilobytes` | Memory for saved games. It keeps its data when the console is off | `0`, `2`, `4`, `8`, `16`, `32` | `0`: the game cannot save |
| `SnesRegion` | The consoles the game is made for | `NTSC` (America), `JAPAN`, `PAL` (Europe) | `NTSC` |
| `SnesRom` | Where to write the ROM | A file path | `bin/<project>.sfc` |
| `SnesEmulator` | The emulator that `dotnet run` starts | Full path of a program or `.app` | It looks for Mesen, then ares |
| `SnesDebug` | Lets you stop the game at breakpoints in the editor | `true`, `false` | `true` in Debug builds |

Good to know:

- **Saving.** `8` is a good choice. [`09-SaveData`](../Examples/09-SaveData/Program.cs) shows how to save and load.
- **PAL.** These consoles show 50 frames each second, not 60. The game runs slower if you do nothing about it. `Video.FramesPerSecond` tells you the number.
- **ROM path.** Start it with the project folder: `$(MSBuildProjectDirectory)/out/game.sfc`.

## Assets

They go into `<ItemGroup>`. Each line adds one file:

| Line | Adds | File |
|---|---|---|
| [`SnesTiles`](tiles.md) | Small pictures of the same size | `.png` |
| [`SnesBackground`](backgrounds.md) | A large picture | `.png` |
| [`SnesMode7`](#snesmode7) | A large picture that can turn and zoom | `.png` |
| [`SnesFont`](#snesfont) | Your own letters | `.png` |
| [`SnesMusic`](#snesmusic) | A song | `.it`, `.spc` |
| [`SnesSound`](#snessound) | A short sound | `.wav` |
| [`SnesBinary`](#snesbinary) | Any other file, for example a level | any |
| [`SnesNative`](#snesnative) | Code in C or assembler | `.c`, `.asm` |

### Names

Each asset gets a name in C#. It is made from the file name:

| File | Name in C# |
|---|---|
| `hero.png` | `Assets.Hero` |
| `dark-forest.png` | `Assets.DarkForest` |
| `level 2.png` | `Assets.Level2` |

Use `Name` to choose another one. You need it if two files have the same name, or if you add one file twice:

```xml
<SnesTiles Include="cave/tiles.png" Name="CaveTiles" />
<SnesTiles Include="town/tiles.png" Name="TownTiles" />
```

Use `*` to add all files of a folder:

```xml
<SnesMusic Include="music/*.it" />
```

Assets that your code does not use do not get into the ROM.

### Rules for all pictures

- Save them as normal PNG files, with 8 bits per colour and without "interlacing".
- A pixel is visible or not. There is nothing between: a pixel that is less than half visible disappears.
- If the PNG has its own colour list (your paint program may call it "indexed"), the **first** colour of the list is the invisible one.
- The console has fewer colours than your computer, so colours can change a little. See [Palettes](palettes.md).

### SnesMode7

One large picture that can turn, zoom, or look like a road to the horizon. No other background can be on the screen with it.

```xml
<SnesMode7 Include="assets/world.png" />
```

| | |
|---|---|
| Size | Up to 1024x1024 pixels. Width and height must be multiples of 8 |
| Colours | Up to 255 |
| Pieces | Up to 256 **different** squares of 8x8 pixels. Repeat them a lot |

The picture uses the colours of the sprites too. [`07-Mode7`](../Examples/07-Mode7/Program.cs) is a complete example.

### SnesFont

Your own letters for all texts.

```xml
<SnesFont Include="assets/letters.png" />
```

| | |
|---|---|
| Size | Exactly 128x48 pixels: 6 rows with 16 letters, each 8x8 pixels |
| Colours | Up to 3 |
| Order | The normal ASCII order. It starts with the space, then `!`, `"`, `#` and so on |

The easiest way is to paint over [`golden-font.png`](../Examples/assets/golden-font.png). See [`11-Fonts`](../Examples/11-Fonts/Program.cs).

### SnesMusic

```xml
<SnesMusic Include="assets/song.it" />
<SnesMusic Include="assets/old-song.spc" />
```

| File | What it is |
|---|---|
| `.it` | A song from a music program such as OpenMPT. Up to 8 channels. **Use this one for games**: it plays together with sounds |
| `.spc` | A copy of a song from a SNES game. While it plays, `SnesSound` effects are silent |

**Limit:** a song and all sounds together can have about 58 KB. More about `.spc` is in the [main README](../README.md#music-from-spc-files).

### SnesSound

```xml
<SnesSound Include="assets/jump.wav" />
```

| | |
|---|---|
| Number | Up to 15 in a game |
| Length | Keep them short: one second needs about 9 KB of the 58 KB |
| Format | Normal `.wav` files with 8 or 16 bits. Stereo files become mono |

[`06-Audio`](../Examples/06-Audio/Program.cs) is a complete example.

### SnesBinary

Any file, without changes. Good for levels from your own editor or from a text file.

```xml
<SnesBinary Include="level1.txt" />
```

**Limit:** one file can have up to 32 KB.

See [`Level.cs`](../Examples/10-Platformer/Level.cs) of the platformer: its levels are text files.

### SnesNative

For special cases: your own code in C or assembler. Most games do not need it. See [Calling C or assembler](../README.md#calling-c-or-assembler).

```xml
<SnesNative Include="fast.c" />
```

## When the build reports an error

| Text | What to do |
|---|---|
| two assets are called 'Hero' | Give one of them another `Name` |
| has 20 colours; tiles can use 15 plus transparency | Use fewer colours in this picture, or make two pictures |
| does not fit into the palette group 'Enemies' | All files of the group together have more than 15 colours. Use the same colours in several files, or make two groups |
| the 8x8 tile at pixel 120,208 has 24 colours | Look at this place in the picture. Use fewer colours there |
| the size 100x50 is not a multiple of 16 pixels | Make the picture a little larger or smaller |
| needs 2 palettes of 16 colours, but only 1 are left | Use a smaller `Palette` number, or fewer colours |
