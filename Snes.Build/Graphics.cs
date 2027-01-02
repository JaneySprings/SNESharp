namespace Snes.Build;

/// <summary>Converts pictures to the console's tile formats.</summary>
internal static class Graphics {
    public sealed record BackgroundData(byte[] Tiles, byte[] Map, byte[] Palette, int PaletteStart, int MapShape, int TileCount);
    /// <summary>Entries and PaletteStart are only for tiles with 4 colours.</summary>
    public sealed record TileData(byte[] Tiles, byte[] Palette, byte[] Entries, int PaletteStart, int Size, int Count, int Columns);
    public sealed record Mode7Data(byte[] Tiles, byte[] Map, byte[] Palette, int TileCount);

    private static void CheckSize(Picture p, int multiple, int maxWidth, int maxHeight, string file) {
        if (p.Width % multiple != 0 || p.Height % multiple != 0) throw new BuildError($"the size {p.Width}x{p.Height} is not a multiple of {multiple} pixels", file);
        if (p.Width > maxWidth || p.Height > maxHeight) throw new BuildError($"the size {p.Width}x{p.Height} exceeds {maxWidth}x{maxHeight} pixels", file);
    }

    /// <summary>A file whose own palette fits is used as it is: index 0 stays index 0, and so on.</summary>
    private static bool KeepsIndices(Picture p, int colors) => p.Indices != null && p.Indices.Max() < colors;

    public static BackgroundData Background(string file, int colors, int slot, bool priority) {
        var p = Picture.Load(file);
        CheckSize(p, 8, 512, 512, file);
        if (colors is not (4 or 16 or 256)) throw new BuildError("Colors must be 4, 16 or 256", file);
        var slots = colors == 256 ? 1 : 8;
        if (colors == 256) slot = 0;
        if (slot < 0 || slot >= slots) throw new BuildError("Palette must be 0 to 7", file);
        int columns = p.Width / 8, rows = p.Height / 8;

        var palettes = new List<List<int>>();
        var tilePalette = new int[columns * rows];
        var first = 1;
        if (KeepsIndices(p, colors)) {
            palettes.Add([.. p.Palette!.Take(colors)]);
        } else {
            // Colour 0 is transparent, so each palette holds colors-1. Tiles with the most colours choose first.
            var sets = Enumerable.Range(0, columns * rows).Select(t => TilePixels(p, t % columns, t / columns).Where(c => c >= 0).Distinct().ToHashSet()).ToArray();
            foreach (var t in Enumerable.Range(0, sets.Length).OrderByDescending(t => sets[t].Count)) {
                if (sets[t].Count > colors - 1) throw new BuildError($"the 8x8 tile at pixel {t % columns * 8},{t / columns * 8} has {sets[t].Count} colours; the limit is {colors - 1} plus transparency", file);
                var best = Enumerable.Range(0, palettes.Count).Where(i => palettes[i].Union(sets[t]).Count() <= colors - 1)
                    .OrderBy(i => palettes[i].Union(sets[t]).Count() - palettes[i].Count).Cast<int?>().FirstOrDefault();
                if (best == null) { palettes.Add([]); best = palettes.Count - 1; }
                palettes[best.Value] = [.. palettes[best.Value].Union(sets[t])];
                tilePalette[t] = best.Value;
            }
            if (palettes.Count == 0) palettes.Add([]);
            // With 256 colours the first 16 stay free for text, if the picture does not need them.
            first = colors == 256 && palettes[0].Count <= 240 ? 16 : 1;
            foreach (var palette in palettes) palette.InsertRange(0, new int[first]);
        }
        if (slot + palettes.Count > slots) throw new BuildError($"needs {palettes.Count} palettes of {colors} colours, but only {slots - slot} are left from palette {slot}. Use fewer colours.", file);

        var bits = colors switch { 4 => 2, 16 => 4, _ => 8 };
        var tiles = new List<byte[]> { new byte[64] };
        var known = new Dictionary<string, int>();
        for (var flip = 0; flip < 4; flip++) known.TryAdd(Key(tiles[0]), 0);
        var shape = (p.Width > 256 ? 1 : 0) + (p.Height > 256 ? 2 : 0);
        int mapColumns = p.Width > 256 ? 64 : 32, mapRows = p.Height > 256 ? 64 : 32;
        var map = new byte[mapColumns * mapRows * 2];
        for (var y = 0; y < rows; y++) {
            for (var x = 0; x < columns; x++) {
                var palette = tilePalette[y * columns + x];
                var tile = KeepsIndices(p, colors) ? TileIndices(p, x, y)
                    : [.. TilePixels(p, x, y).Select(c => (byte)(c < 0 ? 0 : palettes[palette].IndexOf(c, first)))];
                if (!known.TryGetValue(Key(tile), out var entry)) {
                    var number = tiles.Count;
                    tiles.Add(tile);
                    for (var flip = 3; flip >= 0; flip--) known[Key(Flip(tile, flip))] = number | flip << 14;
                    entry = known[Key(tile)];
                }
                var word = entry | (slots == 1 ? 0 : slot + palette) << 10 | (priority ? 1 << 13 : 0);
                // Maps are stored as screens of 32x32 entries, one after the other.
                var at = ((y / 32 * (mapColumns / 32) + x / 32) * 1024 + y % 32 * 32 + x % 32) * 2;
                (map[at], map[at + 1]) = ((byte)word, (byte)(word >> 8));
            }
        }
        if (tiles.Count > 1024) throw new BuildError($"has {tiles.Count} different 8x8 tiles; the limit is 1024", file);
        var bytes = tiles.SelectMany(t => Encode(t, bits)).ToArray();
        if (bytes.Length > 0xC000) throw new BuildError($"needs {bytes.Length / 1024} KB of tiles; at most 48 KB fit into video memory next to a map", file);
        return new(bytes, map, [.. palettes.SelectMany(c => PaletteBytes(c, colors))], slot * colors % 256, shape, tiles.Count);
    }

