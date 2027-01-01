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
    }
}

/// <summary>Text on one of the background layers, on a grid of 32x28 characters.</summary>
public static class Text {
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

    /// <summary>Erases one row.</summary>
    public static void ClearRow(int row) => Draw(0, row, "                                ");

    /// <summary>Erases all text.</summary>
    [Native("rt_text_clear")] public static extern void Clear();
}

/// <summary>The usual setup of a game screen.</summary>
public static class Screen {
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
}
