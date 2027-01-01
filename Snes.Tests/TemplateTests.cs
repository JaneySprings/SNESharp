using NUnit.Framework;

namespace Snes.Tests;

/// <summary>"dotnet new install Snes.Templates" and "dotnet new snes", with a template store of its own instead of the user's.</summary>
public class TemplateTests {
    private static void InFolder(Action<string, string[]> test) {
        var folder = Directory.CreateTempSubdirectory("snes template ").FullName; // the space is intended
        try {
            string[] store = ["--debug:custom-hive", Path.Combine(folder, "store")];
            var package = Directory.GetFiles(Path.Combine(Cli.Root, "artifacts/packages"), "Snes.Templates.*.nupkg").Single();
            Cli.Dotnet(folder, ["new", "install", package, .. store]);
            test(folder, store);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void NewGameRuns() => InFolder((folder, store) => {
        // The name is not a valid name in C#. That must not matter.
        Cli.Dotnet(folder, ["new", "snes", "-o", "my-game 2", "--sdk-source", Path.Combine(Cli.Root, "artifacts/packages"), .. store]);
        var game = Path.Combine(folder, "my-game 2");
        var files = Directory.GetFiles(game, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(game, f)).Where(f => !f.StartsWith("obj")).Order(StringComparer.Ordinal);
        Assert.That(files, Is.EqualTo(new[] {
            ".gitignore", ".vscode/extensions.json", ".vscode/launch.json", ".vscode/settings.json", ".vscode/tasks.json",
            "Player.cs", "Program.cs", "README.md", "assets/coin.wav", "assets/hero.png", "assets/items.png", "assets/overworld.it",
            "my-game 2.csproj", "nuget.config",
        }));
        Assert.That(File.Exists(Path.Combine(game, "obj/project.assets.json")), "the packages are restored");

        Cli.Dotnet(game, "build", "-warnaserror");
        Assert.That(File.Exists(Path.Combine(game, "bin/my-game 2.debug.json")), "F5 needs it");
        // Starts the game, then walks to the right until the edge of the screen.
        var console = Cli.Play(game, 500, "Player_Body:4", "60-65:start,200-500:right");
        Assert.That(console["Player_Body"][0], Is.EqualTo(240 << 4));
        Assert.That(console["Player_Body"][1], Is.EqualTo(104 << 4));
    });

    /// <summary>The namespace has the name of the game, but it must not hide a type of the same name.</summary>
    [TestCase("SpaceRace", "SpaceRace")]
    [TestCase("Player", "MyPlayer")]
    public void NamespaceOfTheGame(string name, string expected) => InFolder((folder, store) => {
        Cli.Dotnet(folder, ["new", "snes", "-o", name, "--sdk-source", Path.Combine(Cli.Root, "artifacts/packages"), .. store]);
        Assert.That(File.ReadAllText(Path.Combine(folder, name, "Player.cs")), Does.Contain($"namespace {expected};"));
        Cli.Dotnet(Path.Combine(folder, name), "build", "-warnaserror");
    });

    [Test]
    public void NoNugetConfigWithoutSource() => InFolder((folder, store) => {
        Cli.Dotnet(folder, ["new", "snes", "-o", "MyGame", "--skipRestore", .. store]);
        Assert.That(File.Exists(Path.Combine(folder, "MyGame/MyGame.csproj")));
        Assert.That(File.Exists(Path.Combine(folder, "MyGame/nuget.config")), Is.False);
    });
}