    /// <summary>A grid of square tiles: 16 colours for sprites and maps, 4 for the text layer.</summary>
    /// <param name="shared">The palette of the group, see <see cref="GroupPalette"/>.</param>
    public static TileData Tiles(string file, int size, int colors, int? palette, List<int>? shared) => colors switch {
        4 => TilesForText(file, size, palette ?? 1),
        16 when palette != null => throw new BuildError("Palette is only for tiles with Colors=\"4\". Sprites and maps choose the palette when the game loads them", file),
        16 => Tiles(file, size, shared: shared),
        _ => throw new BuildError("Colors must be 16, or 4 for tiles on the text layer", file),
    };

    /// <summary>One palette with the colours of several pictures.</summary>
    public static List<int> GroupPalette(string group, IEnumerable<string> files) {
        List<int> palette = [0];
        foreach (var file in files) {
            var p = Picture.Load(file);
            var own = ColorsOf(p).Where(c => c >= 0).Distinct().ToList();
            var added = own.Except(palette.Skip(1)).ToList();
            palette.AddRange(added);
            if (palette.Count > 16) throw new BuildError($"does not fit into the palette group '{group}': with its {own.Count} colours the group has {palette.Count - 1}, and the limit is 15. Use colours that the other pictures have, or another group", file);
        }
        return palette;
    }

    /// <summary>The colours of all pixels. In a file with its own palette, index 0 is transparent.</summary>
    private static IEnumerable<int> ColorsOf(Picture p) => KeepsIndices(p, 16) ? p.Pixels.Select((c, i) => p.Indices![i] == 0 ? -1 : c) : p.Pixels;

    /// <summary>Tiles for the text layer. The entries have the format of a tile map, but are in the order of the picture.</summary>
    private static TileData TilesForText(string file, int size, int slot) {
        const int free = 256 - 96; // behind the characters of the font
        if (size != 8) throw new BuildError("Tiles with Colors=\"4\" are for the text layer, which needs Size=\"8\". Larger pictures are blocks of them", file);
        var p = Picture.Load(file);
        CheckSize(p, 8, 256, 256, file);
        if (slot is < 1 or > 3) throw new BuildError("Palette must be 1 to 3; 0 belongs to the text", file);
        var b = Background(file, 4, slot, priority: true);
        if (b.Palette.Length / 8 > 4 - slot) throw new BuildError($"needs {b.Palette.Length / 8} palettes of 3 colours, but only {4 - slot} are left from palette {slot}. Use fewer colours, or the same 3 colours in more tiles.", file);
        if (b.TileCount > free) throw new BuildError($"has {b.TileCount} different tiles; the limit is {free}", file);
        int columns = p.Width / 8, rows = p.Height / 8;
        return new(b.Tiles, b.Palette, [.. Enumerable.Range(0, rows).SelectMany(y => b.Map.AsSpan(y * 64, columns * 2).ToArray())], b.PaletteStart, size, columns * rows, columns);
    }

