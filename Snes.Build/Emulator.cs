using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Snes.Build;

/// <summary>"snesc run": plays a ROM in an emulator, or takes a screenshot without a window.</summary>
internal static class Emulator {
    public static int Run(Options options) {
        var rom = Path.GetFullPath(options.Values.FirstOrDefault() ?? throw new BuildError("name a ROM"));
        if (!File.Exists(rom)) throw new BuildError("ROM not found. Build the project first.", rom);
        var emulator = Find(options, rom);
        if (options.Has("debug")) return Debugger.DebugServer.Run(options, rom, emulator);
        if (options.Has("shot")) return Shot(options, rom, emulator);
        using var process = Process.Start(Command(emulator, [rom]))!;
        Console.WriteLine($"  Playing {Path.GetFileName(rom)}. Close the emulator window to return.");
        process.WaitForExit();
        return 0;
    }

    /// <summary>
    /// The SnesEmulator property, the SNES_EMULATOR variable, tools/mesen in a folder above the game (setup.sh puts it
    /// there), or an installed one.
    /// </summary>
    internal static string Find(Options options, string rom) {
        foreach (var choice in (string?[])[options.Get("emulator"), Environment.GetEnvironmentVariable("SNES_EMULATOR")]) {
            if (string.IsNullOrEmpty(choice)) continue;
            return File.Exists(choice) || Directory.Exists(choice) ? Path.GetFullPath(choice) : throw new BuildError("there is no emulator at this place", choice);
        }
        for (var folder = Path.GetDirectoryName(rom); folder != null; folder = Path.GetDirectoryName(folder)) {
            var local = Path.Combine(folder, "tools/mesen/Mesen.app");
            if (Directory.Exists(local)) return local;
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var name in (string[])["Mesen.app", "ares.app"])
            foreach (var folder in (string[])["/Applications", Path.Combine(home, "Applications")])
                if (Directory.Exists(Path.Combine(folder, name))) return Path.Combine(folder, name);
        throw new BuildError("no emulator found. Install Mesen (https://www.mesen.ca) or ares (https://ares-emu.net), or set <SnesEmulator> in the project or the SNES_EMULATOR variable to a program.");
    }

    internal static ProcessStartInfo Command(string emulator, IEnumerable<string> args) {
        var program = emulator;
        if (Directory.Exists(emulator)) { // an .app bundle
            var programs = Path.Combine(emulator, "Contents/MacOS");
            program = Path.Combine(programs, Path.GetFileNameWithoutExtension(emulator));
            if (!File.Exists(program)) throw new BuildError("this is not an application", emulator);
        }
        var info = new ProcessStartInfo(program, args);
        // setup.sh puts SDL2 next to its copy of Mesen.
        var libraries = Path.Combine(Path.GetDirectoryName(emulator)!, "lib");
        if (File.Exists(Path.Combine(libraries, "libSDL2-2.0.0.dylib"))) info.Environment["DYLD_LIBRARY_PATH"] = libraries;
        return info;
    }

    private static int Shot(Options options, string rom, string emulator) {
        if (!Path.GetFileName(emulator).StartsWith("Mesen", StringComparison.OrdinalIgnoreCase)) throw new BuildError("--shot needs the Mesen emulator", emulator);
        var frames = int.Parse(options.Get("frames", "120"), CultureInfo.InvariantCulture);
        var output = Path.GetFullPath(options.Get("shot") is { Length: > 0 } named ? named : Path.ChangeExtension(rom, ".png"));
        var folder = Directory.CreateTempSubdirectory("snesc");
        try {
            var script = Path.Combine(folder.FullName, "shot.lua");
            var picture = Path.Combine(folder.FullName, "shot.png");
            var memory = Path.Combine(folder.FullName, "memory.txt");
            File.WriteAllText(script, Script(options, rom, frames, picture, memory));
            var info = Command(emulator, ["--testrunner", "--debug.scriptWindow.allowIoOsAccess=true", "--timeout=" + (30 + frames / 60), script, rom]);
            info.RedirectStandardOutput = true;
            using var process = Process.Start(info)!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (!File.Exists(picture)) throw new BuildError($"the emulator stopped without a picture (code {process.ExitCode})", rom);
            File.Move(picture, output, overwrite: true);
            Console.WriteLine($"  Screenshot: {output}");
            if (File.Exists(memory)) Console.Write(File.ReadAllText(memory));
            return 0;
        } finally {
            folder.Delete(recursive: true);
        }
    }

    private static string Script(Options options, string rom, int frames, string picture, string memory) {
        var inputs = new StringBuilder();
        foreach (var part in options.Get("input").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            var sides = part.Split(':', 2);
            var range = sides[0].Split('-');
            if (sides.Length != 2 || !int.TryParse(range[0], out var from) || !int.TryParse(range[^1], out var to)) throw new BuildError($"cannot read input '{part}'. Use frames:buttons, e.g. 30-60:right+a");
            inputs.Append($"  {{{from},{to},{{{string.Join(",", sides[1].ToLowerInvariant().Split('+').Select(b => b + "=true"))}}}}},\n");
        }
        var reads = new StringBuilder();
        if (options.Has("read")) {
            var symbols = File.ReadLines(Path.ChangeExtension(rom, ".sym")).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length == 2 && p[0].Length is 6 or 8)
                .GroupBy(p => p[1]).ToDictionary(g => g.Key, g => Convert.ToInt32(g.First()[0], 16));
            foreach (var item in options.Get("read").Split(',')) {
                var (name, size) = (item.Split(':')[0], item.Contains(':') ? int.Parse(item.Split(':')[1]) : 2);
                if (!symbols.TryGetValue(name, out var address)) throw new BuildError($"no variable '{name}' in the ROM. Names look like Class_field; unused ones are removed.");
                reads.Append($"  {{'{name}',{address},{size}}},\n");
            }
        }
        // The emulator stops right after the picture; the exit code is not used.
        return $$"""
            local inputs = {
            {{inputs}}}
            local reads = {
            {{reads}}}
            local frame = 0
            emu.addEventCallback(function()
              local pad = {}
              for _, i in ipairs(inputs) do
                if frame >= i[1] and frame <= i[2] then for k, v in pairs(i[3]) do pad[k] = v end end
              end
              emu.setInput(pad, 0)
            end, emu.eventType.inputPolled)
            emu.addEventCallback(function()
              frame = frame + 1
              if frame < {{frames}} then return end
              local file = io.open("{{picture}}", "wb")
              file:write(emu.takeScreenshot())
              file:close()
              if #reads > 0 then
                file = io.open("{{memory}}", "w")
                for _, r in ipairs(reads) do
                  file:write(r[1], " =")
                  for i = 0, r[3] - 1 do file:write(string.format(" %02X", emu.read(r[2] + i, emu.memType.snesDebug))) end
                  file:write("\n")
                end
                file:close()
              end
              emu.stop(0)
            end, emu.eventType.endFrame)
            """;
    }
}
