// Draws everything in Examples/assets, and the built-in font of the SDK. Colours per picture are limited to 15, like on the console.
var folder = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../Examples/assets"));
var native = args.Length > 0 ? folder : Path.GetFullPath(Path.Combine(folder, "../../Snes.Sdk/native"));
Directory.CreateDirectory(folder);
Hero(); Slime(); Bat(); Items(); Ship(); Tiles(); Lift(); Mountains(); Forest(); Sunset(); World(); Layers(); Hud();
Sounds.SaveAll(folder);
Sounds.SaveSongs(folder);
Snapshots.Save(folder);
Letters.Save(folder, native);
Console.WriteLine($"Wrote {Directory.GetFiles(folder).Length} files to {folder}");

string At(string name) => Path.Combine(folder, name);

// 16x16 frames: 0 standing, 1-3 walking, 4 jumping, 5 falling, 6 hurt, 7 cheering
void Hero() {
    var palette = new Dictionary<char, int> { ['k'] = 0x201030, ['p'] = 0x7838C0, ['P'] = 0xA868F0, ['s'] = 0xF8C898, ['S'] = 0xD89868, ['w'] = 0xF8F8F8, ['b'] = 0x3050A0, ['B'] = 0x203068, ['y'] = 0xF8D030 };
    const string head = """
        ................
        .....kkkkkk.....
        ....kPPppppk....
        ...kPPppppppk...
        ...kPpksssssk...
        ...kppsskssks...
        ...kppsskssks...
        ...kppSsssssk...
        """;
    string[] bodies = [
        "....kkppppkk....\n...kPpywwypk....\n...kPpppppsk....\n...kkppppppk....\n....kbbbbbbk....\n....kbbkkbbk....\n....kBBk.kBBk...\n....kkkk.kkkk...",
        "....kkppppkk....\n...kPpywwypk....\n...ksppppppk....\n...kkppppppk....\n....kbbbbbbk....\n...kbbbkkbbbk...\n..kBBk....kBBk..\n..kkk.....kkkk..",
        "....kkppppkk....\n...kPpywwypk....\n...kpspppppk....\n....kppppppk....\n....kbbbbbbk....\n.....kbbbbk.....\n.....kBBBBk.....\n.....kkkkkk.....",
        "....kkppppkk....\n...kPpywwypk....\n...kppppppsk....\n....kppppppk....\n....kbbbbbbk....\n....kbbkkbbkk...\n...kBBk...kBBk..\n...kkk....kkkk..",
        "..k.kkppppkk.k..\n.kskPpywwypksk..\n..kkPpppppkkk...\n....kppppppk....\n....kbbbbbbk....\n...kbbbkkbbbk...\n...kBBk..kBBk...\n...kkk....kkk...",
        "....kkppppkk....\n..kkPpywwypkkk..\n.ksppppppppppsk.\n..kkkppppppkkk..\n....kbbbbbbk....\n....kbbkkbbk....\n...kBBk...kBBk..\n...kkkk...kkkk..",
        "....kkppppkk....\n..kkPpywwypkk...\n.kskPppppppksk..\n....kppppppk....\n...kbbbbbbbbk...\n..kBBk....kBBk..\n..kkk......kkk..\n................",
        ".k..kkppppkk..k.\nkskkPpywwypkkksk\n.kkPPppppppPkkk.\n....kppppppk....\n....kbbbbbbk....\n....kbbkkbbk....\n....kBBk.kBBk...\n....kkkk.kkkk...",
    ];
    var c = new Canvas(128, 16);
    for (var i = 0; i < bodies.Length; i++) { c.Text(i * 16, 0, head, palette); c.Text(i * 16, 8, bodies[i], palette); }
    c.Save(At("hero.png"));
}

