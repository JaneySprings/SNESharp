using Snes;

namespace CameraDemo;

/// <summary>A part of the world that the camera does not leave while the hero is in it. The edges are in pixels.</summary>
struct Level {
    public short Left, Top, Right, Bottom;

    /// <summary>Position and size in screens.</summary>
    public void Set(int x, int y, int width, int height) {
        Left = (short)(x * Video.Width);
        Top = (short)(y * Video.Height);
        Right = (short)(Left + width * Video.Width);
        Bottom = (short)(Top + height * Video.Height);
    }

    public bool Contains(short x, short y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>
/// Three levels in one large map of 16x3 screens. Each digit is a screen, and the rest of the map stays empty.
/// <code>
///   1111111 2
///           2
///           2 33333333
/// </code>
/// </summary>
static class World {
    const byte TileSize = 16;
    const ushort Columns = 16 * Video.Width / TileSize; // 16, 32, 64, 128, 256 or 512 are possible
    const byte Rows = 3 * Video.Height / TileSize;
    const byte Grass = 0, Bush = 9, Stone = 12, Flower = 13; // tiles.png

    public static Level[] Levels = new Level[3];
    public static Tilemap Map;

    // The whole world is in RAM. Video memory only gets what is on the screen: Map.ScrollTo takes care of that.
    static byte[] cells = new byte[Columns * Rows];
    static TileShape[] shapes = new TileShape[32]; // one for each tile of the picture; all are Empty at first

    public static void Load() {
        Levels[0].Set(x: 0, y: 0, width: 7, height: 1);
        Levels[1].Set(x: 7, y: 0, width: 1, height: 3);
        Levels[2].Set(x: 8, y: 2, width: 8, height: 1);
        for (byte i = 0; i < Levels.Length; i++) Build(ref Levels[i]);
        Open(ref Levels[1], row: 6);
        Open(ref Levels[2], row: 34);

        Map.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows);
        shapes[Stone] = TileShape.Solid;
        Map.Shapes = shapes;
    }

    // A wall around the level, and some plants inside
    static void Build(ref Level level) {
        int left = level.Left / TileSize, right = level.Right / TileSize - 1;
        int top = level.Top / TileSize, bottom = level.Bottom / TileSize - 1;
        for (int row = top; row <= bottom; row++) {
            for (int column = left; column <= right; column++) {
                bool wall = row == top || row == bottom || column == left || column == right;
                cells[row * Columns + column] = wall ? Stone : Random.OneIn(12) ? Bush : Random.OneIn(20) ? Flower : Grass;
            }
        }
    }

    // A way through the left wall of a level, and through the wall of the level before it
    static void Open(ref Level level, int row) {
        int column = level.Left / TileSize;
        for (int i = row; i < row + 3; i++) {
            cells[i * Columns + column - 1] = Grass;
            cells[i * Columns + column] = Grass;
        }
    }
}
