#nullable disable
using System;

namespace Snes;

/// <summary>How a tile looks, in addition to its picture. Combine the values with <c>|</c>.</summary>
[Flags]
public enum TileStyle : byte {
#pragma warning disable CS1591
    Palette0 = 0, Palette1 = 1 << 2, Palette2 = 2 << 2, Palette3 = 3 << 2,
    Palette4 = 4 << 2, Palette5 = 5 << 2, Palette6 = 6 << 2, Palette7 = 7 << 2,
#pragma warning restore CS1591
    /// <summary>In front of sprites with priority 2, for example a bush or the front of a pipe.</summary>
    Front = 1 << 5,
    /// <summary>Mirrors horizontally.</summary>
    FlipX = 1 << 6,
    /// <summary>Mirrors vertically.</summary>
    FlipY = 1 << 7,
}

/// <summary>
/// A large map of 16x16 tiles that scrolls in all directions. Only the visible part is in video memory; the rest follows
/// while scrolling. There can be one for each layer.
/// </summary>
/// <remarks>
/// It knows nothing about a camera or about the rules of the game. You give it an array with tile numbers, and tell it
/// each frame which position to show. Outside of the map, the tiles at its edge continue.
/// </remarks>
/// <example><code>
/// static byte[] cells = new byte[128 * 32];
/// static Tilemap level;
/// // while the scene starts:  level.Start(Layer.Bg1, Assets.Tiles, cells, columns: 128, rows: 32);
/// //                          level.Show(0, 0);
/// // every frame:             level.ScrollTo(cameraX, cameraY);
/// </code></example>
public struct Tilemap {
    // The layer uses 16x16 tiles, so its map of 32x32 entries has 512x512 pixels. This many of them can be visible:
    private const byte Across = 17, Down = 15;

    // snes_tiles.asm knows the positions of the fields up to rowShift. Add new ones behind it.

    /// <summary>One tile number for each cell, row by row. Change it with <see cref="SetTile"/>, or directly before <see cref="Show"/>.</summary>
    public byte[] Cells;
    /// <summary>Optional: the look of each tile number. Without it, all tiles use the palette chosen in <see cref="Start"/>.</summary>
    public TileStyle[] Styles;
    /// <summary>For <see cref="TileCollision"/>: the shape of each tile number.</summary>
    public TileShape[] Shapes;
    /// <summary>For <see cref="TileCollision"/>: 16 heights for each shape from <see cref="TileShape.SlopeUp"/> on. Replace it to have slopes of your own.</summary>
    public byte[] Heights;
    /// <summary>Width in pixels.</summary>
    public short Width;
    /// <summary>Height in pixels.</summary>
    public short Height;

    private byte rowShift; // a row of 16 pixels begins at cell (y & ~15) << rowShift
    private Layer layer;
    private ushort columns;
    private ushort mapAt;
    private TileStyle style;
    private short left, top; // first cell in video memory

    /// <summary>The position in the upper left corner of the screen.</summary>
    public short X, Y;

    /// <summary>Loads the tiles and prepares a layer. The screen must be off. Call <see cref="Show"/> afterwards.</summary>
    /// <param name="layer">BG1 or BG2, with the addresses in <see cref="VramLayout"/>.</param>
    /// <param name="tiles">A <c>SnesTiles</c> asset with 16x16 tiles, at most 128.</param>
    /// <param name="cells">Memory for columns * rows tile numbers.</param>
    /// <param name="columns">Width of the map in tiles: 16, 32, 64, 128, 256 or 512. The level itself can be narrower.</param>
    /// <param name="rows">Height of the map in tiles, any number.</param>
    /// <param name="palette">Background palette for the colours of the tiles, 1-7.</param>
    public void Start(Layer layer, [TileFormat(colors: 16, size: 16)] in TileSheet tiles, byte[] cells, ushort columns, ushort rows, byte palette = 1) {
        if (layer == Layer.Bg1) StartAt(layer, tiles, cells, columns, rows, palette, VramLayout.Bg1Tiles, VramLayout.Bg1Map);
        else StartAt(layer, tiles, cells, columns, rows, palette, VramLayout.Bg2Tiles, VramLayout.Bg2Map);
    }

    /// <summary>Like <see cref="Start"/>, with other places in video memory.</summary>
    /// <param name="layer">A layer with 16 colours.</param>
    /// <param name="tiles">A <c>SnesTiles</c> asset with 16x16 tiles.</param>
    /// <param name="cells">Memory for columns * rows tile numbers.</param>
    /// <param name="columns">Width of the map in tiles: 16, 32, 64, 128, 256 or 512.</param>
    /// <param name="rows">Height of the map in tiles.</param>
    /// <param name="palette">Background palette for the colours of the tiles.</param>
    /// <param name="tilesAt">Word address of the tiles, a multiple of 0x1000.</param>
    /// <param name="mapAt">Word address of the map, a multiple of 0x400. It takes 0x400 words.</param>
    public void StartAt(Layer layer, [TileFormat(colors: 16, size: 16)] in TileSheet tiles, byte[] cells, ushort columns, ushort rows, byte palette, ushort tilesAt, ushort mapAt) {
        Vram.Copy(tiles.Tiles, tilesAt, tiles.TilesSize);
        Vram.CopyPalette(tiles.Palette, (ushort)(palette << 4), tiles.PaletteSize);
        Bg.SetTiles(layer, tilesAt);
        Bg.SetMap(layer, mapAt, MapSize.Size32x32);
        Bg.UseLargeTiles(layer, true);
        this.layer = layer;
        this.mapAt = mapAt;
        this.columns = columns;
        style = (TileStyle)(palette << 2);
        Cells = cells;
        Styles = null;
        Shapes = null;
        Heights = TileCollision.DefaultHeights;
        Width = (short)(columns << 4);
        Height = (short)(rows << 4);
        rowShift = 0;
        for (ushort n = 16; n < columns; n <<= 1) rowShift++;
    }

