using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;

[assembly: Parallelizable(ParallelScope.All)]
[assembly: LevelOfParallelism(4)]

namespace Snes.Tests;

/// <summary>Runs the dotnet command and looks into the emulated console.</summary>
internal static class Cli {
    public static readonly string Root = FindRoot();

    private static string FindRoot() {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "Snes.slnx"))) folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException("Snes.slnx");
        return folder;
    }

    public static string Dotnet(string folder, params string[] args) {
        var (code, output) = TryDotnet(folder, args);
        Assert.That(code, Is.Zero, $"dotnet {string.Join(' ', args)}\n{output}");
        return output;
    }

    public static (int Code, string Output) TryDotnet(string folder, params string[] args) {
        var info = new ProcessStartInfo("dotnet", args) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        // The test host sets variables that would make the new process use this project's SDK settings.
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(name);
        info.Environment["SNES_EMULATOR"] = Path.Combine(Root, "tools/mesen/Mesen.app");
        info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd() + error.Result;
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    /// <summary>Plays the built game for some frames without a window and returns variables as 16-bit numbers.</summary>
    public static Dictionary<string, ushort[]> Play(string folder, int frames, string read, string input = "") {
        var picture = Path.Combine(TestContext.CurrentContext.WorkDirectory, TestContext.CurrentContext.Test.ID + ".png");
        var output = Dotnet(folder, "run", "--no-build", "--", "--shot", picture, "--frames", frames.ToString(CultureInfo.InvariantCulture), "--read", read, "--input", input);
        TestContext.AddTestAttachment(picture);
        return output.Split('\n').Where(l => l.Contains(" = ")).ToDictionary(l => l.Split(" = ")[0],
            l => l.Split(" = ")[1].Trim().Split(' ').Select(b => byte.Parse(b, NumberStyles.HexNumber)).Chunk(2).Select(b => (ushort)(b[0] | b[1] << 8)).ToArray());
    }
}