// 16x16 frames: 0-1 walking, 2 flat
void Slime() {
    var c = new Canvas(48, 16);
    for (var f = 0; f < 2; f++) {
        double x = f * 16 + 8, h = f == 0 ? 6.5 : 5.2, w = f == 0 ? 7 : 8;
        c.Ellipse(x, 16 - h, w, h, 0x103818); c.Rect(f * 16, 14, 16, 2, -1); c.Rect((int)(x - w) + 1, 14, (int)(w * 2) - 2, 2, 0x103818);
        c.Ellipse(x, 16 - h, w - 1, h - 1, 0x38B048); c.Rect((int)(x - w) + 2, 13, (int)(w * 2) - 4, 2, 0x38B048);
        c.Ellipse(x - 2, 13.5 - h, 2.5, 1.5, 0x98F088);
        foreach (var eye in (int[])[-4, 1]) { c.Rect((int)x + eye, (int)(15 - h), 3, 4, 0xF8F8F8); c.Rect((int)x + eye, (int)(16 - h), 2, 2, 0x103818); }
    }
    c.Rect(33, 12, 14, 4, 0x103818); c.Rect(34, 13, 12, 2, 0x38B048);
    c.Save(At("slime.png"));
}

// 16x16 frames: 0 wings up, 1 wings down, 2 hurt
void Bat() {
    var palette = new Dictionary<char, int> { ['k'] = 0x181028, ['g'] = 0x584878, ['G'] = 0x8870B0, ['r'] = 0xC84060, ['w'] = 0xF8F8F8 };
    string[] frames = [
        "................\n.k............k.\nkrk..k....k..krk\nkrrk.kk..kk.krrk\nkrrrkkgkkgkkrrrk\nkrrrkgGGGGgkrrrk\n.krrkgwkkwgkrrk.\n.krrkgwkkwgkrrk.\n..krkggggggkrk..\n...kkgwggwgkk...\n.....kggggk.....\n......kkkk......\n................\n................\n................\n................",
        "................\n................\n................\n.....k....k.....\n.....kk..kk.....\n.....kgkkgk.....\n...kkgGGGGgkk...\n..krkgwkkwgkrk..\n.krrkgwkkwgkrrk.\nkrrrkggggggkrrrk\nkrrrkgwggwgkrrrk\nkrkrkkggggkkrkrk\nkk.kk.kkkk.kk.kk\nk..............k\n................\n................",
        "................\n................\n......kkkk......\n.....kggggk.....\n...kkgwggwgkk...\n..krkggggggkrk..\n.krrkkgkkgkkrrk.\n.krrkgkggkgkrrk.\nkrrrkkgkkgkkrrrk\nkrrrkgGGGGgkrrrk\nkrrk.kgkkgk.krrk\nkrk..kk..kk..krk\n.k...k....k...k.\n................\n................\n................",
    ];
    var c = new Canvas(48, 16);
    for (var i = 0; i < frames.Length; i++) c.Text(i * 16, 0, frames[i], palette);
    c.Save(At("bat.png"));
}

// 16x16 frames: 0-3 spinning coin, 4 star
void Items() {
    var c = new Canvas(80, 16);
    double[] widths = [6, 4, 1.6, 4];
    for (var f = 0; f < 4; f++) {
        double x = f * 16 + 8, w = widths[f];
        c.Ellipse(x, 8, w + 0.5, 6.5, 0x885000); c.Ellipse(x, 8, Math.Max(w - 0.7, 0.9), 5.4, 0xF8C020);
        if (w > 3) { c.Ellipse(x, 8, w - 2, 3.6, 0xC87810); c.Ellipse(x + 0.5, 8.5, w - 2.4, 3.0, 0xF8E060); }
    }
    for (var y = 0; y < 16; y++) for (var x = 0; x < 16; x++) {
        double a = Math.Atan2(y - 7.5, x - 7.5) + Math.PI / 2, r = Math.Sqrt(Math.Pow(x - 7.5, 2) + Math.Pow(y - 7.5, 2));
        var edge = 5.0 + 2.6 * Math.Cos(5 * a);
        if (r < edge) c[64 + x, y] = r < edge - 1.4 ? 0xF8E060 : 0xC87810;
    }
    c.Save(At("items.png"));
}

