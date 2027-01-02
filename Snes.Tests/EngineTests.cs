using NUnit.Framework;

namespace Snes.Tests;

/// <summary>Levels, collisions and scenes, on the emulated console.</summary>
public class EngineTests {
    private static void WithTiles(string program, Action<string> test) => PackageTests.InNewProject(program, [], game => {
        var project = Path.Combine(game, "MyGame.csproj");
        var picture = Path.Combine(Cli.Root, "Examples/assets/tiles.png");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"""<ItemGroup><SnesTiles Include="{picture}" /></ItemGroup></Project>"""));
        Cli.Dotnet(game, "build", "-warnaserror");
        test(game);
    });

    // Column 3 goes up, 7 down, 10-11 gently up, 13-14 gently down. A wall at 20, a platform at 16-18, a ceiling above it.
    private const string Hills = """
        static class World {
            public static byte[] Cells = new byte[32 * 16];
            public static Tilemap Map;
            static readonly TileShape[] shapes = {
                TileShape.Empty, TileShape.Solid, TileShape.Top, TileShape.SlopeUp, TileShape.SlopeDown,
                TileShape.GentleUp1, TileShape.GentleUp2, TileShape.GentleDown1, TileShape.GentleDown2, TileShape.Custom,
            };
            static readonly byte[] line = { 0, 0, 0, 3, 1, 1, 1, 4, 0, 0, 5, 6, 1, 7, 8, 0, 0, 0, 0, 0, 1 };
            public static void Load() {
                Video.ScreenOff();
                Screen.Start(Layers.Bg1);
                for (byte x = 0; x < 32; x++) { Cells[10 * 32 + x] = 1; Cells[11 * 32 + x] = 1; }
                for (byte x = 0; x < 21; x++) Cells[9 * 32 + x] = line[x];
                Cells[8 * 32 + 20] = 1; Cells[7 * 32 + 20] = 1;
                for (byte x = 16; x < 19; x++) { Cells[6 * 32 + x] = 2; Cells[2 * 32 + x] = 1; }
                Map.Start(Layer.Bg1, Assets.Tiles, Cells, 32, 16);
                Map.Shapes = shapes;
            }
        }

        """;

    /// <summary>The ground below the middle of a body, in the map above.</summary>
    private static int Ground(int x) {
        int column = x / 16, at = x % 16;
        return 160 - column switch {
            3 => at + 1, 4 or 5 or 6 => 16, 7 => 16 - at,
            10 => at / 2 + 1, 11 => at / 2 + 9, 12 => 16, 13 => 16 - at / 2, 14 => 8 - at / 2, _ => 0,
        };
    }

    [Test]
    public void WalksOnSlopes() => WithTiles(Hills + """
        static class Program {
            static ushort[] right = new ushort[320], fast = new ushort[320], left = new ushort[320]; // the feet for each position
            static ushort wrong, done, wallX, leftWallX;
            static byte contacts;
            static Body body;
            static void Walk(ushort[] feet, short step) {
                for (ushort i = 0; i < 320; i++) {
                    World.Map.MoveX(ref body, step);
                    World.Map.MoveY(ref body, 1);
                    if (body.HitWall) return;
                    if (!body.OnGround) wrong++;
                    feet[body.CenterX] = (ushort)body.Bottom;
                }
            }
            static void Main() {
                World.Load();
                body.Place(8, 140, 12, 16);
                World.Map.MoveY(ref body, 10);
                Walk(right, 1);
                wallX = (ushort)body.X; contacts = (byte)body.Contacts;
                World.Cells[9 * 32] = 1; World.Cells[8 * 32] = 1;
                Walk(left, -1);
                leftWallX = (ushort)body.X;
                Walk(fast, 3);
                done++;
                while (true) Video.WaitVBlank();
            }
        }
        """, game => {
        var console = Cli.Play(game, 300, "Program_done:2,Program_wrong:2,Program_wallX:2,Program_leftWallX:2,Program_contacts:2,Program_right:640,Program_left:640,Program_fast:640");
        Assert.That(console["Program_done"][0], Is.EqualTo(1));
        Assert.That(console["Program_wrong"][0], Is.Zero, "it stays on the ground all the way");
        Assert.That(console["Program_wallX"][0], Is.EqualTo(20 * 16 - 12));
        Assert.That(console["Program_contacts"][0] & 0xFF, Is.EqualTo(1 | 8), "floor, and a wall on the right");
        Assert.That(console["Program_leftWallX"][0], Is.EqualTo(16));
        foreach (var way in (string[])["right", "left", "fast"]) {
            var feet = console["Program_" + way];
            var visited = Enumerable.Range(0, 320).Where(x => feet[x] != 0).ToArray();
            Assert.That(visited, Has.Length.GreaterThan(way == "fast" ? 90 : 280), way);
            Assert.That(visited.Where(x => feet[x] != Ground(x)).Select(x => $"{x}: {feet[x]} instead of {Ground(x)}"), Is.Empty, way);
        }
    });

    [Test]
    public void CollidesAndProbes() => WithTiles(Hills + """
        static class Program {
            static short[] results = new short[64];
            static byte count;
            static ushort done;
            static Body body;
            static readonly byte[] steep = { 4, 4, 4, 4, 4, 4, 4, 4, 8, 8, 8, 8, 8, 8, 8, 8 };
            static byte[] heights = new byte[7 * 16];
            static void Put(int value) { results[count] = (short)value; count++; }
            static void Main() {
                World.Load();
                ref Tilemap map = ref World.Map;

                // Jumps through the platform from below, hits the ceiling, and lands on the platform.
                body.Place(17 * 16, 144, 12, 16);
                body.SpeedY = -160;
                while (!body.HitCeiling) map.Move(ref body);
                Put(body.Y);
                body.SpeedY = 200; // 12.5 pixels per frame
                while (!body.OnGround) map.Move(ref body);
                Put(body.Bottom); Put((int)body.Contacts);
                // One pixel down is enough to fall through it.
                body.Y++;
                do map.Move(ref body); while (!body.OnGround);
                Put(body.Bottom);

                // Falls on slopes, also fast
                body.Place(3 * 16, 20, 12, 16); // the middle is at column 6 of the slope
                do map.MoveY(ref body, 16); while (!body.OnGround);
                Put(body.Bottom); Put((int)body.Contacts);

                // A wide body stands on an edge. A tall one does not fit below the platform.
                body.Place(7 * 16 - 1, 100, 40, 16);
                do map.MoveY(ref body, 3); while (!body.OnGround);
                Put(body.Bottom);
                body.Place(10 * 16 - 20, 100, 20, 60);
                map.MoveX(ref body, 1); Put(body.X);
                body.Place(19 * 16 - 4, 80, 4, 80);
                map.MoveX(ref body, 16); Put(body.X); Put((int)body.Contacts);

                // Without sticking it flies off a slope.
                body.Place(7 * 16 - 7, 128, 12, 16);
                map.MoveY(ref body, 0); Put((int)body.Contacts);
                map.MoveX(ref body, 8); map.MoveY(ref body, 0, stick: 0); Put((int)body.Contacts); Put(body.Bottom);

                // Probes
                Put(map.FloorBelow(5, 100, 100)); Put(map.FloorBelow(5, 100, 59)); Put(map.FloorBelow(3 * 16 + 7, 100, 100));
                Put(map.FloorBelow(17 * 16, 97, 30)); Put(map.FloorBelow(17 * 16, 96, 0)); Put(map.FloorBelow(5, 170, 5));
                Put(map.IsSolid(5, 159) ? 1 : 0); Put(map.IsSolid(5, 160) ? 1 : 0); Put(map.IsSolid(3 * 16 + 7, 151) ? 1 : 0); Put(map.IsSolid(3 * 16 + 7, 152) ? 1 : 0); Put(map.IsSolid(17 * 16, 97) ? 1 : 0);
                // Outside, the edge continues.
                Put((int)map.ShapeAt(-50, 165)); Put((int)map.ShapeAt(2000, 165)); Put((int)map.ShapeAt(5, -50)); Put((int)map.ShapeAt(5, 2000)); Put(map.TileAt(-1, -1)); Put(map.TileAt(600, 170));

                // A shape of the game's own
                for (byte i = 0; i < 96; i++) heights[i] = TileCollision.DefaultHeights[i];
                for (byte i = 0; i < 16; i++) heights[96 + i] = steep[i];
                map.Heights = heights;
                World.Cells[9 * 32 + 24] = 9;
                Put(map.FloorBelow(24 * 16 + 7, 100, 100)); Put(map.FloorBelow(24 * 16 + 8, 100, 100));
                done++;
                while (true) Video.WaitVBlank();
            }
        }
        """, game => {
        var console = Cli.Play(game, 200, "Program_done:2,Program_results:80");
        Assert.That(console["Program_done"][0], Is.EqualTo(1));
        Assert.That(console["Program_results"].Select(v => (int)(short)v), Is.EqualTo(new[] {
            48, 96, 1, 160, 153, 17, 144, 10 * 16 - 19, 19 * 16 + 12 /* nothing there */, 0, 1, 0, 144,
            160, 32767, 152, 32767, 96, 170, 0, 1, 0, 1, 0,
            1, 1, 0, 0, 0, 1,
            156, 152,
            0, 0, 0, 0, 0, 0, 0, 0,
        }));
    });

    /// <summary>Scrolls in all directions and compares video memory with the map.</summary>
    [Test]
    public void ScrollsInAllDirections() => WithTiles("""
        static class Program {
            static byte[] cells = new byte[64 * 48];
            static Tilemap map;
            static ushort wrong, done, checks;
            static short x, y;
            [Native("(*(vuint16 *)0x2139)")] static extern ushort ReadVram();

            static void Check() {
                Video.ScreenOff();
                for (byte row = 0; row < 15; row++) for (byte column = 0; column < 17; column++) {
                    short cellX = (short)((x >> 4) + column), cellY = (short)((y >> 4) + row);
                    Reg.VMAIN = 0x80;
                    Reg.VMADD = (ushort)(VramLayout.Bg1Map + ((cellY & 31) << 5) + (cellX & 31));
                    ushort entry = ReadVram();
                    byte tile = map.TileAt(cellX << 4, cellY << 4);
                    if (entry != (0x400 | ((tile >> 3) << 5) | ((tile & 7) << 1))) wrong++;
                }
                checks++;
                Video.ScreenOn();
            }

            static void Go(int stepX, int stepY, int frames) {
                for (; frames != 0; frames--) {
                    x += (short)stepX; y += (short)stepY;
                    map.ScrollTo(x, y);
                    if (x >= 0 && y >= 0) map.SetTile(x + 100, y + 100, (byte)Random.Range(0, 32)); // the copies outside of the map do not follow
                    Text.Draw(1, 1, "TEXT"); // its upload takes time as well
                    Game.NextFrame();
                }
                Check();
            }

            static void Main() {
                Video.ScreenOff();
                Video.Defer();
                Screen.Start(Layers.Bg1);
                for (ushort i = 0; i < 64 * 48; i++) cells[i] = (byte)Random.Range(0, 32);
                map.Start(Layer.Bg1, Assets.Tiles, cells, 64, 48);
                x = 40; y = 70;
                map.Show(x, y);
                Check();
                Go(3, 0, 50); Go(0, 5, 50); Go(-2, -3, 40); Go(7, -2, 60); Go(16, 16, 12); Go(-16, 3, 20); Go(5, -16, 10);
                Go(-32, 0, 9); Go(1, 1, 100); Go(-9, -11, 40); // also out of the map
                x = 100; y = 50; Go(0, 0, 30); x = 700; y = 500; Go(0, 0, 30); x = 130; y = 90; Go(0, 0, 30); // far away: needs some frames
                done++;
                while (true) Video.WaitVBlank();
            }
        }
        """, game => {
        var console = Cli.Play(game, 1500, "Program_done:2,Program_checks:2,Program_wrong:2");
        Assert.That(console["Program_done"][0], Is.EqualTo(1));
        Assert.That(console["Program_checks"][0], Is.EqualTo(14));
        Assert.That(console["Program_wrong"][0], Is.Zero);
    });

    [Test]
    public void TransitionsAndUploadsBelongToTheGame() => PackageTests.InNewProject("""
        static class Program {
            static readonly ushort[] colors = { 0x1234, 0x0567 };
            static ushort left, entered, starts, color, refused, accepted;
            static void Main() {
                Game.Leave = () => { for (byte i = 0; i < 10; i++) { left++; Game.Hold(); } };
                Game.Enter = () => { entered++; Video.ScreenOn(); };
                Game.Run(Start, Update);
            }
            static void Start() { Screen.Start(Layers.Bg3); starts++; }
            static void Update() {
                if (Game.Frame == 5 && starts == 1) {
                    for (byte i = 0; i < 20; i++) if (VramQueue.CopyPalette(colors, 40, 4)) accepted++; else refused++;
                }
                if (Game.Frame == 20 && starts < 4) Game.Restart();
                if (starts == 3) { Game.Leave = null; Game.Enter = null; }
                if (Game.Frame == 21) { Video.ScreenOff(); color = Color.Get(41); Video.ScreenOn(); }
            }
        }
        """, [], game => {
        Cli.Dotnet(game, "build", "-warnaserror");
        var console = Cli.Play(game, 400, "Program_left:2,Program_entered:2,Program_starts:2,Program_color:2,Program_accepted:2,Program_refused:2");
        Assert.That(console["Program_starts"][0], Is.EqualTo(4));
        Assert.That(console["Program_left"][0], Is.EqualTo(20), "twice 10 frames, and the last time nothing");
        Assert.That(console["Program_entered"][0], Is.EqualTo(2));
        Assert.That(console["Program_color"][0], Is.EqualTo(0x0567));
        Assert.That(console["Program_accepted"][0], Is.EqualTo(16), "the size of the queue");
        Assert.That(console["Program_refused"][0], Is.EqualTo(4));
    });

    /// <summary>Queues more than fits into one blank. Everything has to arrive, also while text changes.</summary>
    [Test]
    public void UploadsWaitForTheirTurn() => PackageTests.InNewProject("""
        static class Program {
            static byte[] data = new byte[2048], more = new byte[1024];
            static ushort wrong, done, frames;
            [Native("(*(vuint16 *)0x2139)")] static extern ushort ReadVram();
            static void Check(byte[] expected, ushort address, ushort words) {
                for (ushort i = 0; i < words; i++) {
                    Reg.VMAIN = 0x80;
                    Reg.VMADD = (ushort)(address + i);
                    if (ReadVram() != (expected[i << 1] | (expected[(i << 1) + 1] << 8))) wrong++;
                }
            }
            static void Main() {
                Video.ScreenOff();
                Video.Defer();
                Screen.Start(Layers.Bg3);
                Video.ScreenOn();
                for (ushort i = 0; i < 2048; i++) data[i] = (byte)Random.Range(0, 256);
                for (ushort i = 0; i < 1024; i++) more[i] = (byte)Random.Range(0, 256);
                for (byte i = 0; i < 6; i++) VramQueue.Copy(data, (ushort)(0x2000 + (i << 10)), 2048);
                Game.NextFrame();
                for (byte i = 0; i < 32; i++) VramQueue.Write((ushort)(0x1000 + i), (ushort)(i * 257));
                while (VramQueue.Copy(more, 0x1400, 2)) ; // fills the queue
                for (; frames < 20; frames++) Game.NextFrame();
                for (byte i = 0; i < 8; i++) VramQueue.Copy(more, (ushort)(0x4000 + (i << 9)), 1024);
                for (; frames < 40; frames++) { Text.Draw(1, 1, "TEXT"); Game.NextFrame(); }
                Video.ScreenOff();
                for (byte i = 0; i < 6; i++) Check(data, (ushort)(0x2000 + (i << 10)), 1024);
                for (byte i = 0; i < 8; i++) Check(more, (ushort)(0x4000 + (i << 9)), 512);
                for (byte i = 0; i < 32; i++) { Reg.VMADD = (ushort)(0x1000 + i); if (ReadVram() != i * 257) wrong++; }
                done++;
                while (true) Video.WaitVBlank();
            }
        }
        """, [], game => {
        Cli.Dotnet(game, "build", "-warnaserror");
        var console = Cli.Play(game, 500, "Program_done:2,Program_wrong:2");
        Assert.That(console["Program_done"][0], Is.EqualTo(1));
        Assert.That(console["Program_wrong"][0], Is.Zero);
    });
}
