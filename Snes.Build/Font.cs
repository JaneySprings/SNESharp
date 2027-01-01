namespace Snes.Build;

/// <summary>A font picture: 16 x 6 characters of 8x8 pixels, in ASCII order from the space (32) on.</summary>
internal static class Font {
    /// <summary>Converts the 96 characters, in order and without removing duplicates.</summary>
    public static byte[] Build(string file, int colors) => Tiles(Load(file), colors);

    /// <summary>Both versions of the tiles (for layers with 4 and with 16 colours), and the 4 colours.</summary>
    public static (byte[] Tiles4, byte[] Tiles16, byte[] Palette) BuildAll(string file) {
        var sheet = Load(file);
        return (Tiles(sheet, 4), Tiles(sheet, 16), sheet.Palette[..8]);
    }

    private static Graphics.SpriteData Load(string file) {
        var picture = Picture.Load(file);
        if (picture.Width != 128 || picture.Height != 48) throw new BuildError($"a font must have 128x48 pixels (16x6 characters of 8x8), but this picture has {picture.Width}x{picture.Height}", file);
        var sheet = Graphics.Sprite(file, 8, brightestFirst: true);
        // Sprite tiles have 32 bytes: bits 0 and 1 of the colours, then bits 2 and 3.
        if (sheet.Tiles.Chunk(32).Any(t => t.AsSpan(16).ContainsAnyExcept((byte)0))) throw new BuildError("a font can have 3 colours and transparency", file);
        return sheet;
    }

    private static byte[] Tiles(Graphics.SpriteData sheet, int colors) => [.. sheet.Tiles.Chunk(32).Take(96).SelectMany(t => colors == 4 ? t[..16] : t)];
}
