#nullable disable
using System;

namespace Snes;

/// <summary>What a level tile does. Bits 0x10 and up are free for the game.</summary>
[Flags]
public enum TileFlags : byte {
    /// <summary>Air.</summary>
    None = 0,
    /// <summary>Blocks from all sides.</summary>
    Solid = 1,
    /// <summary>Can be stood on but passed from below.</summary>
    Platform = 2,
    /// <summary>Hurts.</summary>
    Hazard = 4,
    /// <summary>Can be collected.</summary>
    Item = 8,
}

/// <summary>
/// A scrolling level on BG1 made of 16x16 tiles, up to 128 tiles wide and 14 high. Only the visible part is in video
/// memory; new columns are uploaded while scrolling.
/// </summary>
public static class Tilemap {
    private const int MaxWidth = 128;
    private const int Rows = 16; // a power of two makes lookups fast; rows 14 and 15 stay empty
    private const int MaxChanges = 8;

    /// <summary>Width of the level in tiles.</summary>
    public static ushort Width;
    /// <summary>Horizontal camera position in pixels.</summary>
    public static ushort CameraX;

    // Column by column, so that a cell is at column * 16 + row.
    private static byte[] cells = new byte[MaxWidth * Rows];
    private static byte[] tileOfSymbol = new byte[128];
    private static TileFlags[] flags;
    private static ushort attributes;
    private static bool loaded;
    private static ushort cameraColumn;

    private static ushort[] leftHalf = new ushort[28];
    private static ushort[] rightHalf = new ushort[28];
    private static bool columnReady;
    private static ushort columnAddress;

    private static ushort[] changeAddress = new ushort[MaxChanges];
    private static ushort[] changeEntry = new ushort[MaxChanges];
    private static byte changes;

    /// <summary>Loads a tile set and a level and shows them on BG1. The screen must be off.</summary>
    /// <param name="tiles">A <c>SnesSprite</c> asset with 16x16 tiles. Tile 0 is the first one.</param>
    /// <param name="level">Tile numbers, row by row, 14 rows.</param>
    /// <param name="width">Tiles per row, 16 to 128.</param>
    /// <param name="tileFlags">One <see cref="TileFlags"/> value per tile number.</param>
    /// <param name="palette">Background palette to use, 1-7.</param>
    public static void Load(in SpriteSheet tiles, byte[] level, ushort width, TileFlags[] tileFlags, byte palette = 1) {
        ushort source = 0;
        for (byte row = 0; row < 14; row++) {
            ushort cell = row;
            for (ushort column = 0; column < width; column++) {
                cells[cell] = level[source];
                source++;
                cell += Rows;
            }
        }
        Width = width;
        Show(tiles, tileFlags, palette);
    }

    /// <summary>Loads a level that is drawn with characters in a text file. The screen must be off.</summary>
    /// <param name="tiles">A <c>SnesSprite</c> asset with 16x16 tiles.</param>
    /// <param name="text">A <c>SnesBinary</c> asset: 14 lines of equal length, 16 to 128 characters.</param>
    /// <param name="symbols">One character for each tile: the first one stands for tile 0.</param>
    /// <param name="tileFlags">One <see cref="TileFlags"/> value per tile number.</param>
    /// <param name="palette">Background palette to use, 1-7.</param>
    /// <param name="spawn">Called for every other character with its level position in pixels. The tile becomes air.</param>
    public static void LoadText(in SpriteSheet tiles, RomData text, string symbols, TileFlags[] tileFlags, byte palette, Action<char, short, short> spawn) {
        for (byte i = 0; i < 128; i++) tileOfSymbol[i] = 255;
        byte symbolCount = (byte)symbols.Length;
        for (byte i = 0; i < symbolCount; i++) tileOfSymbol[symbols[i]] = i;
        int source = 0;
        for (byte row = 0; row < 14; row++) {
            ushort cell = row;
            ushort column = 0;
            while (text[source] >= 32) {
                byte symbol = text[source];
                byte tile = tileOfSymbol[symbol & 127];
                if (tile == 255) {
                    tile = 0;
                    spawn((char)symbol, (short)(column << 4), (short)(row << 4));
                }
                cells[cell] = tile;
                cell += Rows;
                column++;
                source++;
            }
            Width = column;
            if (text[source] == 13) source++; // Windows line ending
            source++;
        }
        Show(tiles, tileFlags, palette);
    }

