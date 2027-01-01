using NUnit.Framework;

namespace Snes.Tests;

/// <summary>Every example builds without warnings and keeps running.</summary>
public class ExampleTests {
    private static IEnumerable<string> Examples() => Directory.GetDirectories(Path.Combine(Cli.Root, "Examples")).Where(d => Directory.GetFiles(d, "*.csproj").Length > 0).Select(d => Path.GetFileName(d)).Order();

    [TestCaseSource(nameof(Examples))]
    public void BuildsAndRuns(string name) {
        var folder = Path.Combine(Cli.Root, "Examples", name);
        Cli.Dotnet(folder, "build", "-v", "quiet", "-warnaserror");
        Assert.That(Cli.Play(folder, 200, "snes_vblank_count:2")["snes_vblank_count"][0], Is.GreaterThan(50));
    }
}
