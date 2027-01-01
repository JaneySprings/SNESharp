# Snes.Templates

Starts a Super Nintendo game in C#.

```sh
dotnet new install Snes.Templates.1.0.0.nupkg
dotnet new snes -o MyGame
cd MyGame
dotnet run
```

The project contains a small game (title, player, coins, music), a `.gitignore` and the settings for Visual Studio Code:
`Cmd+Shift+B` plays the game and `F5` debugs it.

The game needs the package `Snes.Sdk`. If it is in a folder on your computer and not in one of your NuGet sources, name
the folder. The new project then gets a `nuget.config` that points there:

```sh
dotnet new snes -o MyGame --sdk-source /path/to/SNES-devkit/artifacts/packages
```

Needs the .NET 10 SDK, macOS on Apple silicon, and the emulator Mesen or ares.

Licence: MIT.