// 32x32 frames: a flying saucer with blinking lights
void Ship() {
    var c = new Canvas(128, 32);
    for (var f = 0; f < 4; f++) {
        var x = f * 32 + 16;
        c.Ellipse(x, 12, 8, 8, 0x102040); c.Ellipse(x, 12, 7, 7, 0x58B8F0); c.Ellipse(x - 2, 9, 2.5, 2.5, 0xE0F8F8);
        c.Ellipse(x, 18, 15.5, 7, 0x102040); c.Ellipse(x, 18, 14.5, 6, 0x9098B0); c.Ellipse(x, 16.5, 13, 3.6, 0xD0D8E8);
        c.Ellipse(x, 23, 6, 3, 0x102040); c.Ellipse(x, 22.5, 5, 2.4, 0x606880);
        for (var i = 0; i < 5; i++) c.Rect(x - 11 + i * 5, 18 + (i is 0 or 4 ? 0 : 1), 2, 2, (i + f) % 4 == 0 ? 0xF8F060 : 0xC03030);
    }
    c.Save(At("ship.png"));
}

// Level tiles, 16x16: 0 air, 1 grass, 2 soil, 3 brick, 4 plank, 5 spikes, 6 coin, 7 pole, 8 flag, 9 bush, 10-11 cloud, 12 stone, 13 flower, 14 crate, 15 sign,
// 16 slope up, 17 slope down, 18-19 gentle slope up, 20-21 gentle slope down, 22 question block, 23 used block,
// 24-25 door, 26 rock, 27 rock with moss
void Tiles() {
    var random = new Random(7);
    var c = new Canvas(128, 64);
    (int X, int Y) Cell(int n) => (n % 8 * 16, n / 8 * 16);
    void Soil(int n) {
        var (x, y) = Cell(n);
        c.Rect(x, y, 16, 16, 0xA86038);
        for (var i = 0; i < 9; i++) c.Rect(x + random.Next(14), y + random.Next(15), 2, 1, i % 2 == 0 ? 0x784020 : 0xC88050);
    }
    Soil(1); Soil(2);
    for (var i = 0; i < 16; i++) { var h = 4 + (i * 7 % 5 is 0 or 3 ? 2 : i % 2); c.Rect(16 + i, 0, 1, h, 0x38A038); c.Rect(16 + i, 0, 1, 2, 0x80D850); c.Rect(16 + i, h, 1, 1, 0x186828); }
    var (bx, by) = Cell(3);
    c.Rect(bx, by, 16, 16, 0x784020);
    for (var row = 0; row < 4; row++) for (var i = -1; i < 2; i++) for (var px = 0; px < 7; px++) for (var py = 0; py < 3; py++) {
        var sx = i * 8 + (row % 2) * 4 + px;
        if (sx is >= 0 and < 16) c[bx + sx, by + row * 4 + py] = py == 0 ? 0xF09868 : 0xD06038;
    }
    var (px0, py0) = Cell(4);
    c.Rect(px0, py0, 16, 6, 0x784020); c.Rect(px0, py0 + 1, 16, 2, 0xF0C080); c.Rect(px0, py0 + 3, 16, 1, 0xC88050); c.Rect(px0 + 2, py0 + 6, 2, 3, 0x784020); c.Rect(px0 + 12, py0 + 6, 2, 3, 0x784020);
    var (sx0, sy0) = Cell(5);
    for (var s = 0; s < 4; s++) for (var y = 0; y < 10; y++) for (var x = 0; x <= y * 4 / 10; x++) {
        var sx = s * 4 + 2 - y * 2 / 10 + x;
        if (sx < 16) c[sx0 + sx, sy0 + 6 + y] = x == 0 ? 0xF8F8F8 : 0x9098A8; // not into the next tile
    }
    var (cx, cy) = Cell(6);
    c.Ellipse(cx + 8, cy + 8, 5.5, 6.5, 0x784020); c.Ellipse(cx + 8, cy + 8, 4.5, 5.5, 0xF8D030); c.Rect(cx + 7, cy + 5, 2, 6, 0xC88050);
    foreach (var n in (int[])[7, 8]) { var (x, y) = Cell(n); c.Rect(x + 3, y + (n == 8 ? 2 : 0), 2, 16 - (n == 8 ? 2 : 0), 0xF8F8F8); c.Rect(x + 5, y + (n == 8 ? 2 : 0), 1, 16 - (n == 8 ? 2 : 0), 0x9098A8); }
    var (fx, fy) = Cell(8);
    for (var i = 0; i < 9; i++) c.Rect(fx + 6 + i, fy + 2 + i / 2, 1, 9 - i, 0xE03848);
    c.Ellipse(fx + 4.5, fy + 2.5, 2, 2, 0xF8D030);
    var (ux, uy) = Cell(9);
    c.Ellipse(ux + 5, uy + 12, 5, 5, 0x186828); c.Ellipse(ux + 11, uy + 11, 5, 6, 0x186828); c.Ellipse(ux + 5, uy + 12, 4, 4, 0x38A038); c.Ellipse(ux + 11, uy + 11, 4, 5, 0x38A038); c.Ellipse(ux + 10, uy + 9, 2, 2, 0x80D850);
    c.Rect(ux, uy + 16, 16, 1, -1);
    var (lx, ly) = Cell(10);
    c.Ellipse(lx + 11, ly + 10, 10, 5, 0xF8F8F8); c.Ellipse(lx + 14, ly + 7, 7, 6, 0xF8F8F8); c.Ellipse(lx + 22, ly + 10, 9, 5, 0xF8F8F8); c.Rect(lx + 4, ly + 13, 24, 2, 0xC8E0F0);
    var (tx, ty) = Cell(12);
    c.Rect(tx, ty, 16, 16, 0x9098A8); c.Rect(tx, ty, 16, 1, 0xC8E0F0); c.Rect(tx, ty, 1, 16, 0xC8E0F0); c.Rect(tx, ty + 15, 16, 1, 0x506070); c.Rect(tx + 15, ty, 1, 16, 0x506070); c.Rect(tx + 4, ty + 4, 2, 2, 0x506070); c.Rect(tx + 10, ty + 9, 3, 2, 0x506070);
    var (wx, wy) = Cell(13);
    c.Rect(wx + 7, wy + 8, 2, 8, 0x186828); c.Rect(wx + 4, wy + 11, 3, 2, 0x38A038); c.Ellipse(wx + 8, wy + 6, 4, 4, 0xE03848); c.Ellipse(wx + 8, wy + 6, 1.6, 1.6, 0xF8D030);
    var (rx, ry) = Cell(14);
    c.Rect(rx, ry, 16, 16, 0x784020); c.Rect(rx + 1, ry + 1, 14, 14, 0xF0C080); c.Rect(rx + 3, ry + 3, 10, 10, 0xC88050); for (var i = 0; i < 10; i++) { c.Rect(rx + 3 + i, ry + 3 + i, 1, 1, 0x784020); c.Rect(rx + 12 - i, ry + 3 + i, 1, 1, 0x784020); }
    var (gx, gy) = Cell(15);
    c.Rect(gx + 7, gy + 9, 2, 7, 0x784020); c.Rect(gx + 1, gy + 2, 14, 8, 0x784020); c.Rect(gx + 2, gy + 3, 12, 6, 0xF0C080); c.Rect(gx + 4, gy + 5, 7, 2, 0xC88050);

    // Slopes: soil with grass along the upper edge. The heights are those of TileCollision.DefaultHeights.
    Func<int, int>[] slopes = [x => x + 1, x => 16 - x, x => x / 2 + 1, x => x / 2 + 9, x => 16 - x / 2, x => 8 - x / 2];
    for (var s = 0; s < slopes.Length; s++) {
        Soil(16 + s);
        var (x0, y0) = Cell(16 + s);
        for (var x = 0; x < 16; x++) {
            int top = 16 - slopes[s](x), grass = 5 + x * 7 % 3;
            c.Rect(x0 + x, y0, 1, top, -1);
            for (var y = top; y < Math.Min(16, top + grass); y++) c[x0 + x, y0 + y] = y < top + 2 ? 0x80D850 : y < top + grass - 1 ? 0x38A038 : 0x186828;
        }
    }
    void Block(int n, int light, int middle, int dark) {
        var (x, y) = Cell(n);
        c.Rect(x, y, 16, 16, dark); c.Rect(x + 1, y + 1, 14, 14, light); c.Rect(x + 2, y + 2, 13, 13, middle);
        foreach (var (dx, dy) in ((int, int)[])[(2, 2), (13, 2), (2, 13), (13, 13)]) c[x + dx, y + dy] = dark;
    }
    Block(22, 0xF0C080, 0xF8D030, 0x784020); Block(23, 0xC88050, 0xA86038, 0x784020);
    var (qx, qy) = Cell(22);
    foreach (var (dx, dy, w, h) in ((int, int, int, int)[])[(5, 3, 6, 2), (4, 4, 2, 3), (10, 4, 2, 3), (8, 7, 3, 2), (7, 8, 2, 2), (7, 11, 2, 2)]) c.Rect(qx + dx, qy + dy, w, h, 0x784020);
    var (dx0, dy0) = Cell(24);
    var (dx1, dy1) = Cell(25);
    c.Ellipse(dx0 + 8, dy0 + 9, 8, 8, 0x784020); c.Rect(dx0, dy0 + 9, 16, 7, 0x784020); c.Rect(dx1, dy1, 16, 16, 0x784020);
    c.Ellipse(dx0 + 8, dy0 + 9, 6, 6, 0xC88050); c.Rect(dx0 + 2, dy0 + 9, 12, 7, 0xC88050); c.Rect(dx1 + 2, dy1, 12, 16, 0xC88050);
    foreach (var line in (int[])[5, 10]) { c.Rect(dx0 + line, dy0 + 5, 1, 11, 0xA86038); c.Rect(dx1 + line, dy1, 1, 16, 0xA86038); }
    c.Rect(dx1 + 11, dy1 + 1, 2, 2, 0xF8D030);
    foreach (var n in (int[])[26, 27]) {
        var (x, y) = Cell(n);
        c.Rect(x, y, 16, 16, 0x506070);
        for (var i = 0; i < 7; i++) c.Rect(x + random.Next(13), y + random.Next(14), 3, 1, 0x9098A8);
        if (n == 27) for (var i = 0; i < 16; i++) { var h = 3 + i * 7 % 3; c.Rect(x + i, y, 1, h, 0x186828); c.Rect(x + i, y, 1, 1, 0x38A038); }
    }
    c.Save(At("tiles.png"));
}

