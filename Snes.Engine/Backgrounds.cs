#nullable disable
namespace Snes;

/// <summary>Loads converted pictures onto background layers.</summary>
public static class Backgrounds {
    /// <summary>
    /// Uploads a picture with its palette and assigns it to BG1 or BG2, using the addresses in <see cref="VramLayout"/>.
    /// The screen must be off.
    /// </summary>
    public static void Load(Layer layer, in Background picture) {
        if (layer == Layer.Bg1) LoadAt(layer, picture, VramLayout.Bg1Tiles, VramLayout.Bg1Map);
        else if (layer == Layer.Bg2) LoadAt(layer, picture, VramLayout.Bg2Tiles, VramLayout.Bg2Map);
        else LoadAt(layer, picture, VramLayout.Font, VramLayout.TextMap);
    }

    /// <summary>Uploads a picture to chosen video memory addresses.</summary>
    /// <param name="layer">The layer that shows it.</param>
    /// <param name="picture">A <c>SnesBackground</c> asset.</param>
    /// <param name="tilesAt">Word address of the tiles, a multiple of 0x1000.</param>
    /// <param name="mapAt">Word address of the map, a multiple of 0x400.</param>
    /// <param name="firstColor">Added to the palette position. In mode 0 each layer has its own 32 colours: BG2 starts at 32, BG3 at 64, BG4 at 96.</param>
    public static void LoadAt(Layer layer, in Background picture, ushort tilesAt, ushort mapAt, ushort firstColor = 0) {
        Vram.Copy(picture.Tiles, tilesAt, picture.TilesSize);
        // 0x8000 bytes are 0x4000 words
        if (picture.Tiles2Size != 0) Vram.Copy(picture.Tiles2, (ushort)(tilesAt + 0x4000), picture.Tiles2Size);
        Vram.Copy(picture.Map, mapAt, picture.MapSize);
        Vram.CopyPalette(picture.Palette, (ushort)(picture.PaletteStart + firstColor), picture.PaletteSize);
        Bg.SetTiles(layer, tilesAt);
        Bg.SetMap(layer, mapAt, picture.MapShape);
        Bg.UseLargeTiles(layer, false);
    }
}

/// <summary>Text on one of the background layers, on a grid of 32x28 characters.</summary>
public static class Text {
    private const ushort FontTiles = 96;
    private static ushort freeTile;

    /// <summary>
    /// Loads the built-in font and clears the text. The screen must be off. Uses palette 0, whose colour 1 is the
    /// text and colour 3 its shadow.
    /// </summary>
    /// <param name="layer">The layer to use: BG3 in mode 1, any layer in mode 0, BG2 in mode 3.</param>
    /// <param name="colors16">True if the layer has 16 colours, false if it has 4.</param>
    public static void Start(Layer layer = Layer.Bg3, bool colors16 = false) => Start(BuiltIn.Font, layer, colors16);

    /// <summary>Loads your own font and clears the text. The screen must be off.</summary>
    /// <param name="font">A <c>SnesFont</c> asset.</param>
    /// <param name="layer">The layer to use: BG3 in mode 1, any layer in mode 0, BG2 in mode 3.</param>
    /// <param name="colors16">True if the layer has 16 colours, false if it has 4.</param>
    public static void Start(in Font font, Layer layer = Layer.Bg3, bool colors16 = false) {
        TextScreen.SetFontAddress(VramLayout.Font);
        TextScreen.SetMapAddress(VramLayout.TextMap);
        TextScreen.SetTileOffset(0);
        // The palette has 4 colours; the rest of palette 0 is free for SetColors. Colour 0 is not part of the font, but
        // the backdrop of the screen, so it stays.
        ushort backdrop = Color.Get(0);
        TextScreen.Init(0, 8, colors16 ? font.Tiles16 : font.Tiles4, font.Palette);
        Color.Set(0, backdrop);
        TextScreen.Clear();
        freeTile = FontTiles;
        Bg.SetTiles(layer, VramLayout.Font);
        Bg.SetMap(layer, VramLayout.TextMap, MapSize.Size32x32);
    }

