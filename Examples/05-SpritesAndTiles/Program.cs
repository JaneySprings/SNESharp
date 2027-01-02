// Sprites and tiles: two ways to show the same pictures.
//
//            Tile                                 Sprite
//   Where    in a cell of a grid                  at any pixel
//   Layer    BG1, BG2 or BG3                      always the sprite layer
//   Drawn    once, then it stays                  again in every frame, or it disappears
//   Good for levels, hearts, frames               heroes, enemies, bullets
//
// D-pad: move the coin. It is a sprite.
// A: put a coin into the grid of BG1.  B: put bricks into the grid of BG2, behind it.  Again: take it away.

using Snes;

namespace SpritesAndTilesDemo;

static class Program {
    // Tile numbers, line by line from the top left of the picture
    const byte Air = 0, Grass = 1, Soil = 2, Brick = 3, Coin = 6; // tiles.png
    const byte EmptyHeart = 0, Heart = 2;                         // hud.png

    const byte Size = 16; // width and height of the tiles and sprites in pixels
    const byte Columns = Video.Width / Size, Rows = Video.Height / Size; // the cells of the screen
    const byte GroundRow = Rows - 2;

    static byte[] frontCells = new byte[Columns * Rows], backCells = new byte[Columns * Rows];
    static Tilemap front, back; // tiles on BG1 and BG2
    static TextTiles icons;     // tiles on BG3, between the text
    static SpriteTiles items, hero;

    static short x = 117, y = 91; // the coin, in pixels

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Sprites, Color.Rgb(9, 14, 22));

        // BG1 and BG2: a map has one tile number for each cell.
        front.Start(Layer.Bg1, Assets.Tiles, frontCells, Columns, Rows);
        back.Start(Layer.Bg2, Assets.Tiles, backCells, Columns, Rows);
        for (int column = 0; column < Columns; column++) {
            frontCells[GroundRow * Columns + column] = Grass;
            frontCells[(GroundRow + 1) * Columns + column] = Soil;
        }
        front.Show(0, 0);
        back.Show(0, 0);

        // BG3: tiles of 8x8 pixels, in the same grid as the text.
        icons.Load(Assets.Hud);
        for (int i = 0; i < 3; i++) icons.Draw(27 + i, 1, i < 2 ? Heart : EmptyHeart);
        Text.Draw(2, 1, "A: COIN ON BG1");
        Text.Draw(2, 2, "B: BRICKS ON BG2");

        // Sprites: the same picture as for the maps, and another one.
        items.Load(Assets.Tiles);
        hero.Load(Assets.Hero);
    }

    static void Update() {
        x += Pad.Horizontal();
        y += Pad.Vertical();
        x.Limit(0, Video.Width - Size);
        y.Limit(2 * Size, (GroundRow - 1) * Size);

        if (Pad.Pressed(Key.A)) Toggle(ref front, Coin);
        if (Pad.Pressed(Key.B)) Toggle(ref back, Brick);

        // The first sprite is in front of the others.
        items.Draw(x, y, Coin);

        // A sprite can show another tile each time, its frame, and can be mirrored.
        hero.Draw(40, (GroundRow - 1) * Size, frame: 1 + Game.Cycle(2, 8));
        hero.Draw(200, (GroundRow - 1) * Size, frame: 1 + Game.Cycle(2, 8), flipX: true);
    }

    // The map finds the cell for a position in pixels. The middle of the coin decides.
    static void Toggle(ref Tilemap map, byte tile) =>
        map.SetTile(x + Size / 2, y + Size / 2, map.TileAt(x + Size / 2, y + Size / 2) == tile ? Air : tile);
}
