using System.Globalization;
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
                while (true) { used += (ushort)body.CenterX; Video.WaitVBlank(); }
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
        foreach (var name in (string[])["Dead", "dead", "DebugOnly", "Program_unused", "Unused", "Mode7", "Tilemap", "CenterX" /* written in place of the call */]) Assert.That(release, Does.Not.Contain(name));
        Assert.That(File.ReadAllText(Directory.GetFiles(Path.Combine(game, "obj/Release"), "game.c", SearchOption.AllDirectories).Single()), Does.Not.Contain("unread"));

        // Changing the configuration replaces the ROM, also if it was built before.
        var rom = File.ReadAllBytes(Path.Combine(game, "bin/MyGame.sfc"));
        Assert.That(Names("Debug"), Does.Contain("DebugOnly").And.Contain("CenterX"));
        Assert.That(Names("Release"), Does.Not.Contain("DebugOnly"));
        Assert.That(File.ReadAllBytes(Path.Combine(game, "bin/MyGame.sfc")), Is.EqualTo(rom));
    });

    [Test]
    public void PrintsMemoryUse() => InNewProject("""
        static class Program {
            static byte[] numbers = new byte[1024];
            static ushort i;
            static void Main() { while (true) { numbers[i++ & 1023]++; Video.WaitVBlank(); } }
        }
        """, [], game => {
        double Ram(string output) {
            Assert.That(output, Does.Match(@"MyGame -> .*MyGame\.sfc\s+ROM +[\d.]+ \(256\) of 4096 KB\s+RAM +[\d.]+ of 44 KB fast"));
            return double.Parse(output.Split("RAM ")[1].Trim().Split(' ')[0], CultureInfo.InvariantCulture);
        }
        var before = Ram(Cli.Dotnet(game, "build"));
        Assert.That(Ram(Cli.Dotnet(game, "build")), Is.EqualTo(before), "also if there is nothing to do");
        var file = Path.Combine(game, "Program.cs");
        File.WriteAllText(file, File.ReadAllText(file).Replace("new byte[1024]", "new byte[11264]"));
        Assert.That(Ram(Cli.Dotnet(game, "build")), Is.EqualTo(before + 10).Within(0.01));

        // Too large for the pieces of the fast memory, so it moves.
        File.WriteAllText(file, File.ReadAllText(file).Replace("new byte[11264]", "new byte[30720]"));
        Assert.That(Cli.Dotnet(game, "build"), Does.Match(@"RAM +[\d.]+ of 44 KB fast, 30\.0 of 64 KB large"));
        File.WriteAllText(file, File.ReadAllText(file).Replace("static byte[] numbers", "[Ram(RamArea.Fast)] static byte[] numbers"));
        var (code, output) = Cli.TryDotnet(game, "build");
        Assert.That(code, Is.Not.Zero);
        Assert.That(output, Does.Contain("error SNES100").And.Contain("KB of fast RAM, but it has 44 KB").And.Contain("Program_numbers (30.0 KB)"));
    });

    /// <summary>100 KB of variables. Each has its own values, so that they would notice an overlap.</summary>
    [Test]
    public void UsesTheWholeMemory() => InNewProject("""
        struct Point { public ushort X; public byte Y; }
        static class Program {
            static byte[] first = new byte[20000], second = new byte[18000];
            static byte[] moved = new byte[24500];
            [Ram(RamArea.Large)] static ushort[] words = new ushort[16000];
            [Ram(RamArea.Large)] static ushort counter;
            [Ram(RamArea.Large)] static Point point;
            [Ram(RamArea.Large)] static Point[] points = new Point[20];
            [Ram(RamArea.Fast)] static ushort wrong;
            static byte[] values = { 1, 2, 3 };
            static ushort done;

            static void Main() {
                Screen.Start(Layers.Bg3);
                for (ushort i = 0; i < 20000; i++) if (first[i] != 0) wrong++; else first[i] = (byte)(i * 3);
                for (ushort i = 0; i < 18000; i++) if (second[i] != 0) wrong++; else second[i] = (byte)(i * 5 + 1);
                for (ushort i = 0; i < 24500; i++) if (moved[i] != 0) wrong++; else moved[i] = (byte)(i * 7 + 2);
                for (ushort i = 0; i < 16000; i++) if (words[i] != 0) wrong++; else words[i] = (ushort)(i * 9 + 3);
                if (counter != 0) wrong++;
                counter = 100; counter++; counter += 5; counter--;
                point.X = counter; point.Y--;
                Change(ref points[7], in point);
                moved[3]++; moved[3]--; moved[4] += moved[3]; moved[4] -= moved[3];
                values[1]++;
                for (byte i = 0; i < 5; i++) { Text.Draw(2, 2, $"MEMORY {counter}"); Sprites.HideAll(); Video.WaitVBlank(); }
                for (ushort i = 0; i < 20000; i++) if (first[i] != (byte)(i * 3)) wrong++;
                for (ushort i = 0; i < 18000; i++) if (second[i] != (byte)(i * 5 + 1)) wrong++;
                for (ushort i = 0; i < 24500; i++) if (moved[i] != (byte)(i * 7 + 2)) wrong++;
                for (ushort i = 0; i < 16000; i++) if (words[i] != (ushort)(i * 9 + 3)) wrong++;
                if (counter != 105 || point.X != 105 || point.Y != 255 || points[7].X != 106 || points[7].Y != 255 || points[6].X != 0) wrong++;
                if (values[0] != 1 || values[1] != 3 || values[2] != 3) wrong++;
                done = 0xC0DE;
                while (true) Video.WaitVBlank();
            }

            static void Change(ref Point to, in Point from) { to.X = (ushort)(from.X + 1); to.Y = from.Y; }
        }
        """, [], game => {
        foreach (var configuration in (string[])["Debug", "Release"]) {
            Assert.That(Cli.Dotnet(game, "build", "-c", configuration), Does.Match(@"RAM +37\.\d of 44 KB fast, 55\.\d of 64 KB large"));
            var console = Cli.Play(game, 900, "Program_done:2,Program_wrong:2,Program_counter:2");
            Assert.That(console["Program_done"][0], Is.EqualTo(0xC0DE), configuration);
            Assert.That(console["Program_wrong"][0], Is.Zero, configuration);
            Assert.That(console["Program_counter"][0], Is.EqualTo(105), configuration);
        }
    });

    /// <summary>
    /// The interrupt at the end of a picture also uploads something: changed text. It can come at any moment while a scene
    /// loads, and must not disturb an upload that is being prepared.
    /// </summary>
    [Test]
    public void TextDoesNotDisturbUploads() => InNewProject("""
        static class Program {
            static readonly ushort[] colors = { 0, 0x1111, 0x2222, 0x3333, 0x4444, 0x5555, 0x6666, 0x7777, 1, 2, 3, 4, 5, 6, 7, 8 };
            static ushort wrong, done;
            static void Main() {
                Video.ScreenOff();
                Screen.Start(Layers.Bg3);
                Video.ScreenOff();
                for (ushort i = 0; i < 12000; i++) {
                    if ((i & 7) == 0) Text.Draw(1, 1, "X");
                    Vram.CopyPalette(colors, 16, 32);
                    if (Color.Get(17) != 0x1111 || Color.Get(31) != 8) wrong++;
                }
                done++;
                while (true) Video.WaitVBlank();
            }
        }
        """, [], game => {
        Cli.Dotnet(game, "build");
        var console = Cli.Play(game, 1500, "Program_done:2,Program_wrong:2");
        Assert.That(console["Program_done"][0], Is.EqualTo(1));
        Assert.That(console["Program_wrong"][0], Is.Zero);
    });

    [Test]
    public void DrawsTilesOnTheTextLayer() => InNewProject("""
        static class Program {
            static TextTiles first, second;
            static ushort done;
            static void Main() {
                Video.ScreenOff();
                Screen.Start(Layers.Bg3);
                first.Load(Assets.Hud);
                second.Load(Assets.More);
                first.Draw(0, 0, 2);
                second.Draw(1, 0, 2);
                first.Draw(2, 0, 19, width: 2, height: 2);
                first.Draw(4, 0, 2);
                Text.Draw(4, 0, " ");
                first.DrawFrame(5, 0, 4, 3, 16);
                done++;
                while (true) Video.WaitVBlank();
            }
        }
        """, [], game => {
        var project = Path.Combine(game, "MyGame.csproj");
        var picture = Path.Combine(Cli.Root, "Examples/assets/hud.png");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"""<ItemGroup><SnesTiles Include="{picture}" Size="8" Colors="4" /><SnesTiles Include="{picture}" Name="More" Size="8" Colors="4" /></ItemGroup></Project>"""));
        Cli.Dotnet(game, "build", "-warnaserror");
        var console = Cli.Play(game, 60, "scr_txt_font_map:192,Program_done:2");
        Assert.That(console["Program_done"][0], Is.EqualTo(1));
        var map = console["scr_txt_font_map"];
        int Tile(int column, int row) => map[row * 32 + column] & 0x3FF;
        Assert.That(Tile(0, 0), Is.InRange(96, 255), "behind the font");
        Assert.That(Tile(1, 0), Is.GreaterThan(Tile(0, 0)), "the second set is behind the first one");
        Assert.That(map[0] & 0x1C00, Is.Not.Zero, "not the colours of the text");
        Assert.That(new[] { Tile(2, 0), Tile(3, 0), Tile(2, 1), Tile(3, 1) }, Is.Unique.And.All.GreaterThan(95));
        Assert.That(Tile(4, 0), Is.LessThan(96), "a space erases a tile");
        Assert.That(map[6], Is.EqualTo(map[7]), "the upper edge repeats");
        Assert.That(new[] { map[32 + 6], map[32 + 7] }, Is.All.Zero, "nothing is drawn inside");
        Assert.That(new[] { map[5], map[8], map[64 + 5], map[64 + 8] }, Is.Unique);

        // Too many colours in the picture
        File.WriteAllText(project, File.ReadAllText(project).Replace("Colors=\"4\"", "Colors=\"4\" Palette=\"2\""));
        var (code, output) = Cli.TryDotnet(game, "build");
        Assert.That(code, Is.Not.Zero);
        Assert.That(output, Does.Contain("needs 3 palettes of 3 colours, but only 2 are left from palette 2"));
    });

    /// <summary>All tiles have one type. Loading them for something that needs another format is an error with an explanation.</summary>
    [Test]
    public void ExplainsWrongTiles() => InNewProject("""
        static class Program {
            static SpriteTiles sprites;
            static TextTiles icons;
            static Tilemap map;
            static byte[] cells = new byte[16];
            static void Main() {
                sprites.Load(Assets.Icons);
                icons.Load(Assets.Ship);
                map.Start(Layer.Bg1, Assets.Ship, cells, 16, 1);
                Mine(Assets.Icons);
                sprites.Load(Assets.Ship);
                icons.Load(Assets.Icons);
            }
            static void Mine([TileFormat(colors: 16, size: 32)] in TileSheet tiles) { }
        }
        """, [], game => {
        var project = Path.Combine(game, "MyGame.csproj");
        var assets = Path.Combine(Cli.Root, "Examples/assets");
        var empty = File.ReadAllText(project);
        void Items(string items) => File.WriteAllText(project, empty.Replace("</Project>", $"<ItemGroup>{items}</ItemGroup></Project>"));
        Items($"""<SnesTiles Include="{assets}/ship.png" Size="32" /><SnesTiles Include="{assets}/hud.png" Name="Icons" Size="8" Colors="4" />""");
        var (code, output) = Cli.TryDotnet(game, "build");
        Assert.That(code, Is.Not.Zero);
        Assert.That(output, Does.Contain("'Icons' has tiles of 8x8 pixels with 4 colours, but 'SpriteTiles.Load' needs 16 colours. Change Colors of"));
        Assert.That(output, Does.Contain("'Ship' has tiles of 32x32 pixels with 16 colours, but 'TextTiles.Load' needs 8x8 pixels with 4 colours. Change Colors and Size of"));
        Assert.That(output, Does.Contain("'Ship' has tiles of 32x32 pixels with 16 colours, but 'Tilemap.Start' needs 16x16 pixels with 16 colours. Change Size of"));
        Assert.That(output, Does.Contain("'Icons' has tiles of 8x8 pixels with 4 colours, but 'Program.Mine' needs 32x32 pixels with 16 colours"));
        Assert.That(output, Does.Not.Contain("Program.cs(12,").And.Not.Contain("Program.cs(13,"), "the last two lines of Main are right");

        // Options that do not go together
        File.WriteAllText(Path.Combine(game, "Program.cs"), "using Snes;\nwhile (true) Video.WaitVBlank();");
        foreach (var (options, error) in new[] {
            ("Size=\"16\" Colors=\"4\"", "needs Size=\"8\""), ("Size=\"8\" Palette=\"2\"", "Palette is only for tiles with Colors=\"4\""), ("Size=\"8\" Colors=\"8\"", "Colors must be 16, or 4"),
        }) {
            Items($"""<SnesTiles Include="{assets}/hud.png" {options} />""");
            (code, output) = Cli.TryDotnet(game, "build");
            Assert.That(code, Is.Not.Zero, options);
            Assert.That(output, Does.Contain(error));
        }
    });

    /// <summary>Tiles of one group have one palette, in the ROM and in video memory. Too much for a scene stops a Debug build.</summary>
    [Test]
    public void PaletteGroups() => InNewProject("""
        static class Program {
            static SpriteTiles hero, slime, bat, again;
            static ushort[] result = new ushort[6];
            static ushort done;
            static void Main() {
                Video.ScreenOff();
                Screen.Start(Layers.Sprites);
                slime.Load(Assets.Slime); hero.Load(Assets.Hero); bat.Load(Assets.Bat);
                result[0] = slime.Palette; result[1] = hero.Palette; result[2] = bat.Palette; result[3] = bat.FirstTile;
                result[4] = Color.Get(129); result[5] = Color.Get(133); // the first colours of the slime and of the bat
                done = 1;
                for (byte i = 0; i < 6; i++) again.Load(Assets.Hero); // now all 8 palettes are in use
                bat.Load(Assets.Bat);
                done = 2;
                again.Load(Assets.Hero);
                done = 3;
                while (true) Video.WaitVBlank();
            }
        }
        """, [], game => {
        var project = Path.Combine(game, "MyGame.csproj");
        var assets = Path.Combine(Cli.Root, "Examples/assets");
        var empty = File.ReadAllText(project);
        void Items(string more) => File.WriteAllText(project, empty.Replace("</Project>", $"""
            <ItemGroup><SnesTiles Include="{assets}/hero.png" /><SnesTiles Include="{assets}/slime.png;{assets}/bat.png" PaletteGroup="Enemies" />{more}</ItemGroup></Project>
            """));
        Items("");
        Assert.That(Cli.Dotnet(game, "build"), Does.Contain("palette group Enemies with 8 of 15 colours"));
        var console = Cli.Play(game, 200, "Program_result:12,Program_done:2");
        Assert.That(console["Program_result"], Is.EqualTo(new ushort[] { 0, 1, 0, 64, 0x0CE2, 0x1443 }));
        Assert.That(console["Program_done"][0], Is.EqualTo(2), "stops at the ninth palette");
        Cli.Dotnet(game, "build", "-c", "Release");
        Assert.That(Cli.Play(game, 200, "Program_done:2")["Program_done"][0], Is.EqualTo(3), "no checks in Release builds");

        Items($"""<SnesTiles Include="{assets}/tiles.png" PaletteGroup="Enemies" />""");
        var (code, output) = Cli.TryDotnet(game, "build");
        Assert.That(code, Is.Not.Zero);
        Assert.That(output, Does.Contain("tiles.png").And.Contain("does not fit into the palette group 'Enemies'"));
        Items($"""<SnesTiles Include="{assets}/hud.png" Size="8" Colors="4" PaletteGroup="Enemies" />""");
        (code, output) = Cli.TryDotnet(game, "build");
        Assert.That(code, Is.Not.Zero);
        Assert.That(output, Does.Contain("PaletteGroup is only for tiles with Colors=\"16\""));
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

    [TestCase("Data.A[0]++; static class Data { [Ram(RamArea.Fast)] public static byte[] A = { 1, 2 }; }", "SNES005")]
    [TestCase("byte x = Data.A[0]; static class Data { [Ram(RamArea.Large)] public static readonly byte[] A = { 1, 2 }; }", "SNES005")]
    [TestCase("struct Point { [Ram(RamArea.Large)] public byte X; }", "SNES001")]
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