// One 16x16 frame: a board of 8 pixels height. Several next to each other make a lift.
void Lift() {
    var c = new Canvas(16, 16);
    c.Rect(0, 0, 16, 8, 0x384060); c.Rect(0, 1, 16, 5, 0x90A8D0); c.Rect(0, 1, 16, 1, 0xE0F0F8); c.Rect(0, 5, 16, 1, 0x6078A8);
    c.Rect(3, 3, 2, 2, 0x384060); c.Rect(11, 3, 2, 2, 0x384060);
    c.Save(At("lift.png"));
}

// Tiles of 8x8 for the text layer, 8 in a row. Each has up to 3 colours.
//   0 empty heart, 1 half heart, 2 heart, 3 coin, 4 key, 5 star, 6-7 ends of the bar
//   8-12 bar with 0, 2, 4, 6, 8 pixels, 13 arrow
//   16-18, 24-26, 32-34 frame, 19-20 and 27-28 large heart, 21-22 and 29-30 large empty heart
void Hud() {
    var palette = new Dictionary<char, int> {
        ['k'] = 0x480818, ['r'] = 0xE03048, ['p'] = 0xF8B0B8, // hearts
        ['b'] = 0x603808, ['g'] = 0xF0B020, ['y'] = 0xF8F0A0, // gold
        ['n'] = 0x182050, ['c'] = 0x6890E0, ['w'] = 0xF8F8F8, // frame
    };
    var c = new Canvas(64, 40);
    string[] small = [
        ".kk.kk..\nk..k..k.\nk.....k.\nk.....k.\n.k...k..\n..k.k...\n...k....\n........",
        ".kk.kk..\nkpr...k.\nkrrr..k.\nkrrr..k.\n.krr.k..\n..krk...\n...k....\n........",
        ".kk.kk..\nkprkrrk.\nkrrrrrk.\nkrrrrrk.\n.krrrk..\n..krk...\n...k....\n........",
        "..bbb...\n.byygb..\nbygbggb.\nbygbggb.\nbygbggb.\n.bgggb..\n..bbb...\n........",
        "..bbb...\n.bygyb..\n.bgbgb..\n.bygyb..\n..bgb...\n..bggb..\n..bgb...\n..bggb..",
        "...b....\n..byb...\nbbbybbb.\nbyyyggb.\n.bygbb..\n.byggb..\nbygbggb.\nbbb.bbb.",
        "......bb\n.....byy\n.....byb\n.....byb\n.....byb\n.....byb\n.....byy\n......bb",
        "bb......\nyyb.....\nbyb.....\nbyb.....\nbyb.....\nbyb.....\nyyb.....\nbb......",
    ];
    for (var i = 0; i < small.Length; i++) c.Text(i * 8, 0, small[i], palette);
    for (var i = 0; i < 5; i++) {
        c.Rect(i * 8, 8, 8, 8, palette['b']); c.Rect(i * 8, 9, 8, 1, palette['y']); c.Rect(i * 8, 14, 8, 1, palette['y']);
        c.Rect(i * 8, 11, i * 2, 2, palette['g']);
    }
    c.Text(40, 8, "nn......\nnwnn....\nnwwwnn..\nnwwwwwn.\nnwwwnn..\nnwnn....\nnn......\n........", palette);
    c.Rect(1, 17, 22, 22, palette['n']); c.Rect(2, 18, 20, 20, palette['c']); c.Rect(3, 19, 18, 18, palette['w']); c.Rect(4, 20, 16, 16, palette['n']); c.Rect(5, 21, 14, 14, -1);
    foreach (var (x, y) in ((int, int)[])[(1, 17), (22, 17), (1, 38), (22, 38)]) c[x, y] = -1;
    const string heart = """
        ................
        ..kkkk...kkkk...
        .krrrrk.krrrrk..
        krpprrrkrrrrrrk.
        krpprrrrrrrrrrk.
        krprrrrrrrrrrrk.
        krrrrrrrrrrrrrk.
        krrrrrrrrrrrrrk.
        .krrrrrrrrrrrk..
        ..krrrrrrrrrk...
        ...krrrrrrrk....
        ....krrrrrk.....
        .....krrrk......
        ......krk.......
        .......k........
        ................
        """;
    c.Text(24, 16, heart, palette);
    c.Text(40, 16, heart.Replace('r', '.').Replace('p', '.'), palette);
    c.Save(At("hud.png"));
}

