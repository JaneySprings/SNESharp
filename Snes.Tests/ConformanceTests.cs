using System.Runtime.Loader;
using NUnit.Framework;

namespace Snes.Tests;

/// <summary>Runs the same C# on .NET and on the emulated console. Both must calculate the same numbers.</summary>
public class ConformanceTests {
    [Test]
    public void SameResultsAsDotNet() {
        var project = Path.Combine(Cli.Root, "Snes.Tests/Games/Conformance");
        Cli.Dotnet(project, "build", "-v", "quiet");

        var context = new AssemblyLoadContext("conformance");
        context.LoadFromAssemblyPath(Path.Combine(project, "bin/Debug/net10.0/Snes.dll"));
        var program = context.LoadFromAssemblyPath(Path.Combine(project, "bin/Debug/net10.0/Conformance.dll")).GetType("Conformance.Program")!;
        program.GetMethod("Run")!.Invoke(null, null);
        var count = (ushort)program.GetField("count")!.GetValue(null)!;
        var expected = ((ushort[])program.GetField("results")!.GetValue(null)!)[..count];

        Assert.That(count, Is.GreaterThan(300));

        // Release leaves out more code. Both write the same ROM file, so they take turns.
        foreach (var configuration in (string[])["Debug", "Release"]) {
            Cli.Dotnet(project, "build", "-v", "quiet", "-c", configuration);
            var console = Cli.Play(project, 240, $"Program_done:2,Program_results:{count * 2}");
            Assert.That(console["Program_done"][0], Is.EqualTo(0xC0DE), $"the program did not finish ({configuration})");
            Assert.That(console["Program_results"], Is.EqualTo(expected), configuration);
        }
    }
}
