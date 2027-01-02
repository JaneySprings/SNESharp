# Snes.Sdk

Write Super Nintendo games in C#. This package turns a console project into a `.sfc` ROM.

```sh
dotnet new console -o MyGame
cd MyGame
dotnet add package Snes.Sdk
dotnet build     # bin/MyGame.sfc
dotnet run       # plays it in Mesen or ares
```

The package `Snes.Templates` has a template with a small game and the editor settings: `dotnet new snes -o MyGame`.

`Program.cs`:

```csharp
using Snes;

short x = 120;
Game.Run(Start, Update);

void Start() {
    Screen.Start(Layers.Bg3, Color.Rgb(4, 8, 14));
}

void Update() {
    x += Pad.Horizontal();
    Text.Draw(2, 2, $"X = {x,3}");
}
```

Pictures, music and sounds go into the project file and appear in C# as `Assets.Name`:

```xml
<ItemGroup>
  <SnesTiles Include="player.png" Size="16" />
  <SnesBackground Include="sky.png" Colors="16" Palette="1" />
  <SnesMusic Include="song.it" />
  <SnesMusic Include="music/*.spc" />
  <SnesFont Include="letters.png" />
  <SnesTiles Include="hearts.png" Size="8" Colors="4" />
  <SnesSound Include="jump.wav" />
</ItemGroup>
```

`int` has 16 bits on this console, and there is no heap: use static fields, arrays of fixed size and structs. Code that
cannot be compiled is marked as an error while you type.

Class libraries work as well: add this package to the library and reference it from the game with `<ProjectReference>`.

Needs the .NET 10 SDK and macOS on Apple silicon. Contains tools under the GPL and LGPL, see `ATTRIBUTION.md`.

## Debugging in Visual Studio Code

With an extension that provides the `coreclr` debugger type, such as DotRush, and the Mesen emulator. `.vscode/launch.json`:

```json
{ "version": "0.2.0", "configurations": [
  { "name": "Debug the game", "type": "coreclr", "request": "launch", "debugServer": 4711, "preLaunchTask": "Start the debugger" }
] }
```

`.vscode/tasks.json`:

```json
{ "version": "2.0.0", "tasks": [
  { "label": "Start the debugger", "type": "shell", "command": "dotnet run -- --debug 4711", "isBackground": true,
    "problemMatcher": { "base": "$msCompile", "background": { "activeOnStart": true, "beginsPattern": "^\\s*Building", "endsPattern": "Waiting for the editor on port" } } }
] }
```

## Licence

MIT, see `LICENSE`. The toolchain and the sound driver in this package have licences of their own, see `ATTRIBUTION.md`.
