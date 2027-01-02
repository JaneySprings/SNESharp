using System;
using System.ComponentModel;

namespace Snes;

/// <summary>
/// Binds a C# member to C code. Use it to call any PVSnesLib function or your own C/assembly code:
/// <code>[Native("bgSetScroll")] static extern void Scroll(byte bg, ushort x, ushort y);</code>
/// A plain name becomes a call with the arguments in order. Text containing <c>{0}</c>, <c>{1}</c>… is a C expression
/// template; <c>{T0}</c> is the first generic type argument.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Field | AttributeTargets.Property)]
public sealed class NativeAttribute(string code) : Attribute {
    /// <summary>The C symbol or expression template.</summary>
    public string Code { get; } = code;
}

/// <summary>Maps a C# struct onto an existing C type instead of emitting a new one.</summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class NativeTypeAttribute(string code) : Attribute {
    /// <summary>The C type name.</summary>
    public string Code { get; } = code;
}

/// <summary>A part of the console's 128 KB of work RAM. Stack and library use the remaining 20 KB.</summary>
public enum RamArea : byte {
    /// <summary>44 KB, in pieces of 24 KB and 20 KB. All variables are here as long as they fit.</summary>
    Fast,
    /// <summary>64 KB for large arrays. Single variables are slightly slower to reach, array elements with a calculated index are not.</summary>
    Large,
}

/// <summary>
/// Decides where a static field is in RAM: <code>[Ram(RamArea.Large)] static byte[] map = new byte[0x4000];</code>
/// Without it, a field is in <see cref="RamArea.Fast"/>. If that is full, the build moves the largest fields without this
/// attribute to <see cref="RamArea.Large"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RamAttribute(RamArea area) : Attribute {
    /// <summary>The part of the memory.</summary>
    public RamArea Area { get; } = area;
}

/// <summary>Marks a string parameter that is expanded to a printf format, so <c>$"SCORE {score:D5}"</c> works.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class FormatAttribute : Attribute;

/// <summary>Carries the generated C program from the Roslyn plugin to <c>snesc</c>. Not for direct use.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SnesProgramAttribute(string source) : Attribute {
    /// <summary>The generated C source.</summary>
    public string Source { get; } = source;
}

/// <summary>
/// A pointer to bytes in cartridge ROM or work RAM. Arrays convert to it implicitly:
/// <c>Vram.Copy(myBytes, 0x2000, 64)</c>.
/// </summary>
[NativeType("u8 *")]
public readonly struct RomData {
    /// <summary>Takes the address of a byte array.</summary>
    [Native("((u8 *)({0}))")] public static extern implicit operator RomData(byte[] data);
    /// <summary>Takes the address of an sbyte array.</summary>
    [Native("((u8 *)({0}))")] public static extern implicit operator RomData(sbyte[] data);
    /// <summary>Takes the address of a ushort array.</summary>
    [Native("((u8 *)({0}))")] public static extern implicit operator RomData(ushort[] data);
    /// <summary>Takes the address of a short array.</summary>
    [Native("((u8 *)({0}))")] public static extern implicit operator RomData(short[] data);
    /// <summary>Advances the pointer by a number of bytes.</summary>
    [Native("({0} + {1})")] public static extern RomData operator +(RomData data, ushort bytes);
    /// <summary>Reads the byte at an offset.</summary>
    [Native("({this}[{0}])")] public extern byte this[int offset] { get; }
}

/// <summary>A song made from a <c>SnesMusic</c> item (.it module or .spc file). Play it with <c>Audio.PlayMusic</c>.</summary>
public enum Music : ushort;

/// <summary>A sound effect made from a <c>SnesSound</c> item (.wav file). Play it with <c>Audio.Play</c>.</summary>
public enum Sound : ushort;