    /// <summary>Defines the colours of a text style. Call it while the screen is off.</summary>
    /// <param name="style">0 (the font's own colours) to 3. Needs a layer with 4 colours, like BG3 in mode 1.</param>
    /// <param name="bright">Colour of the letters.</param>
    /// <param name="middle">The font's second colour. The built-in font uses it for smooth edges.</param>
    /// <param name="dark">The font's third colour. In the built-in font this is the shadow.</param>
    public static void SetColors(byte style, ushort bright, ushort middle, ushort dark) {
        byte first = (byte)(style << 2);
        Color.Set((byte)(first + 1), bright);
        Color.Set((byte)(first + 2), middle);
        Color.Set((byte)(first + 3), dark);
    }

    /// <summary>Everything drawn from now on has the colours of this style, see <see cref="SetColors"/>.</summary>
    [Native("rt_text_palette((u8)((({0}) << 2) | 0x20))")] public static extern void UseStyle(byte style);

    /// <summary>
    /// Writes text. It appears with the next frame. Numbers can be inserted: <c>$"SCORE {score:D5}"</c> pads with zeros,
    /// <c>{x,4}</c> with spaces, <c>{flags:X2}</c> is hexadecimal.
    /// </summary>
    /// <param name="column">0 (left) to 31.</param>
    /// <param name="row">0 (top) to 27.</param>
    /// <param name="text">ASCII text.</param>
    [Native("consoleDrawText")] public static extern void Draw(int column, int row, [Format] string text);

    /// <summary>Writes a plain text in the middle of a row.</summary>
    [Native("rt_text_center")] public static extern void Center(int row, string text);

    /// <summary>Uploads tiles behind the font, see <see cref="TextTiles.Load"/>. Returns the number of the first one.</summary>
    internal static ushort Place(in TileSheet sheet) {
        ushort first = freeTile;
        Vram.Copy(sheet.Tiles, (ushort)(VramLayout.Font + (first << 3)), sheet.TilesSize);
        Vram.CopyPalette(sheet.Palette, sheet.PaletteStart, sheet.PaletteSize);
        freeTile += (ushort)(sheet.TilesSize >> 4);
        return first;
    }

    [Native("rt_text_tile")] internal static extern void SetCell(ushort cell, ushort entry);

    /// <summary>Erases one row.</summary>
    public static void ClearRow(int row) => Draw(0, row, "                                ");

    /// <summary>Erases all text.</summary>
    [Native("rt_text_clear")] public static extern void Clear();
}

/// <summary>
/// Small pictures on the text layer: hearts, coins, bars, frames. They use the same grid as text, 32 columns and 28 rows
/// of 8x8 pixels, and like text they stay until something else is drawn there. So they cost no sprites and no time.
/// </summary>
/// <example><code>
/// static TextTiles icons;
/// // while the scene starts:  icons.Load(Assets.Icons);
/// // after a change:          icons.Draw(2, 1, tile);
/// </code></example>
public struct TextTiles {
    /// <summary>Number of the first tile in video memory.</summary>
    public ushort FirstTile;
    /// <summary>Width of the picture in tiles.</summary>
    public byte Columns;
    private RomData entries;

    /// <summary>
    /// Uploads the tiles behind the font, and their colours. The screen must be off. Call it after <see cref="Screen.Start"/>
    /// or <see cref="Text.Start(Layer, bool)"/>. All pictures of a scene together can have 160 tiles. The layer must have 4
    /// colours, like BG3 in mode 1.
    /// </summary>
    /// <param name="sheet">A <c>SnesTiles</c> asset with <c>Size="8" Colors="4"</c>. Its colours replace text styles, from number 1 on: one style for every 3 colours.</param>
    public void Load([TileFormat(colors: 4, size: 8)] in TileSheet sheet) {
        FirstTile = Text.Place(sheet);
        Columns = sheet.Columns;
        entries = sheet.Entries;
    }