// Far background, 256x256. The sky is transparent, so that a colour gradient can shine through.
void Mountains() {
    var c = new Canvas(256, 256);
    double Ridge(double x, double a, double b, double d) => a * Math.Sin(x * 2 * Math.PI / 256 + b) + a / 2 * Math.Sin(x * 6 * Math.PI / 256 + d) + a / 5 * Math.Abs(Math.Sin(x * 22 * Math.PI / 256));
    foreach (var (x, y, r) in ((int, int, int)[])[(40, 50, 12), (150, 34, 9), (215, 66, 14)]) {
        c.Ellipse(x, y, r * 2, r * 0.6, 0xE8F4F8); c.Ellipse(x - r * 0.5, y - r * 0.4, r, r * 0.6, 0xE8F4F8); c.Ellipse(x + r * 0.6, y - r * 0.3, r * 0.8, r * 0.5, 0xE8F4F8);
    }
    for (var x = 0; x < 256; x++) {
        int far = (int)(118 - Ridge(x, 26, 1, 2)), middle = (int)(150 - Ridge(x, 16, 4, 0.5)), near = (int)(176 - Ridge(x, 9, 2, 5));
        for (var y = Math.Min(far, Math.Min(middle, near)); y < 256; y++) {
            var color = -1;
            if (y >= far) color = y < far + 7 + x * 5 % 7 && far < 112 ? 0xF8F8F8 : (x + y) % 9 < 2 ? 0x6078B0 : 0x7088C0;
            if (y >= middle) color = y == middle ? 0x70A8A0 : (x * 3 + y) % 13 < 2 ? 0x406880 : 0x507890;
            if (y >= near) color = y <= near + 1 ? 0x68B070 : (x + y * 2) % 11 < 2 ? 0x307050 : 0x388058;
            c[x, y] = color;
        }
    }
    c.Save(At("mountains.png"));
}

