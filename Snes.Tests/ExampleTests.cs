using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;

namespace Snes.Tests;

/// <summary>Every example builds without warnings and keeps running.</summary>
public class ExampleTests {
    private static IEnumerable<string> Examples() => Directory.GetDirectories(Path.Combine(Cli.Root, "Examples")).Where(d => Directory.GetFiles(d, "*.csproj").Length > 0).Select(d => Path.GetFileName(d)).Order();

    [TestCaseSource(nameof(Examples))]
    public void BuildsAndRuns(string name) {
        var folder = Path.Combine(Cli.Root, "Examples", name);
        Cli.Dotnet(folder, "build", "-v", "quiet", "-warnaserror");
        // Editors read additional files as text. For a picture or a sound that fails, and costs one second each before the first completion list appears.
        var items = JsonDocument.Parse(Cli.Dotnet(folder, "msbuild", "-getItem:AdditionalFiles")).RootElement.GetProperty("Items").GetProperty("AdditionalFiles");
        Assert.That(items.EnumerateArray().Select(i => Path.GetFileName(i.GetProperty("Identity").GetString())).ToArray(), Is.EqualTo(new[] { "snes-assets.txt" }));
        Assert.That(Cli.Play(folder, 200, "snes_vblank_count:2")["snes_vblank_count"][0], Is.GreaterThan(50));
        Assert.That(ScrollsWhileDrawing(Directory.GetFiles(Path.Combine(folder, "bin"), "*.sfc").Single()), Is.Zero, "the program scrolls in the middle of a picture, which shows wrong lines");
    }

    /// <summary>Presses Start, walks to the right, and counts how often the program scrolls a layer while lines are drawn.</summary>
    /// <remarks>Looks at calls and not at the registers: HDMA also writes those, and is meant to do it between two lines.</remarks>
    private static int ScrollsWhileDrawing(string rom) {
        var symbol = File.ReadLines(Path.ChangeExtension(rom, ".sym")).FirstOrDefault(l => l.EndsWith(" bgSetScroll"));
        if (symbol == null) return 0; // not in the ROM: the game does not scroll
        var address = Convert.ToInt32(symbol.Split(' ')[0].Replace(":", ""), 16);
        var folder = Directory.CreateTempSubdirectory("snes-tests");
        try {
            var script = Path.Combine(folder.FullName, "scroll.lua");
            var result = Path.Combine(folder.FullName, "result.txt");
            File.WriteAllText(script, $$"""
                local frame, count = 0, 0
                local function scroll()
                  local s = emu.getState()
                  if frame > 300 and not s["ppu.forcedBlank"] and s["ppu.scanline"] >= 1 and s["ppu.scanline"] <= 224 then count = count + 1 end
                end
                emu.addMemoryCallback(scroll, emu.callbackType.exec, {{address}}, {{address}}, emu.cpuType.snes, emu.memType.snesMemory)
                emu.addEventCallback(function()
                  emu.setInput({ start = frame > 120 and frame < 124, right = frame > 300, y = frame > 300 }, 0)
                end, emu.eventType.inputPolled)
                emu.addEventCallback(function()
                  frame = frame + 1
                  if frame < 700 then return end
                  local file = io.open("{{result}}", "w")
                  file:write(count)
                  file:close()
                  emu.stop(0)
                end, emu.eventType.endFrame)
                """);
            var info = new ProcessStartInfo(Path.Combine(Cli.Root, "tools/mesen/Mesen.app/Contents/MacOS/Mesen"), ["--testrunner", "--debug.scriptWindow.allowIoOsAccess=true", "--timeout=60", script, rom]) { RedirectStandardOutput = true };
            info.Environment["DYLD_LIBRARY_PATH"] = Path.Combine(Cli.Root, "tools/mesen/lib");
            using var process = Process.Start(info)!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return int.Parse(File.ReadAllText(result));
        } finally {
            folder.Delete(recursive: true);
        }
    }
}