    /// <summary>Draws a tile, or a block of tiles that are next to each other in the picture. It appears with the next frame.</summary>
    /// <param name="column">0 (left) to 31, like in <see cref="Text.Draw"/>.</param>
    /// <param name="row">0 (top) to 27.</param>
    /// <param name="tile">Number in the picture: 0 is at the top left, counted line by line.</param>
    /// <param name="width">Width of the block in tiles. A picture of 16x16 pixels is 2 wide and 2 high.</param>
    /// <param name="height">Height of the block in tiles.</param>
    public void Draw(int column, int row, int tile, int width = 1, int height = 1) {
        ushort cell = (ushort)((row << 5) + column);
        for (; height > 0; height--) {
            for (ushort i = 0; i < width; i++) Put((ushort)(cell + i), tile + i);
            cell += 32;
            tile += Columns;
        }
    }

    /// <summary>Draws a frame around an area, for example for a message. What is inside stays as it is.</summary>
    /// <param name="column">Left edge, 0 to 31.</param>
    /// <param name="row">Top edge, 0 to 27.</param>
    /// <param name="width">Width with the frame, at least 2.</param>
    /// <param name="height">Height with the frame, at least 2.</param>
    /// <param name="tile">First of 3x3 tiles in the picture: four corners, and the edges between them.</param>
    public void DrawFrame(int column, int row, int width, int height, int tile) {
        int middle = tile + Columns, bottom = middle + Columns;
        int right = column + width - 1, last = row + height - 1;
        for (int x = column + 1; x < right; x++) {
            Draw(x, row, tile + 1);
            Draw(x, last, bottom + 1);
        }
        for (int y = row + 1; y < last; y++) {
            Draw(column, y, middle);
            Draw(right, y, middle + 2);
        }
        Draw(column, row, tile);
        Draw(right, row, tile + 2);
        Draw(column, last, bottom);
        Draw(right, last, bottom + 2);
    }

    private void Put(ushort cell, int tile) {
        int at = tile << 1;
        Text.SetCell(cell, (ushort)((entries[at] | (entries[at + 1] << 8)) + FirstTile));
    }
}

/// <summary>The usual setup of a game screen.</summary>
public static class Screen {
    /// <summary>
    /// Ends all effects, hides all sprites and scrolls all layers back. <see cref="Game.Run"/> does this before each scene.
    /// The screen must be off.
    /// </summary>
    public static void Reset() {
        Hdma.StopAll();
        VramQueue.Clear();
        Color.Set(0, Color.Black);
        ColorMath.Disable();
        Window.Disable();
        Video.Mosaic(0, Layers.None);
        Video.ShowOnSubScreen(Layers.None);
        Bg.Scroll(Layer.Bg1, 0, 0);
        Bg.Scroll(Layer.Bg2, 0, 0);
        Bg.Scroll(Layer.Bg3, 0, 0);
        Sprites.HideAll();
    }

    /// <summary>
    /// Prepares mode 1 with text on BG3 (in front of everything), sprites of 16x16 and 32x32 pixels, and room for two
    /// pictures on BG1 and BG2. Call it first in a scene, then load pictures and sprites.
    /// </summary>
    /// <param name="layers">What is visible. You can change it later with <see cref="Video.Show"/>.</param>
    /// <param name="backdrop">The colour behind all layers, see <see cref="Color.Rgb"/>.</param>
    public static void Start(Layers layers, ushort backdrop = Color.Black) {
        Text.Start();
        Sprites.Setup(SpriteSizes.Small16Large32);
        Video.SetMode(BgMode.Mode1, BgModeOptions.Bg3OnTop);
        Video.Show(layers);
        Color.Set(0, backdrop);
    }

#if DEBUG
    /// <summary>Ends the game with an explanation, for mistakes that would only show wrong pictures.</summary>
    internal static void Stop(string problem, string help) {
        Video.ScreenOff();
        Reset();
        Start(Layers.Bg3, Color.Rgb(14, 0, 3));
        Text.Center(12, problem);
        Text.Center(14, help);
        Game.Hold();
        Video.ScreenOn();
        while (true) Video.WaitVBlank(); // pause the debugger here: the call stack shows the Load
    }
#endif
}