    /// <summary>Draws everything that is visible from a position. The screen must be off.</summary>
    public void Show(int x, int y) {
        left = (short)(x >> 4);
        top = (short)(y >> 4);
        for (byte i = 0; i < Across; i++) {
            DrawColumn((short)(left + i));
            VramQueue.FlushAll();
        }
        ScrollTo(x, y);
    }

    /// <summary>
    /// Shows another position from the next frame on. Up to 32 pixels in a frame the new tiles are there in time. After a
    /// longer way they need some frames; to jump far away, turn the screen off and call <see cref="Show"/>.
    /// </summary>
    /// <param name="x">Left edge of the screen in the map.</param>
    /// <param name="y">Upper edge of the screen in the map.</param>
    public void ScrollTo(int x, int y) {
        X = (short)x;
        Y = (short)y;
        Bg.Scroll(layer, x, y);
        short column = (short)(x >> 4), row = (short)(y >> 4);
        // If the queue is full, the next call continues.
        while (left < column) {
            if (!DrawColumn((short)(left + Across))) return;
            left++;
        }
        while (left > column) {
            if (!DrawColumn((short)(left - 1))) return;
            left--;
        }
        while (top < row) {
            if (!DrawRow((short)(top + Down))) return;
            top++;
        }
        while (top > row) {
            if (!DrawRow((short)(top - 1))) return;
            top--;
        }
    }

    /// <summary>The tile number at a position in pixels.</summary>
    public byte TileAt(int x, int y) => Cells[CellAt((short)x, (short)y)];

    /// <summary>
    /// Replaces the tile at a position in pixels, also on the screen: a coin disappears, a block breaks. Up to 32 visible
    /// changes per frame. Returns false if there were more, and the screen still shows the old tile. Outside of the map
    /// nothing happens, and copies of an edge that are visible there do not change.
    /// </summary>
    public bool SetTile(int x, int y, byte tile) {
        if ((ushort)x >= (ushort)Width || (ushort)y >= (ushort)Height) return true;
        Cells[CellAt((short)x, (short)y)] = tile;
        short column = (short)(x >> 4), row = (short)(y >> 4);
        if (column < left || column >= left + Across || row < top || row >= top + Down) return true;
        return VramQueue.Write((ushort)(mapAt + ((row & 31) << 5) + (column & 31)), Entry(tile));
    }

    /// <summary>Index in <see cref="Cells"/> for a position in pixels. Outside of the map it is the nearest cell.</summary>
    public ushort CellAt(short x, short y) {
        // Without a sign, negative numbers are too large as well.
        if ((ushort)x >= (ushort)Width) x = x < 0 ? (short)0 : (short)(Width - 1);
        if ((ushort)y >= (ushort)Height) y = y < 0 ? (short)0 : (short)(Height - 1);
        return (ushort)(((y & 0x7FF0) << rowShift) + (x >> 4));
    }

    private ushort Entry(byte tile) {
        TileStyle look = Styles == null ? style : Styles[tile];
        return (ushort)(((byte)look << 8) | ((tile & 0xF8) << 2) | ((tile & 7) << 1));
    }

    [Native("rt_tile_entries((u8 *)({0}), {1}, {2}, {3}, (u8 *)({4}), {5})")]
    private static extern void Entries(RomData cells, ref ushort words, byte count, ushort step, TileStyle[] styles, TileStyle style);

    // Writes the entries of cells side by side, or one below the other, to the queue. Outside of the map the edge repeats.
    private void Fill(short x, short y, bool down, byte count) {
        ushort at = VramQueue.Used;
        ushort cell = CellAt(x, y), step = down ? columns : (ushort)1;
        short first = (short)((down ? y : x) >> 4), limit = (short)((down ? Height : Width) >> 4);
        while (count != 0) {
            byte part = count;
            bool inside = first >= 0 && first < limit;
            if (first < 0 && part > -first) part = (byte)-first;
            if (inside && part > limit - first) part = (byte)(limit - first);
            Entries((RomData)Cells + cell, ref VramQueue.Words[at], part, inside ? step : (ushort)0, Styles, style);
            at += part;
            first += part;
            count -= part;
            if (inside && count != 0) cell = down ? CellAt(x, Height) : CellAt(Width, y); // the last one
        }
    }

    // The map in video memory goes round at its edges, so both functions may need two parts.
    private bool DrawColumn(short column) {
        if (!VramQueue.HasSpace(2, Down)) return false;
        Fill((short)(column << 4), (short)(top << 4), true, Down);
        byte start = (byte)(top & 31), first = (byte)(32 - start);
        ushort address = (ushort)(mapAt + (column & 31));
        if (first > Down) first = Down;
        VramQueue.AddWords(true, (ushort)(address + (start << 5)), first);
        if (first < Down) VramQueue.AddWords(true, address, (byte)(Down - first));
        return true;
    }

    private bool DrawRow(short row) {
        if (!VramQueue.HasSpace(2, Across)) return false;
        Fill((short)(left << 4), (short)(row << 4), false, Across);
        byte start = (byte)(left & 31), first = (byte)(32 - start);
        ushort address = (ushort)(mapAt + ((row & 31) << 5));
        if (first > Across) first = Across;
        VramQueue.AddWords(false, (ushort)(address + start), first);
        if (first < Across) VramQueue.AddWords(false, address, (byte)(Across - first));
        return true;
    }
}