// Near background, 512x256: trees on a meadow
void Forest() {
    var random = new Random(3);
    var c = new Canvas(512, 256);
    for (var i = 0; i < 14; i++) {
        int x = 18 + i * 36 + random.Next(-6, 7), height = random.Next(44, 84), ground = 196;
        c.Rect(x - 3, ground - height, 6, height, 0x583820); c.Rect(x - 3, ground - height, 2, height, 0x805030);
        if (i % 3 == 0) {
            for (var level = 0; level < 4; level++) for (var y = 0; y < 22; y++) {
                var half = 5 + level * 3 + y * 2 / 3; var top = ground - height - 34 + level * 15 + y;
                c.Rect(x - half, top, half * 2, 1, y > 18 ? 0x104830 : 0x186040); c.Rect(x - half + 2, top, half / 2, 1, y > 18 ? 0x186040 : 0x288050);
            }
        } else {
            foreach (var (dx, dy, r) in ((int, int, int)[])[(-10, 4, 14), (11, 5, 13), (0, -8, 17)]) c.Ellipse(x + dx, ground - height + dy, r + 1, r, 0x205820);
            foreach (var (dx, dy, r) in ((int, int, int)[])[(-11, 2, 12), (10, 3, 11), (-1, -10, 15)]) c.Ellipse(x + dx, ground - height + dy, r, r - 1, 0x389030);
            foreach (var (dx, dy, r) in ((int, int, int)[])[(-14, -3, 5), (6, -1, 5), (-5, -16, 6)]) c.Ellipse(x + dx, ground - height + dy, r, r - 1, 0x70C048);
        }
    }
    for (var x = 0; x < 512; x++) {
        var top = 194 + (x / 2 % 4 == 0 ? -3 : x % 3 == 0 ? -1 : 0);
        for (var y = top; y < 256; y++) c[x, y] = y < 200 ? 0x58B840 : y < 204 ? 0x409838 : (x % 16 * 7 + y % 16 * 13) % 29 < 3 ? 0x905830 : (x % 16 * 5 + y % 16 * 3) % 37 < 3 ? 0x583820 : 0x704828;
    }
    c.Save(At("forest.png"));
}

