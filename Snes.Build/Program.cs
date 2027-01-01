using System.Diagnostics;
using System.Runtime.InteropServices;
using Snes.Build;

// snesc: turns a game assembly into a .sfc ROM, and runs ROMs in the emulator.
try {
    return args switch {
        ["rom", .. var rest] => RomBuilder.Run(new Options(rest)),
        ["run", .. var rest] => Emulator.Run(new Options(rest)),
        _ => Help(),
    };
} catch (BuildError e) {
    Console.Error.WriteLine(e.File == null ? $"snesc : error SNES100: {e.Message}" : $"{e.File} : error SNES100: {e.Message}");
    return 1;
}

static int Help() {
    Console.WriteLine("""
        Part of the Snes.Sdk package; normally started by "dotnet build" and "dotnet run".
        After "dotnet run --":
          --shot picture.png           run without a window, save a screenshot and stop
          --frames 120                 when to take it
          --input "30-60:right,90:a"   buttons to hold, by frame range
          --read Program_score:2       also print bytes of a variable
          --debug 4711                 wait for an editor on this port, and debug the game with it
        """);
    return 2;
}

namespace Snes.Build {
    /// <summary>An error with a message meant for the user.</summary>
    internal sealed class BuildError(string message, string? file = null) : Exception(message) {
        public string? File { get; } = file;
    }

    /// <summary>Command line: "--name value" pairs, "--flag" switches and positional values.</summary>
    internal sealed class Options {
        private readonly Dictionary<string, string> named = [];
        public List<string> Values { get; } = [];

        public Options(string[] args) {
            for (var i = 0; i < args.Length; i++) {
                if (!args[i].StartsWith("--")) Values.Add(args[i]);
                else if (i + 1 < args.Length && !args[i + 1].StartsWith("--") && args[i] != "--no-build") named[args[i][2..]] = args[++i];
                else named[args[i][2..]] = "";
            }
        }

        public bool Has(string name) => named.ContainsKey(name);
        public string Get(string name, string fallback = "") => named.GetValueOrDefault(name, fallback);
        public string Need(string name) => named.TryGetValue(name, out var v) ? v : throw new BuildError($"missing option --{name}");
    }

    /// <summary>Places in the package. This program is in its "tools" folder.</summary>
    internal static class Paths {
        private static readonly string Package = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        public static readonly string Native = Path.Combine(Package, "native");
        public static readonly string Include = Path.Combine(Package, "toolchain/include");
        public static readonly string Library = Path.Combine(Package, "toolchain/lib");

        /// <summary>A program of the toolchain for this computer.</summary>
        public static string Program(string name) {
            var platform = (OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsWindows() ? "win" : "linux") + "-" + RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
            var path = Path.Combine(Package, "toolchain", platform, name + (OperatingSystem.IsWindows() ? ".exe" : ""));
            if (!File.Exists(path)) throw new BuildError($"this version of Snes.Sdk has no toolchain for {platform} ('{name}' is missing)");
            // NuGet does not keep the permission to execute files.
            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & UnixFileMode.UserExecute) == 0)
                File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            return path;
        }
    }

    internal static class Tool {
        /// <summary>Runs a program and returns its output. Throws if it fails.</summary>
        public static string Run(string program, string directory, params string[] args) {
            var info = new ProcessStartInfo(program, args) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(info)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd() + error.Result;
            process.WaitForExit();
            if (process.ExitCode != 0) throw new BuildError($"{Path.GetFileName(program)} failed with code {process.ExitCode}: {output.Trim()}");
            return output;
        }
    }
}