/// <summary>A converted picture: 8x8 tiles, the tile map that places them, and the palette. From a <c>SnesBackground</c> item.</summary>
public struct Background {
    /// <summary>Tile graphics.</summary>
    public RomData Tiles;
    /// <summary>Second part of the tile graphics, when they exceed one 32 KB ROM bank.</summary>
    public RomData Tiles2;
    /// <summary>Tile map.</summary>
    public RomData Map;
    /// <summary>Palette, 2 bytes per colour.</summary>
    public RomData Palette;
    /// <summary>Size of <see cref="Tiles"/> in bytes.</summary>
    public ushort TilesSize;
    /// <summary>Size of <see cref="Tiles2"/> in bytes, usually 0.</summary>
    public ushort Tiles2Size;
    /// <summary>Size of <see cref="Map"/> in bytes.</summary>
    public ushort MapSize;
    /// <summary>Size of <see cref="Palette"/> in bytes.</summary>
    public ushort PaletteSize;
    /// <summary>First colour index (0-255) the palette belongs at.</summary>
    public ushort PaletteStart;
    /// <summary>Shape of the map (32x32, 64x32…).</summary>
    public MapSize MapShape;
    /// <summary>Padding.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)] public byte Reserved;
}

/// <summary>A sheet of equally sized frames sharing one 16-colour palette. From a <c>SnesSprite</c> item.</summary>
public struct SpriteSheet {
    /// <summary>Tile graphics, laid out 16 tiles per row as the sprite hardware expects.</summary>
    public RomData Tiles;
    /// <summary>Palette, 2 bytes per colour.</summary>
    public RomData Palette;
    /// <summary>Size of <see cref="Tiles"/> in bytes.</summary>
    public ushort TilesSize;
    /// <summary>Size of <see cref="Palette"/> in bytes.</summary>
    public ushort PaletteSize;
    /// <summary>Width and height of a frame in pixels: 8, 16, 32 or 64.</summary>
    public byte FrameSize;
    /// <summary>Number of frames in the sheet.</summary>
    public byte FrameCount;
}

/// <summary>Small pictures of 8x8 pixels for the text layer, such as hearts and frames. From a <c>SnesTiles</c> item. Draw them with a <c>TileSet</c>.</summary>
public struct TileSheet {
    /// <summary>Tile graphics with 4 colours, without duplicates.</summary>
    public RomData Tiles;
    /// <summary>For each tile of the picture 2 bytes: where its graphics are, its palette and its mirroring.</summary>
    public RomData Entries;
    /// <summary>1 to 3 palettes of 4 colours.</summary>
    public RomData Palette;
    /// <summary>Size of <see cref="Tiles"/> in bytes.</summary>
    public ushort TilesSize;
    /// <summary>Size of <see cref="Palette"/> in bytes.</summary>
    public ushort PaletteSize;
    /// <summary>First colour number that <see cref="Palette"/> is made for.</summary>
    public byte PaletteStart;
    /// <summary>Width of the picture in tiles.</summary>
    public byte Columns;
}

/// <summary>96 characters of 8x8 pixels for <c>Text.Start</c>. From a <c>SnesFont</c> item.</summary>
public struct Font {
    /// <summary>Tiles for layers with 4 colours.</summary>
    public RomData Tiles4;
    /// <summary>Tiles for layers with 16 colours.</summary>
    public RomData Tiles16;
    /// <summary>Four colours: transparent, then the picture's colours from bright to dark.</summary>
    public RomData Palette;
}

/// <summary>A picture for <see cref="Mode7"/>: up to 256 unique tiles in a 128x128 map (1024x1024 pixels).</summary>
public struct Mode7Image {
    /// <summary>Tile graphics, one byte per pixel.</summary>
    public RomData Tiles;
    /// <summary>Tile map, 16384 bytes.</summary>
    public RomData Map;
    /// <summary>Palette, 2 bytes per colour.</summary>
    public RomData Palette;
    /// <summary>Size of <see cref="Tiles"/> in bytes.</summary>
    public ushort TilesSize;
    /// <summary>Size of <see cref="Palette"/> in bytes.</summary>
    public ushort PaletteSize;
}