// 256 colours, 256x224. Left and right mirror each other, which halves the number of tiles.
void Sunset() {
    var c = new Canvas(256, 224);
    for (var y = 0; y < 224; y++) for (var x = 0; x < 128; x++) {
        double r = Math.Sqrt(Math.Pow(127.5 - x, 2) + Math.Pow(y - 112, 2));
        int color;
        if (y >= 136) {
            double depth = (y - 136) / 88.0, shine = Math.Max(0, 1 - Math.Abs(127.5 - x) / (20 + depth * 60)) * (0.55 + 0.45 * Math.Sin(y * 1.3 + Math.Sin(x * 0.2) * 2));
            color = Mix(0x402060, 0x081028, depth, 0xF8A050, shine);
        } else if (r < 44) color = Mix(0xF8F0A0, 0xF87040, Math.Clamp((y - 68) / 68.0, 0, 1), 0, 0);
        else color = Mix(0x181848, 0xE85848, Math.Pow(y / 136.0, 1.5), 0xF8C060, Math.Max(0, 1 - (r - 44) / 60));
        c[x, y] = c[255 - x, y] = color;
    }
    c.Save(At("sunset.png"));

    // Steps of 16 keep the number of colours below 256.
    static int Mix(int a, int b, double t, int light, double amount) {
        var result = 0;
        for (var shift = 16; shift >= 0; shift -= 8) {
            var v = (a >> shift & 255) * (1 - t) + (b >> shift & 255) * t;
            v += ((light >> shift & 255) - v) * amount;
            result |= (int)Math.Clamp(Math.Round(v / 16) * 16, 0, 248) << shift;
        }
        return result;
    }
}

