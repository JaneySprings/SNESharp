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
            if (program != null) File.WriteAllText(Path.Combine(game, "Program.cs"), "using Snes;\n" + program);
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
            static Body body;
            static void Main() {
                int unread = 5;
                if (Cheats && Pad.Held(Key.A)) Dead();
        #if DEBUG
                DebugOnly();
        #endif
                while (true) { used += (ushort)body.PixelX; Video.WaitVBlank(); }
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
        foreach (var name in (string[])["Dead", "dead", "DebugOnly", "Program_unused", "Unused", "Mode7", "Tilemap", "PixelX" /* written in place of the call */]) Assert.That(release, Does.Not.Contain(name));
        Assert.That(File.ReadAllText(Directory.GetFiles(Path.Combine(game, "obj/Release"), "game.c", SearchOption.AllDirectories).Single()), Does.Not.Contain("unread"));

        // Changing the configuration replaces the ROM, also if it was built before.
        var rom = File.ReadAllBytes(Path.Combine(game, "bin/MyGame.sfc"));
        Assert.That(Names("Debug"), Does.Contain("DebugOnly").And.Contain("PixelX"));
        Assert.That(Names("Release"), Does.Not.Contain("DebugOnly"));
        Assert.That(File.ReadAllBytes(Path.Combine(game, "bin/MyGame.sfc")), Is.EqualTo(rom));
    });

    /// <summary>A game that uses a library, which uses another one that the game uses as well.</summary>
    [Test]
    public void ClassLibraries() => InNewProject("""
        using Shapes;
        namespace MyGame;
        static class Program {
            static Box box;
            static ushort result;
            static void Main() {
                box.Grow(20);
                result = (ushort)(box.Twice + Tools.Count + Numbers.Tools.One());
                while (true) Video.WaitVBlank();
            }
        }
        """, [], game => {
        var root = Path.GetDirectoryName(game)!;
        foreach (var (name, code) in new[] {
            ("Numbers", "namespace Numbers; public static class Tools { public static int One() => 1; }"),
            ("Shapes", """
                using Snes;
                namespace Shapes;
                public struct Box {
                    public ushort Size;
                    public int Twice => Size * 2;
                    public void Grow(ushort by) { Size += by; Tools.Count += (byte)Numbers.Tools.One(); if (Pad.Held(Key.A)) Size = 0; }
                }
                public static class Tools { public static byte Count = 5; }
                """),
        }) {
            Cli.Dotnet(root, "new", "classlib", "-o", name);
            File.Delete(Path.Combine(root, name, "Class1.cs"));
            File.WriteAllText(Path.Combine(root, name, "Code.cs"), code);
            Cli.Dotnet(Path.Combine(root, name), "add", "package", "Snes.Sdk");
        }
        Cli.Dotnet(Path.Combine(root, "Shapes"), "add", "reference", "../Numbers");
        Cli.Dotnet(game, "add", "reference", "../Shapes", "../Numbers");
        foreach (var configuration in (string[])["Debug", "Release"]) {
            Cli.Dotnet(game, "build", "-warnaserror", "-c", configuration);
            Assert.That(Cli.Play(game, 60, "Program_result:2")["Program_result"][0], Is.EqualTo(40 + 6 + 1), configuration);
        }

        // Mistakes appear in the library itself, also in code that no game uses.
        File.AppendAllText(Path.Combine(root, "Shapes/Code.cs"), "\nstatic class Bad { static void Unused() { float f = 1.5f; } }");
        var (code2, output) = Cli.TryDotnet(Path.Combine(root, "Shapes"), "build");
        Assert.That(code2, Is.Not.Zero);
        Assert.That(output, Does.Contain("error SNES003"));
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
