# Palettes

A palette is a list of colours. A picture on the SNES does not store "red" or "blue" for a pixel. It stores a number: "colour 3 of my palette".

![The hero, and the 16 colours of its palette](images/hero-palette.svg)

So you can change one colour in the palette, and all pixels with this number change at once. Games use this for a hero that flashes, for a red and a green enemy, or for day and night.

**You do not have to make palettes.** The build takes the colours from your PNG file. `Load` then copies them to the console. Read on if you want to change colours, or if colours look wrong.

## The rules

- A palette has 16 colours.
- **Colour 0 is invisible.** So 15 are left for the picture.
- There are 16 palettes: 8 for backgrounds and maps, and 8 for sprites.

Together that is a list of 256 colours:

| Colours | What |
|---|---|
| 0 | The colour behind everything, for example the sky |
| 1 to 15 | Text. This is background palette 0 |
| 16 to 31 | Background palette 1 |
| 32 to 47 | Background palette 2 |
| … | … |
| 112 to 127 | Background palette 7 |
| 128 to 143 | Sprite palette 0 |
| 144 to 159 | Sprite palette 1 |
| … | … |
| 240 to 255 | Sprite palette 7 |

To find the first colour of a palette:

- Background palette: `number * 16`
- Sprite palette: `128 + number * 16`

## Who chooses the palette?

| What | Who chooses | Where |
|---|---|---|
| `SnesBackground` | You | `Palette="2"` in the project file |
| `Tilemap` | You | `level.Start(…, palette: 2)` in C#. If you leave it out: 1 |
| `SpriteTiles` | The engine | The first `Load` gets sprite palette 0, the next one 1, and so on. Files with the same [`PaletteGroup`](tiles.md#many-enemies) share one |
| `TextTiles` | You | `Palette="1"` in the project file. This is a [text style](#colours-of-the-text), another kind of number |

**Backgrounds and maps share their 8 palettes.** Give each of them another number. If two use the same number, the last one wins, and the other one has wrong colours:

```xml
<SnesBackground Include="assets/mountains.png" Palette="1" />
```

```csharp
Backgrounds.Load(Layer.Bg2, Assets.Mountains);                          // palette 1
level.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows, palette: 2); // palette 2
```

Sprites have palettes of their own. They never disturb a background.

## Make a colour

```csharp
ushort red = Color.Rgb(31, 0, 0);
```

Red, green and blue go from 0 to **31**, not to 255. To get the number, divide the value of your paint program by 8: 255 becomes 31, and 128 becomes 16.

The build does this for your pictures too. So two colours that are almost the same can become one.

## Change colours

### One colour, while a scene starts

```csharp
Color.Set(0, Color.Rgb(12, 18, 27));    // the sky
```

Use `Color.Set` only in `Start`, when the screen is off. `Screen.Start` can set the sky as well.

### While the game runs

Use `VramQueue.CopyPalette`. It waits for the right moment. Here the hero becomes white for a short time after you press A:

```csharp
using Snes;

static class Program {
    const ushort HeroColors = 128;              // sprite palette 0
    const byte PaletteBytes = 32;               // 16 colours with 2 bytes each

    static SpriteTiles hero;
    static ushort[] white = new ushort[16];
    static byte flash;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Sprites, Color.Rgb(12, 18, 27));
        hero.Load(Assets.Hero);                 // the first Load: sprite palette 0
        for (int i = 0; i < 16; i++) white[i] = Color.White;
    }

    static void Update() {
        if (Pad.Pressed(Key.A)) {
            flash = 8;
            VramQueue.CopyPalette(white, HeroColors, PaletteBytes);
        }
        if (flash > 0) {
            flash--;
            // Assets.Hero.Palette has the colours of the PNG file.
            if (flash == 0) VramQueue.CopyPalette(Assets.Hero.Palette, HeroColors, PaletteBytes);
        }
        hero.Draw(120, 100, frame: 1);
    }
}
```

### One sprite, two colours

A blue and a red enemy can share one picture. Paint the enemy again with other colours, and save it as a second file:

```xml
<SnesTiles Include="assets/enemy.png" Size="16" />
<SnesTiles Include="assets/enemy-red.png" Size="16" />
```

Load only the **colours** of the second file, into a palette that is free:

```csharp
static SpriteTiles enemy, redEnemy;

enemy.Load(Assets.Enemy);
redEnemy = enemy;                       // the same tiles
redEnemy.Palette = 7;                   // with other colours
Vram.CopyPalette(Assets.EnemyRed.Palette, 128 + 7 * 16, 32);
```

Both files must be the same drawing. Only the colours can be different: each colour of the first file becomes exactly one colour in the second.

### One map, two colours

Each tile number of a map can have its own palette. Here only the coin gets another one:

```csharp
static TileStyle[] styles = new TileStyle[32];      // one for each tile of the picture

level.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows, palette: 2);
for (int i = 0; i < 32; i++) styles[i] = TileStyle.Palette2;
styles[Coin] = TileStyle.Palette3;
level.Styles = styles;
Vram.CopyPalette(Assets.TilesBlue.Palette, 3 * 16, 32);
level.Show(0, 0);
```

`Assets.TilesBlue` is the same picture with other colours, like the red enemy above.

## Colours of the text

The text layer has smaller palettes: 3 colours and the invisible one. They are called styles, and there are 4 of them, 0 to 3. Together they are background palette 0.

```csharp
Text.SetColors(1, Color.Rgb(31, 26, 6), Color.Rgb(28, 16, 2), Color.Black); // in Start
Text.UseStyle(1);
Text.Draw(2, 2, "GOLD");
Text.UseStyle(0);
```

Style 0 has the colours of the font. [Tiles between the text](tiles.md#tiles-between-the-text) use styles too, from number 1 on.

## Which number does a colour have?

You need this only to change a single colour of a picture.

- **Normal PNG files:** the build goes through the picture line by line, from the top left. The first visible colour gets number 1, the next new one number 2, and so on. This is for `SnesTiles`; for backgrounds the order can be another one.
- **PNG files with their own colour list ("indexed"):** the numbers stay as they are in the file. Use this if you want to choose the order yourself. The first colour of the list is the invisible one.
- **Files in a `PaletteGroup`:** the build makes one list for all of them. It starts with the colours of the first file in the project, then it adds the new colours of the next one.

## When colours look wrong

| You see | Reason | What to do |
|---|---|---|
| A picture or map has the colours of another one | Both use the same palette | Give them different numbers |
| The second picture is wrong, and its number is different | The first one needs more than one palette | See [Backgrounds](backgrounds.md#colours) |
| The text has strange colours | A picture uses `Palette="0"` | Start with `Palette="1"` |
| A part of the picture is invisible | Indexed PNG: the first colour is always invisible | Move the colours in the list, or save the file as RGBA |
| A red screen says TOO MANY SPRITE PALETTES | The scene loads more than 8 files for sprites | Let some of them share a palette with [`PaletteGroup`](tiles.md#many-enemies) |
| The sky has the wrong colour | Something changed colour 0 | Call `Color.Set(0, …)` after the last `Load` |
