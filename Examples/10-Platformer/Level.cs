using Snes;

namespace Platformer;

/// <summary>The tiles of tiles.png, in order. The engine only knows numbers; what they mean is up to the game.</summary>
enum Tile : byte {
    Air, Grass, Soil, Brick, Plank, Spikes, Coin, Pole,
    Flag, Bush, CloudLeft, CloudRight, Stone, Flower, Crate, Sign,
    SlopeUp, SlopeDown, GentleUp1, GentleUp2, GentleDown1, GentleDown2, Question, UsedBlock,
    DoorTop, DoorBottom, Rock, Moss,
}

/// <summary>The world. The levels are drawn with characters in level1.txt and level2.txt.</summary>
static class Level {
    public const byte Count = 2;
    public const short CaveTop = 28 * 16; // a cave is below the hills, in the same map
    const byte Columns = 128, Rows = 42;

    public static byte Number; // from 1 on
    public static Tilemap Map;

    // One byte for each cell, because blocks and coins change. Both levels use the same memory.
    static byte[] cells = new byte[Columns * Rows];

    // One character for each tile, in order. Others place the hero (@), slimes (m), bats (v), lifts (H, V) and doors:
    // D is the upper half, and the lower half is a digit. Doors with the same digit belong together.
    const string Symbols = " #%B=^o|Fb()S*X?/\\,;:.QUD_RM";

    // What a body collides with. Coins, spikes and doors are Empty: Player.TouchTiles decides what they do.
    static readonly TileShape[] shapes = {
        TileShape.Empty, TileShape.Solid, TileShape.Solid, TileShape.Solid, TileShape.Top, TileShape.Empty, TileShape.Empty, TileShape.Empty,
        TileShape.Empty, TileShape.Empty, TileShape.Empty, TileShape.Empty, TileShape.Solid, TileShape.Empty, TileShape.Solid, TileShape.Empty,
        TileShape.SlopeUp, TileShape.SlopeDown, TileShape.GentleUp1, TileShape.GentleUp2, TileShape.GentleDown1, TileShape.GentleDown2, TileShape.Solid, TileShape.Solid,
        TileShape.Empty, TileShape.Empty, TileShape.Solid, TileShape.Solid,
    };

    static byte[] tileOf = new byte[128]; // for each character

    /// <summary>Loads the map and places everything in it. The screen must be off. The camera shows it afterwards.</summary>
    public static void Load() {
        Enemies.Clear();
        Lifts.Clear();
        Doors.Clear();
        switch (Number) {
            case 2: Read(Assets.Level2); break;
            default: Read(Assets.Level1); break;
        }
        Map.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows, palette: 2);
        Map.Shapes = shapes;
    }

    // The format of a level is a decision of the game, too. This one can be edited without a tool.
    static void Read(RomData text) {
        const byte None = 255;
        for (byte i = 0; i < 128; i++) tileOf[i] = None;
        for (byte i = 0; i < (byte)Symbols.Length; i++) tileOf[Symbols[i]] = i;

        ushort source = 0;
        for (byte row = 0; row < Rows; row++) {
            ushort cell = (ushort)(row << 7); // 128 columns
            for (byte column = 0; text[source] >= ' '; column++) {
                char symbol = (char)text[source++];
                byte tile = tileOf[symbol];
                if (tile == None) tile = (byte)Spawn(symbol, (short)(column << 4), (short)(row << 4));
                cells[cell++] = tile;
            }
            source++; // the end of the line
        }
    }

    // Everything that is not a tile. Returns the tile that is behind it.
    static Tile Spawn(char symbol, short x, short y) {
        switch (symbol) {
            case '@': Player.Place(x, y); break;
            case 'm': Enemies.Add(EnemyKind.Slime, x, y); break;
            case 'v': Enemies.Add(EnemyKind.Bat, x, y); break;
            case 'H': Lifts.Add(x, y, vertical: false); break;
            case 'V': Lifts.Add(x, y, vertical: true); break;
            default: Doors.Add((byte)(symbol - '0'), x, y); return Tile.DoorBottom;
        }
        return Tile.Air;
    }
}