// Mode 7 world, 1024x1024, built from 16x16 blocks so that it stays below 256 tiles
void World() {
    var c = new Canvas(1024, 1024);
    for (var by = 0; by < 64; by++) for (var bx = 0; bx < 64; bx++) {
        double island = Math.Sin(bx * 2 * Math.PI / 64 * 2 + 1) + Math.Sin(by * 2 * Math.PI / 64 * 2) + Math.Sin((bx + by) * 2 * Math.PI / 64);
        var road = bx % 16 is 7 or 8 || by % 16 is 7 or 8;
        var (a, b) = road ? (0x707078, 0x686870) : island < -1.1 ? (0x2858C8, 0x3068D8) : island < -0.7 ? (0xE8D890, 0xE0C878) : ((bx + by) % 2 == 0 ? (0x48A838, 0x58B848) : (0x389030, 0x48A040));
        for (var y = 0; y < 16; y++) for (var x = 0; x < 16; x++) {
            var color = (x / 4 + y / 4) % 2 == 0 ? a : b;
            if (road && bx % 16 == 7 && by % 16 is not (7 or 8) && x >= 14 && y < 8) color = 0xF8F8F8;
            if (road && by % 16 == 7 && bx % 16 is not (7 or 8) && y >= 14 && x < 8) color = 0xF8F8F8;
            if (!road && island > 1.2 && Math.Pow(x - 7.5, 2) + Math.Pow(y - 7.5, 2) < 38) color = x + y < 13 ? 0x309040 : 0x186028;
            c[bx * 16 + x, by * 16 + y] = color;
        }
    }
    c.Save(At("world.png"));
}

// Three 4-colour pictures for mode 0, back to front
void Layers() {
    var random = new Random(5);
    var c = new Canvas(256, 256);
    for (var i = 0; i < 130; i++) c[random.Next(256), random.Next(256)] = i % 3 == 0 ? 0xF8F8F8 : i % 3 == 1 ? 0x8888C8 : 0x505090;
    c.Save(At("layer-stars.png"));
    c = new Canvas(256, 256);
    for (var i = 0; i < 16; i++) { var h = 30 + i * 37 % 60; c.Rect(i * 16, 200 - h, 15, 56 + h, 0x283058); for (var y = 204 - h; y < 250; y += 8) for (var x = 3; x < 13; x += 5) c.Rect(i * 16 + x, y, 2, 4, (i * 5 + x + y / 8) % 3 == 0 ? 0xF8D868 : 0x485088); }
    c.Save(At("layer-city.png"));
    c = new Canvas(256, 256);
    for (var x = 0; x < 256; x += 32) { c.Rect(x + 14, 176, 4, 80, 0x303030); c.Rect(x + 14, 176, 12, 3, 0x303030); c.Ellipse(x + 25, 181, 3, 3, 0xF8F0A0); }
    c.Rect(0, 206, 256, 50, 0x303030); c.Rect(0, 206, 256, 2, 0x686868);
    c.Save(At("layer-street.png"));
}