    /// <summary>Tiles with 16 colours, 16 small ones in a row, as the console expects them.</summary>
    public static TileData Tiles(string file, int size, bool brightestFirst = false, List<int>? shared = null) {
        var p = Picture.Load(file);
        if (shared != null) p = new Picture { Width = p.Width, Height = p.Height, Pixels = [.. ColorsOf(p)] };
        if (size is not (8 or 16 or 32 or 64)) throw new BuildError("Size must be 8, 16, 32 or 64", file);
        CheckSize(p, size, 1024, 1024, file);
        var keep = KeepsIndices(p, 16);
        List<int> palette = shared ?? (keep ? [.. p.Palette!.Take(16)] : [0, .. p.Pixels.Where(c => c >= 0).Distinct()]);
        if (brightestFirst && !keep) palette = [0, .. palette.Skip(1).OrderByDescending(c => (c & 31) * 3 + (c >> 5 & 31) * 6 + (c >> 10 & 31))];
        if (palette.Count > 16) throw new BuildError($"has {palette.Count - 1} colours; tiles can use 15 plus transparency", file);

        int perRow = 128 / size, count = p.Width / size * (p.Height / size), across = size / 8;
        var sheetRows = (count + perRow - 1) / perRow * across;
        var result = new byte[sheetRows * 16 * 32];
        for (var n = 0; n < count; n++) {
            int sourceX = n % (p.Width / size) * across, sourceY = n / (p.Width / size) * across;
            for (var ty = 0; ty < across; ty++) {
                for (var tx = 0; tx < across; tx++) {
                    var tile = keep ? TileIndices(p, sourceX + tx, sourceY + ty)
                        : [.. TilePixels(p, sourceX + tx, sourceY + ty).Select(c => (byte)(c < 0 ? 0 : palette.IndexOf(c, 1)))];
                    var at = (n / perRow * across + ty) * 16 + n % perRow * across + tx;
                    Encode(tile, 4).CopyTo(result, at * 32);
                }
            }
        }
        if (result.Length > 0x4000) throw new BuildError($"needs {result.Length / 1024} KB; there are 16 KB of video memory for tiles", file);
        return new(result, PaletteBytes(palette, 16), [], 0, size, count, p.Width / size);
    }

    public static Mode7Data Mode7(string file) {
        var p = Picture.Load(file);
        CheckSize(p, 8, 1024, 1024, file);
        var keep = KeepsIndices(p, 256);
        List<int> palette = keep ? [.. p.Palette!] : [0, .. p.Pixels.Where(c => c >= 0).Distinct()];
        if (palette.Count > 256) throw new BuildError($"has {palette.Count - 1} colours; the limit is 255 plus transparency", file);
        int columns = p.Width / 8, rows = p.Height / 8;
        var tiles = new List<byte[]>();
        var known = new Dictionary<string, int>();
        var map = new byte[128 * 128];
        // A picture smaller than 1024x1024 is repeated if it fits an even number of times, otherwise surrounded by tile 0.
        var repeat = 128 % columns == 0 && 128 % rows == 0;
        if (!repeat) { tiles.Add(new byte[64]); known[Key(tiles[0])] = 0; }
        for (var y = 0; y < (repeat ? 128 : rows); y++) {
            for (var x = 0; x < (repeat ? 128 : columns); x++) {
                var tile = keep ? TileIndices(p, x % columns, y % rows)
                    : [.. TilePixels(p, x % columns, y % rows).Select(c => (byte)(c < 0 ? 0 : palette.IndexOf(c, 1)))];
                if (!known.TryGetValue(Key(tile), out var number)) { known[Key(tile)] = number = tiles.Count; tiles.Add(tile); }
                map[y * 128 + x] = (byte)number;
            }
        }
        if (tiles.Count > 256) throw new BuildError($"has {tiles.Count} different 8x8 tiles; mode 7 can use 256", file);
        return new([.. tiles.SelectMany(t => t)], map, PaletteBytes(palette, 256), tiles.Count);
    }

    private static IEnumerable<int> TilePixels(Picture p, int tx, int ty) {
        for (var i = 0; i < 64; i++) yield return p.Pixels[(ty * 8 + i / 8) * p.Width + tx * 8 + i % 8];
    }

    private static byte[] TileIndices(Picture p, int tx, int ty) {
        var tile = new byte[64];
        for (var i = 0; i < 64; i++) tile[i] = p.Indices![(ty * 8 + i / 8) * p.Width + tx * 8 + i % 8];
        return tile;
    }

    private static string Key(byte[] tile) => Convert.ToHexString(tile);

    /// <summary>Bit 0 mirrors horizontally, bit 1 vertically: the order of the flip bits in a map entry.</summary>
    private static byte[] Flip(byte[] tile, int flip) {
        var result = new byte[64];
        for (var i = 0; i < 64; i++) result[i] = tile[i ^ ((flip & 1) != 0 ? 7 : 0) ^ ((flip & 2) != 0 ? 56 : 0)];
        return result;
    }

    /// <summary>Planar format: bit planes in pairs, 16 bytes per pair.</summary>
    private static byte[] Encode(byte[] tile, int bits) {
        var result = new byte[bits * 8];
        for (var plane = 0; plane < bits; plane++)
            for (var i = 0; i < 64; i++)
                if ((tile[i] >> plane & 1) != 0) result[plane / 2 * 16 + i / 8 * 2 + plane % 2] |= (byte)(0x80 >> i % 8);
        return result;
    }

    private static byte[] PaletteBytes(List<int> colors, int count) {
        var result = new byte[count * 2];
        for (var i = 0; i < colors.Count; i++) (result[i * 2], result[i * 2 + 1]) = ((byte)colors[i], (byte)(colors[i] >> 8));
        return result;
    }
}
