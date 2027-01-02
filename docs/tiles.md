# Tiles

A tile is a small square picture. You put many of them into one PNG file, side by side, and add it with `SnesTiles`:

```xml
<SnesTiles Include="assets/tiles.png" Size="16" />
```

**Each tile has a number.** Count from the top left, line by line. The first one is 0:

![A picture with 32 tiles and their numbers](images/tile-numbers.svg)

In this picture the coin is tile 6. Give the numbers names in your code:

```csharp
const byte Brick = 3, Coin = 6;
```

## Three ways to use tiles

The same kind of file is used for different things:

| You want | Use | How it works |
|---|---|---|
| A hero, an enemy, a bullet | [Sprite](#sprites): `SpriteTiles` | Can be anywhere. You draw it in every frame |
| A level | [Map](#maps): `Tilemap` | Tiles lie in a grid. You draw them once, and they stay |
| Hearts, icons, a frame around a text | [Text layer](#tiles-between-the-text): `TextTiles` | Small tiles between the letters. You draw them once, and they stay |

A large picture, such as a sky, is not made of tiles by you. Use [`SnesBackground`](backgrounds.md) for it.

## Options

| Option | What it does | Values | If you leave it out |
|---|---|---|---|
| `Include` | The PNG file | | |
| `Size` | Width and height of one tile in pixels | `8`, `16`, `32`, `64` | `16` |
| `Colors` | Colours for the tiles. `4` is only for the text layer | `16`, `4` | `16` |
| `Palette` | Which text colours the tiles replace. Only with `Colors="4"` | `1`, `2`, `3` | `1` |
| `PaletteGroup` | Files with the same group name share one palette, see [Many enemies](#many-enemies). Only with `Colors="16"` | Any name | The file has its own palette |
| `Name` | The name in C# | | Made from the file name |

Which values do you need?

| For | `Size` | `Colors` |
|---|---|---|
| Sprites | `16` or `32` | `16` |
| Maps | `16` | `16` |
| Text layer | `8` | `4` |

You do not have to remember this. If a picture does not fit, the editor shows an error and tells you what to change.

One colour is always the invisible one. So `16` means 15 colours that you can see, and `4` means 3.

## Sprites

```xml
<SnesTiles Include="assets/hero.png" Size="16" />
```

```csharp
using Snes;

static class Program {
    static SpriteTiles hero;
    static short x = 120, y = 100;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Sprites);
        hero.Load(Assets.Hero);
    }

    static void Update() {
        x += Pad.Horizontal();
        y += Pad.Vertical();
        hero.Draw(x, y, frame: 1);
    }
}
```

- `Load` copies the tiles into video memory. Call it in `Start`.
- `Draw` shows one tile. Call it in every frame. If you stop, the sprite disappears.
- `frame` is the number of the tile. Change it, and the hero moves its legs:

```csharp
hero.Draw(x, y, frame: 1 + Game.Cycle(2, 8));      // tiles 1 and 2, each for 8 frames
hero.Draw(x, y, frame: 1, flipX: true);            // looks to the other side
```

**What is in front?** If two sprites are at the same place, the one you draw first is in front. `priority` decides between sprites and backgrounds, see [Backgrounds](backgrounds.md#in-front-or-behind).

**Limits**

- 128 sprites on the screen. About 16 of them (with 16x16 pixels) can be side by side; if there are more, some disappear.
- 8 palettes in one scene. Each PNG file takes one, but files can share a palette, see [Many enemies](#many-enemies).
- All sprite pictures of a scene share 16 KB. That is space for 128 tiles of 16x16, or 32 tiles of 32x32.
- Two sizes at the same time. `Screen.Start` chooses 16 and 32. For other sizes, add a line before the first `Load`:

```csharp
Sprites.Setup(SpriteSizes.Small8Large16);
```

### Many enemies

There are only 8 sprite palettes, and each `Load` takes one. So a hero and 9 enemies in 10 files do not work, unless the enemies share a palette. `PaletteGroup` does that. Give all of them the same group name:

```xml
<SnesTiles Include="assets/slime.png" PaletteGroup="Enemies" />
<SnesTiles Include="assets/bat.png" PaletteGroup="Enemies" />
```

Nothing changes in the code:

```csharp
slime.Load(Assets.Slime);   // takes a palette
bat.Load(Assets.Bat);       // the same group: uses the same palette
```

- All files of a group together can have 15 colours. If there are more, the build shows an error.
- If you need more colours, make two groups. Put enemies with similar colours together.
- Load only the enemies that the level needs. Then there is enough video memory for all of them.
- If you change the palette while the game runs, all enemies of the group change.

The slime and the bat of [`10-Platformer`](../Examples/10-Platformer/Enemies.cs) share a palette in this way.

## Maps

A map is a grid. Each cell holds the number of a tile.

```xml
<SnesTiles Include="assets/tiles.png" Size="16" />
```

```csharp
using Snes;

static class Program {
    const byte Brick = 3, Coin = 6;
    const byte Columns = 16, Rows = 14;             // as large as the screen

    static byte[] cells = new byte[Columns * Rows]; // all cells start with tile 0
    static Tilemap level;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg1);
        level.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows);

        for (int column = 0; column < Columns; column++)
            cells[12 * Columns + column] = Brick;   // a floor in row 12
        cells[8 * Columns + 5] = Coin;              // row 8, column 5

        level.Show(0, 0);
    }

    static void Update() {
        // Press A to take the coin away.
        if (Pad.Pressed(Key.A)) level.SetTile(5 * 16, 8 * 16, 0);
    }
}
```

- Leave tile 0 empty in your picture. Then an empty cell shows nothing.
- Fill `cells` first, then call `Show`.
- Later, change tiles with `SetTile`. It takes a position in **pixels**, not a cell.
- The map can be much larger than the screen. Then move it with `level.ScrollTo(x, y)`, see [Large levels](levels.md).

**Limits**

- The picture can have 128 tiles.
- A map can have 16, 32, 64, 128, 256 or 512 columns, and any number of rows.
- There can be two maps: one on BG1, and one behind it on BG2.

## Tiles between the text

Hearts, coins and frames that stay at one place.

```xml
<SnesTiles Include="assets/hud.png" Size="8" Colors="4" />
```

```csharp
using Snes;

static class Program {
    const byte EmptyHeart = 0, Heart = 2;
    static TextTiles icons;
    static byte lives = 2;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3);
        icons.Load(Assets.Hud);
        Text.Draw(2, 1, "LIVES");
        ShowLives();
    }

    static void Update() {
        if (Pad.Pressed(Key.A) && lives > 0) {
            lives--;
            ShowLives();    // only after a change
        }
    }

    static void ShowLives() {
        for (int i = 0; i < 3; i++)
            icons.Draw(8 + i, 1, i < lives ? Heart : EmptyHeart);
    }
}
```

- The position is a cell, like for `Text.Draw`: 32 columns and 28 rows.
- To show a larger picture, draw several tiles at once: `icons.Draw(10, 1, tile, width: 2, height: 2)` shows 16x16 pixels.
- `icons.DrawFrame` draws a frame around a text.
- To remove tiles, write spaces over them: `Text.Draw(8, 1, "   ")`.

**Limits**

- The picture can have up to 256x256 pixels, and 160 different tiles.
- Each tile can have 3 colours, and the whole picture 9.

**`Palette`.** Text can have 4 colour styles, 0 to 3. The tiles take the place of some of them, from number `Palette` on: one style for every 3 colours. With `Palette="2"`, style 1 stays free for your text. More about this in [Palettes](palettes.md#colours-of-the-text).

## Do I need to unload tiles?

No. Video memory works like a whiteboard: the next scene draws over the old pictures.

```csharp
Game.SwitchTo(Level2.Start, Level2.Update);
```

`Level2.Start` calls `Screen.Start`, and all memory for sprites is free again. Maps and backgrounds have a fixed place for each layer, so a new one replaces the old one. Your pictures are always safe in the ROM. You can load them again at any time.

Three things to remember:

- **Call `Load` only in `Start`.** Each `Load` for a sprite takes new space, even for the same picture. If there is no space left, a Debug build stops with a red screen that tells you why. A Release build does not check this and shows wrong pictures.
- **Show only layers that you fill.** If the new scene shows BG2 but loads nothing there, you can still see the old picture. Leave `Layers.Bg2` out of `Screen.Start`.
- **Too many pictures for one scene?** `VramQueue.Copy` can replace tiles while the game runs, about 2 KB in each frame. Most games do not need it.

## The same picture for a map and for sprites

This works with one line in the project file. Load it two times:

```csharp
level.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows);
items.Load(Assets.Tiles);
```

[`05-SpritesAndTiles`](../Examples/05-SpritesAndTiles/Program.cs) does this. It shows the same coin as a sprite and as a tile.
