// Sprites: several sheets and palettes, two sizes, animation, mirroring, and many at once.
//
// A SpriteSet is a loaded sheet. Draw shows one of its frames, and must be called again in every frame: sprites that are
// not drawn disappear. The console can show 128 sprites, and 32 on one line; on a crowded line some are missing.

using Snes;

namespace SpritesDemo;

static class Program {
    const byte MaxSlimes = 40;

    struct Slime {
        // 1/16 pixels, so that a slime can be slower than one pixel per frame
        public short X, Y;
        public sbyte SpeedX, SpeedY;
    }

    static SpriteSet hero, creatures, ship;
    static Slime[] slimes = new Slime[MaxSlimes]; // arrays have a fixed size and live in static fields
    static byte slimeCount = 8;
    static short heroX;
    static bool heroLeft;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3 | Layers.Sprites, Color.Rgb(3, 3, 9));

        // Each sheet gets the next free tiles and its own palette of 15 colours.
        hero.Load(Assets.Hero);
        creatures.Load(Assets.Creatures);
        ship.Load(Assets.Ship);

        for (byte i = 0; i < MaxSlimes; i++) {
            slimes[i].X = Fixed.FromPixels(Random.Range(0, 240));
            slimes[i].Y = Fixed.FromPixels(Random.Range(40, 190));
            slimes[i].SpeedX = (sbyte)Random.Range(-16, 16);
            slimes[i].SpeedY = (sbyte)Random.Range(-16, 16);
        }
        Text.Draw(2, 26, "A: more slimes  B: fewer");
    }

    static void Update() {
        if (Pad.Held(Key.A)) slimeCount.Change(1, 0, MaxSlimes);
        if (Pad.Held(Key.B)) slimeCount.Change(-1, 0, MaxSlimes);

        // Sprites drawn first are in front, so the hero comes before the others.
        heroX += (short)(heroLeft ? -1 : 1);
        if (heroX > 230) heroLeft = true;
        if (heroX < 10) heroLeft = false;
        hero.Draw(heroX, 186, 1 + Game.Cycle(2, 8), heroLeft);

        // The frames of this sheet have 32x32 pixels, the larger of the two sizes. Draw takes care of it.
        // An angle is a byte: 256 steps are a full turn, and it wraps around by itself.
        byte angle = (byte)Game.Frame;
        ship.Draw(112 + Fixed.CircleX(70, angle), 92 + Fixed.CircleY(30, (byte)(angle << 1)), Game.Cycle(4, 10));

        // A ring of 12 coins. Frames 4 to 7 show a spinning coin.
        int coin = 4 + Game.Cycle(4, 6);
        for (byte i = 0; i < 12; i++) {
            byte position = (byte)(i * 21 - angle);
            creatures.Draw(120 + Fixed.CircleX(48, position), 100 + Fixed.CircleY(48, position), coin);
        }

        DrawSlimes();
        if (Game.Every(8)) Text.Draw(2, 2, $"SPRITES {slimeCount + 14:D2}");
    }

    static void DrawSlimes() {
        // With many sprites every calculation counts. All slimes show the same frame, so its tile is looked up once,
        // and Sprites.Draw takes it directly.
        ushort tile = creatures.Tile(Game.Cycle(2, 16));
        for (byte i = 0; i < slimeCount; i++) {
            ref Slime s = ref slimes[i]; // works on the array element itself, and is faster than slimes[i] each time
            s.X += s.SpeedX;
            s.Y += s.SpeedY;
            if (s.X < 0 || s.X > 240 * Fixed.One) s.SpeedX = (sbyte)-s.SpeedX;
            if (s.Y < 32 * Fixed.One || s.Y > 200 * Fixed.One) s.SpeedY = (sbyte)-s.SpeedY;
            Sprites.Draw(s.X.ToPixels(), s.Y.ToPixels(), tile, creatures.Palette, s.SpeedX > 0 ? SpriteFlags.FlipX : SpriteFlags.None);
        }
    }
}
