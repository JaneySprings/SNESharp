# SnesGame

A Super Nintendo game in C#, made with `Snes.Sdk`.

```sh
dotnet run                # builds bin/SnesGame.sfc and plays it
dotnet build -c Release   # only builds it, without information for the debugger
```

In Visual Studio Code with the DotRush extension: `Cmd+Shift+B` plays the game, `F5` debugs it (needs the emulator Mesen).

If the emulator is not found, name it in `SnesGame.csproj`: `<SnesEmulator>/path/to/Mesen.app</SnesEmulator>`.

| File | |
|---|---|
| `Program.cs` | The scenes: title and play |
| `Player.cs` | The player |
| `assets` | Pictures, music and sounds. List new files in `SnesGame.csproj` |