    private static void Show(in SpriteSheet tiles, TileFlags[] tileFlags, byte palette) {
        Vram.Copy(tiles.Tiles, VramLayout.Bg1Tiles, tiles.TilesSize);
        Vram.CopyPalette(tiles.Palette, (ushort)(palette << 4), tiles.PaletteSize);
        Bg.SetTiles(Layer.Bg1, VramLayout.Bg1Tiles);
        Bg.SetMap(Layer.Bg1, VramLayout.Bg1Map, MapSize.Size64x32);
        flags = tileFlags;
        attributes = (ushort)(palette << 10);
        changes = 0;
        for (ushort column = 0; column < 32; column++) {
            BuildColumn(column);
            UploadColumn();
        }
        columnReady = false;
        cameraColumn = 0;
        CameraX = 0;
        loaded = true;
    }

    /// <summary>Stops managing BG1.</summary>
    public static void Unload() => loaded = false;

    /// <summary>Moves the camera so that a level position is in the middle, without leaving the level.</summary>
    /// <remarks>The camera can move by up to 16 pixels per frame.</remarks>
    public static void Follow(int x) {
        int target = x - 128;
        int limit = (Width << 4) - 256;
        if (target > limit) target = limit;
        if (target < 0) target = 0;
        CameraX = (ushort)target;
        ushort column = (ushort)(CameraX >> 4);
        if (column == cameraColumn) return;
        // 32 columns fit into video memory and 17 are visible. Keep 18 ready on the right and 2 on the left.
        if (column > cameraColumn) {
            cameraColumn++;
            if (cameraColumn + 18 < Width) BuildColumn((ushort)(cameraColumn + 18));
        } else {
            cameraColumn--;
            if (cameraColumn >= 2) BuildColumn((ushort)(cameraColumn - 2));
        }
    }

    /// <summary>The tile number at a pixel position in the level.</summary>
    public static byte TileAt(short x, short y) {
        if (y < 0 || y >= 224 || x < 0 || (x >> 4) >= Width) return 0;
        return cells[(ushort)((x & 0x7F0) | (y >> 4))];
    }

    /// <summary>The flags of the tile at a pixel position. Positions left and right of the level are solid.</summary>
    public static TileFlags FlagsAt(short x, short y) {
        if (x < 0 || (x >> 4) >= Width) return TileFlags.Solid;
        if (y < 0 || y >= 224) return TileFlags.None;
        return flags[cells[(ushort)((x & 0x7F0) | (y >> 4))]];
    }

    /// <summary>Replaces the tile at a pixel position, for example to remove a collected coin. Up to 8 per frame.</summary>
    public static void SetTileAt(short x, short y, byte tile) {
        if (y < 0 || y >= 224 || x < 0 || (x >> 4) >= Width) return;
        cells[(ushort)((x & 0x7F0) | (y >> 4))] = tile;
        if (changes >= MaxChanges) return;
        changeAddress[changes] = (ushort)(ColumnAddress((ushort)(x >> 4)) + ((y >> 4) << 6));
        changeEntry[changes] = Entry(tile);
        changes++;
    }

    /// <summary>Moves the layer to the camera. <see cref="Game.Run"/> calls it after each update.</summary>
    public static void End() {
        if (loaded) Bg.Scroll(Layer.Bg1, CameraX, 0);
    }

    /// <summary>Uploads changes. Must run right after the vertical blank starts; <see cref="Game.Run"/> does it.</summary>
    public static void Flush() {
        if (!loaded) return;
        if (columnReady) {
            UploadColumn();
            columnReady = false;
        }
        for (byte i = 0; i < changes; i++) {
            ushort address = changeAddress[i];
            ushort entry = changeEntry[i];
            Vram.Write(address, entry);
            Vram.Write((ushort)(address + 1), (ushort)(entry + 1));
            Vram.Write((ushort)(address + 32), (ushort)(entry + 16));
            Vram.Write((ushort)(address + 33), (ushort)(entry + 17));
        }
        changes = 0;
    }

    // The map is two screens of 32x32 entries side by side: 16 level columns each.
    private static ushort ColumnAddress(ushort column) =>
        (ushort)(VramLayout.Bg1Map + ((column & 15) << 1) + ((column & 16) << 6));

    private static ushort Entry(byte tile) => (ushort)(((tile & 0xF8) << 2) | ((tile & 7) << 1) | attributes);

    private static void BuildColumn(ushort column) {
        ushort cell = (ushort)(column << 4);
        for (byte row = 0; row < 28; row += 2) {
            ushort entry = Entry(cells[cell]);
            leftHalf[row] = entry;
            rightHalf[row] = (ushort)(entry + 1);
            leftHalf[row + 1] = (ushort)(entry + 16);
            rightHalf[row + 1] = (ushort)(entry + 17);
            cell++;
        }
        columnAddress = ColumnAddress(column);
        columnReady = true;
    }

    private static void UploadColumn() {
        Vram.CopyColumn(leftHalf, columnAddress, 56);
        Vram.CopyColumn(rightHalf, (ushort)(columnAddress + 1), 56);
    }
}
