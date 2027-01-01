using NUnit.Framework;

namespace Snes.Tests;

/// <summary>"dotnet new console" and "dotnet add package Snes.Sdk" in an empty folder, far away from this repository.</summary>
public class PackageTests {
    internal static void InNewProject(string? program, string[] template, Action<string> test) {
        var folder = Directory.CreateTempSubdirectory("snes package ").FullName; // the space is intended
        try {
            File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
                <configuration><packageSources><clear /><add key="local" value="{Path.Combine(Cli.Root, "artifacts/packages")}" /></packageSources></configuration>
                """);
            var game = Path.Combine(folder, "MyGame");
            Cli.Dotnet(folder, ["new", "console", "-o", "MyGame", .. template]);
            Cli.Dotnet(game, "add", "package", "Snes.Sdk");
            if (program != null) File.WriteAllText(Path.Combine(game, "Program.cs"), program);
            test(game);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void UnchangedTemplate([Values] bool programMain) => InNewProject(null, programMain ? ["--use-program-main"] : [], game => {
        Cli.Dotnet(game, "build", "-warnaserror");
        Assert.That(File.Exists(Path.Combine(game, "bin/MyGame.sfc")));
        Assert.That(Cli.Play(game, 60, "rt_console_row:2")["rt_console_row"][0] & 0xFF, Is.EqualTo(1));
    });

    [Test]
    public void TopLevelGame() => InNewProject("""
        short x = 100;
        byte[] steps = State.Steps;
        Action later = () => State.Sum += x;
        Game.Run(Start, Update);

        void Start() { Text.Start(); Video.SetMode(BgMode.Mode1, BgModeOptions.Bg3OnTop); Video.Show(Layers.Bg3); }

        void Update() {
            if (x < 110) { x += steps[1]; later(); }
            Text.Draw(2, 2, $"X = {Twice(x)}");
            State.Random = Random.Range(5, 6);
        }

        static int Twice(int value) => value * 2;

        static class State {
            public static readonly byte[] Steps = [1, 2];
            public static short Sum, Random;
        }
        """, [], game => {
        Cli.Dotnet(game, "build");
        var console = Cli.Play(game, 120, "Program_x:2,State_Sum:2,State_Random:2");
        Assert.That(console["Program_x"][0], Is.EqualTo(110));
        Assert.That(console["State_Sum"][0], Is.EqualTo(102 + 104 + 106 + 108 + 110));
        Assert.That(console["State_Random"][0], Is.EqualTo(5));
    });

    [Test]
    public void LeavesOutWhatIsNotUsed() => InNewProject("""
        static class Program {
            const bool Cheats = false;
            static ushort used, unused;
            static byte[] deadArray = new byte[1000];
            static void Main() {
                int unread = 5;
                if (Cheats && Pad.Held(Key.A)) Dead();
        #if DEBUG
                DebugOnly();
        #endif
                while (true) { used++; Video.WaitVBlank(); }
                Dead();
                static void DeadLocal() => deadArray[1] = 1;
            }
            static void Dead() => deadArray[0]++;
            static void DebugOnly() => used++;
            static void Unused() => unused++;
        }
        static class UnusedClass { public static int Value = 3; public static void Run() => Value++; }
        """, [], game => {
        string Names(string configuration) {
            Cli.Dotnet(game, "build", "-c", configuration);
            return File.ReadAllText(Path.Combine(game, "bin/MyGame.sym"));
        }
        var release = Names("Release");
        Assert.That(release, Does.Contain(" Program_Main").And.Contain(" Program_used"));
        foreach (var name in (string[])["Dead", "dead", "DebugOnly", "Program_unused", "Unused", "Mode7", "Tilemap"]) Assert.That(release, Does.Not.Contain(name));
        Assert.That(File.ReadAllText(Directory.GetFiles(Path.Combine(game, "obj/Release"), "game.c", SearchOption.AllDirectories).Single()), Does.Not.Contain("unread"));

        // Changing the configuration replaces the ROM, also if it was built before.
        var rom = File.ReadAllBytes(Path.Combine(game, "bin/MyGame.sfc"));
        Assert.That(Names("Debug"), Does.Contain("DebugOnly"));
        Assert.That(Names("Release"), Does.Not.Contain("DebugOnly"));
        Assert.That(File.ReadAllBytes(Path.Combine(game, "bin/MyGame.sfc")), Is.EqualTo(rom));
    });

    [TestCase("float speed = 1.5f;", "SNES003")]
    [TestCase("int big = 70000;", "SNES004")]
    [TestCase("if (false) { float speed = 1.5f; }", "SNES003")]
    [TestCase("Text.Start(); static void Unused() { float speed = 1.5f; }", "SNES003")]
    [TestCase("Console.ReadLine();", "SNES002")]
    [TestCase("Helper.Run(); static class Helper { public static void Run() { int n = 1; Action a = () => n++; a(); } }", "SNES001")]
    public void ExplainsWhatIsImpossible(string program, string error) => InNewProject(program, [], game => {
        var (code, output) = Cli.TryDotnet(game, "build");
        Assert.That(code, Is.Not.Zero);
        Assert.That(output, Does.Contain($"error {error}"));
    });
}
