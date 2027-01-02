using System;

namespace Snes;

/// <summary>Background modes of the picture processor. Each trades layers against colours.</summary>
public enum BgMode : byte {
    /// <summary>Four layers with 4 colours per tile.</summary>
    Mode0 = 0,
    /// <summary>Two 16-colour layers plus one 4-colour layer, normally used for the HUD. The usual choice for games.</summary>
    Mode1 = 1,
    /// <summary>Two 16-colour layers with per-column scrolling (offset-per-tile).</summary>
    Mode2 = 2,
    /// <summary>One 256-colour layer and one 16-colour layer.</summary>
    Mode3 = 3,
    /// <summary>One 256-colour and one 4-colour layer with per-column scrolling.</summary>
    Mode4 = 4,
    /// <summary>512-pixel-wide mode: one 16-colour and one 4-colour layer.</summary>
    Mode5 = 5,
    /// <summary>512-pixel-wide mode with one 16-colour layer and per-column scrolling.</summary>
    Mode6 = 6,
    /// <summary>One layer that can be rotated and scaled. Start it with <see cref="Mode7"/>.</summary>
    Mode7 = 7,
}

/// <summary>Extra switches for <see cref="Video.SetMode"/>.</summary>
[Flags]
public enum BgModeOptions : byte {
    /// <summary>8x8 tiles everywhere, normal priorities.</summary>
    None = 0,
    /// <summary>In mode 1, draws high-priority BG3 tiles above everything. Use it for a HUD.</summary>
    Bg3OnTop = 1 << 3,
    /// <summary>BG1 uses 16x16 tiles.</summary>
    Bg1Large = 1 << 4,
    /// <summary>BG2 uses 16x16 tiles.</summary>
    Bg2Large = 1 << 5,
    /// <summary>BG3 uses 16x16 tiles.</summary>
    Bg3Large = 1 << 6,
    /// <summary>BG4 uses 16x16 tiles.</summary>
    Bg4Large = 1 << 7,
}

/// <summary>A background layer number.</summary>
public enum Layer : byte {
    /// <summary>Background 1.</summary>
    Bg1 = 0,
    /// <summary>Background 2.</summary>
    Bg2 = 1,
    /// <summary>Background 3.</summary>
    Bg3 = 2,
    /// <summary>Background 4 (mode 0 only).</summary>
    Bg4 = 3,
}

/// <summary>A set of layers, for calls that affect several at once.</summary>
[Flags]
public enum Layers : byte {
    /// <summary>No layers.</summary>
    None = 0,
    /// <summary>Background 1.</summary>
    Bg1 = 1 << 0,
    /// <summary>Background 2.</summary>
    Bg2 = 1 << 1,
    /// <summary>Background 3.</summary>
    Bg3 = 1 << 2,
    /// <summary>Background 4.</summary>
    Bg4 = 1 << 3,
    /// <summary>Sprites. Colour math only affects sprites that use palettes 4-7.</summary>
    Sprites = 1 << 4,
    /// <summary>The backdrop colour behind everything. Only meaningful for <see cref="ColorMath"/>.</summary>
    Backdrop = 1 << 5,
}

/// <summary>Shape of a background map, in 8x8 tiles.</summary>
public enum MapSize : byte {
    /// <summary>256x256 pixels, 2 KB.</summary>
    Size32x32 = 0,
    /// <summary>512x256 pixels, 4 KB.</summary>
    Size64x32 = 1,
    /// <summary>256x512 pixels, 4 KB.</summary>
    Size32x64 = 2,
    /// <summary>512x512 pixels, 8 KB.</summary>
    Size64x64 = 3,
}

/// <summary>Screen control: modes, brightness, fades and frame timing.</summary>
public static class Video {
    /// <summary>Visible width in pixels.</summary>
    public const int Width = 256;
    /// <summary>Visible height in pixels.</summary>
    public const int Height = 224;

    /// <summary>Frames since power-on. Wraps to 0 after 65535.</summary>
    [Native("snes_vblank_count")] public static ushort FrameCount;
    /// <summary>50 on PAL consoles, 60 on NTSC consoles.</summary>
    [Native("snes_fps")] public static readonly byte FramesPerSecond;

    /// <summary>Selects the background mode and shows all layers the mode has, plus sprites.</summary>
    /// <param name="mode">The background mode. For mode 7 use <see cref="Mode7"/>.</param>
    /// <param name="options">Tile sizes and BG3 priority.</param>
    [Native("rt_set_mode")] public static extern void SetMode(BgMode mode, BgModeOptions options = BgModeOptions.None);

    /// <summary>Turns the picture on at full brightness, after waiting for the next frame.</summary>
    [Native("setScreenOn")] public static extern void ScreenOn();
    /// <summary>Blanks the picture ("forced blank"). Large uploads to video memory must happen while it is off.</summary>
    [Native("setScreenOff")] public static extern void ScreenOff();
    /// <summary>Sets the brightness: 0 is black, 15 is full.</summary>
    [Native("setBrightness")] public static extern void SetBrightness(int level);

    /// <summary>Fades from black to full brightness. Returns when the fade is finished.</summary>
    /// <param name="framesPerStep">Frames between the 15 brightness steps.</param>
    [Native("setFadeEffectEx(2, {0})")] public static extern void FadeIn(byte framesPerStep = 1);
    /// <summary>Fades to black. Returns when the fade is finished.</summary>
    /// <param name="framesPerStep">Frames between the 15 brightness steps.</param>
    [Native("setFadeEffectEx(1, {0})")] public static extern void FadeOut(byte framesPerStep = 1);

    /// <summary>
    /// Waits for the vertical blank, the pause between two frames. Call it once per game loop. Just after it returns is
    /// the time for small video memory updates. Sprites, text and controllers are handled automatically at this point.
    /// </summary>
    [Native("rt_wait_vblank")] public static extern void WaitVBlank();
    /// <summary>
    /// From now on, <see cref="Bg.Scroll"/>, <see cref="Mode7"/> and <see cref="Hdma"/> wait for <see cref="Apply"/>.
    /// Changes in the middle of a picture would show wrong lines. <c>Game.Run</c> does this for you.
    /// </summary>
    [Native("rt_defer")] public static extern void Defer();
    /// <summary>Makes the changes that wait since <see cref="Defer"/>. Call it right after <see cref="WaitVBlank"/>.</summary>
    [Native("rt_apply")] public static extern void Apply();
    /// <summary>Waits for a number of frames.</summary>
    [Native("WaitNVBlank")] public static extern void Wait(ushort frames);

    /// <summary>
    /// Calls a static method at the start of every vertical blank, even when the game loop is late. Keep it very short.
    /// Pass <c>null</c> to remove it.
    /// </summary>
    [Native("rt_on_vblank")] public static extern void OnVBlank(Action handler);

    /// <summary>Chooses the layers that are drawn.</summary>
    [Native("rt_main_screen")] public static extern void Show(Layers layers);
    /// <summary>Chooses the layers on the hidden "sub screen", which <see cref="ColorMath"/> blends with the main one.</summary>
    [Native("rt_sub_screen")] public static extern void ShowOnSubScreen(Layers layers);

    /// <summary>Draws layers in blocks of (size + 1) pixels. Size 0 turns the effect off, 15 is the coarsest.</summary>
    [Native("(REG_MOSAIC = (u8)((({0}) << 4) | ({1})))")] public static extern void Mosaic(int size, Layers layers);
}

/// <summary>Colours in the console's 15-bit format.</summary>
public static class Color {
    /// <summary>Black.</summary>
    public const ushort Black = 0;
    /// <summary>White.</summary>
    public const ushort White = 0x7FFF;
    /// <summary>Makes a colour from 5-bit components, each 0-31.</summary>
    [Native("((u16)(({0}) | (({1}) << 5) | (({2}) << 10)))")] public static extern ushort Rgb(int red, int green, int blue);

    /// <summary>Changes one of the 256 palette colours. Call it during vertical blank or with the screen off.</summary>
    /// <param name="index">0 is the backdrop, 0-127 are for backgrounds, 128-255 for sprites.</param>
    /// <param name="color">A value from <see cref="Rgb"/>.</param>
    [Native("rt_set_color")] public static extern void Set(byte index, ushort color);
    /// <summary>Reads one of the 256 palette colours. Call it during vertical blank or with the screen off.</summary>
    [Native("rt_get_color")] public static extern ushort Get(byte index);
}

/// <summary>Background layers: video memory addresses, scrolling and visibility.</summary>
/// <remarks>Most games call <c>Backgrounds.Load</c> from the engine, which uses these.</remarks>
public static class Bg {
    /// <summary>Scrolls a layer. The position wraps around at the edges of the map.</summary>
    [Native("rt_scroll")] public static extern void Scroll(Layer layer, int x, int y = 0);
    /// <summary>Shows a layer.</summary>
    [Native("bgSetEnable")] public static extern void Show(Layer layer);
    /// <summary>Hides a layer.</summary>
    [Native("bgSetDisable")] public static extern void Hide(Layer layer);
    /// <summary>Tells a layer where its tiles are. The word address must be a multiple of 0x1000.</summary>
    [Native("rt_bg_tiles")] public static extern void SetTiles(Layer layer, ushort address);
    /// <summary>Tells a layer where its map is. The word address must be a multiple of 0x400.</summary>
    [Native("bgSetMapPtr")] public static extern void SetMap(Layer layer, ushort address, MapSize size);
    /// <summary>Chooses between tiles of 16x16 and 8x8 pixels for a layer. <see cref="Video.SetMode"/> sets it for all layers.</summary>
    [Native("rt_large_tiles")] public static extern void UseLargeTiles(Layer layer, bool large);
}

/// <summary>
/// Transfers to video memory (64 KB, addressed as 32768 words). Only effective during vertical blank (up to about 4 KB
/// per frame) or while the screen is off.
/// </summary>
public static class Vram {
    /// <summary>Copies bytes into video memory.</summary>
    /// <param name="source">An array or an asset field.</param>
    /// <param name="address">Destination word address, 0x0000-0x7FFF.</param>
    /// <param name="bytes">Number of bytes.</param>
    [Native("dmaCopyVram")] public static extern void Copy(RomData source, ushort address, ushort bytes);
    /// <summary>Copies words into a vertical strip of a tile map: each word goes 32 words after the previous one.</summary>
    [Native("dmaCopyVram7({0}, {1}, {2}, 0x81, 0x1801)")] public static extern void CopyColumn(RomData source, ushort address, ushort bytes);
    /// <summary>Copies colours into palette memory.</summary>
    /// <param name="source">Colours, 2 bytes each.</param>
    /// <param name="firstColor">First colour index to replace.</param>
    /// <param name="bytes">Number of bytes.</param>
    [Native("dmaCopyCGram")] public static extern void CopyPalette(RomData source, ushort firstColor, ushort bytes);
    /// <summary>Writes one word, for example one map entry.</summary>
    [Native("rt_vram_write")] public static extern void Write(ushort address, ushort value);
    /// <summary>Clears all video memory. The screen must be off.</summary>
    [Native("dmaClearVram")] public static extern void Clear();
}

/// <summary>What <see cref="ColorMath"/> blends the main screen with.</summary>
public enum BlendWith : byte {
    /// <summary>One colour set by <see cref="ColorMath.FixedColor"/>. Good for tints and flashes.</summary>
    FixedColor = 0,
    /// <summary>The layers chosen with <see cref="Video.ShowOnSubScreen"/>. Gives transparency.</summary>
    SubScreen = 2,
}

/// <summary>The blending formula.</summary>
public enum BlendMode : byte {
    /// <summary>Adds the colours: light, fire, glow.</summary>
    Add = 0x00,
    /// <summary>Averages the colours: 50% transparency.</summary>
    Average = 0x40,
    /// <summary>Subtracts the colours: shadow, night.</summary>
    Subtract = 0x80,
    /// <summary>Subtracts, then halves.</summary>
    SubtractHalf = 0xC0,
}

/// <summary>Hardware colour blending: transparency, tinting, shadows.</summary>
public static class ColorMath {
    /// <summary>Starts blending on the given main-screen layers.</summary>
    [Native("rt_color_math({0}, (u8)(({1}) | ({2})))")] public static extern void Enable(BlendWith with, BlendMode mode, Layers layers);
    /// <summary>Stops all blending.</summary>
    [Native("rt_color_math(0x30, 0)")] public static extern void Disable();
    /// <summary>Sets the colour for <see cref="BlendWith.FixedColor"/>. Components are 0-31.</summary>
    [Native("rt_fixed_color")] public static extern void FixedColor(int red, int green, int blue);
}

/// <summary>Hardware window 1: a horizontal span that hides layers. Change the span per line with <see cref="Hdma"/>.</summary>
public static class Window {
    /// <summary>Sets the span, from the left to the right pixel inclusive. If left is greater than right it is empty.</summary>
    [Native("rt_window_range")] public static extern void Range(byte left, byte right);
    /// <summary>Hides the layers inside the span.</summary>
    [Native("rt_window_mask({0}, 0x22)")] public static extern void HideInside(Layers layers);
    /// <summary>Hides the layers outside the span, so they only show through the window.</summary>
    [Native("rt_window_mask({0}, 0x33)")] public static extern void HideOutside(Layers layers);
    /// <summary>
    /// Makes everything outside the span black, also the backdrop and its gradient. Good for transitions. Until
    /// <see cref="Disable"/> it can be combined with <see cref="ColorMath"/>, but not with the other methods here.
    /// </summary>
    [Native("rt_window_black")] public static extern void BlackOutside();
    /// <summary>Turns the window off.</summary>
    [Native("rt_window_mask(0, 0)")] public static extern void Disable();
}

/// <summary>The rotating, scaling layer of background mode 7.</summary>
public static class Mode7 {
    /// <summary>Uploads a picture and its palette. The screen must be off.</summary>
    [Native("rt_mode7_load")] public static extern void Load(in Mode7Image image);
    /// <summary>Switches to mode 7 and resets the view.</summary>
    /// <param name="wrap">True to repeat the picture forever, false for transparency outside it.</param>
    [Native("setMode7(({0}) ? 0x00 : 0x80)")] public static extern void Start(bool wrap = true);
    /// <summary>Rotates and scales around the view centre.</summary>
    /// <param name="angle">0-255 is a full turn.</param>
    /// <param name="scale">0x100 is the original size, 0x80 is twice as large, 0x200 half as large.</param>
    [Native("rt_mode7_transform")] public static extern void Transform(byte angle, ushort scale);
    /// <summary>Moves the view so that this picture pixel is in the middle of the screen.</summary>
    [Native("rt_mode7_look_at")] public static extern void LookAt(int x, int y);
}

/// <summary>How many bytes HDMA writes per scanline, and to which registers.</summary>
public enum HdmaMode : byte {
    /// <summary>One byte to one register.</summary>
    One = 0,
    /// <summary>Two bytes to two neighbouring registers, for example both window edges.</summary>
    TwoRegisters = 1,
    /// <summary>Two bytes to the same register, for example a scroll position.</summary>
    OneTwice = 2,
    /// <summary>Two registers, two bytes each: a palette index and a colour, or horizontal and vertical scroll.</summary>
    TwoTwice = 3,
}

/// <summary>
/// HDMA changes video registers while the picture is being drawn, line by line. That is how gradients, waves, split
/// scrolling and shaped windows are made.
/// </summary>
/// <remarks>
/// A table is a list of entries: a line count (1-127) followed by the data to write; 0 ends the table.
/// Adding 0x80 to the count means "new data on each of the next lines".
/// </remarks>
public static class Hdma {
    /// <summary>Starts a channel. It repeats every frame until <see cref="Stop"/>.</summary>
    /// <param name="channel">1-6. Channels 0 and 7 are used by the library.</param>
    /// <param name="mode">Bytes per line.</param>
    /// <param name="register">Low byte of the register address, for example <c>0x0D</c> for BG1 horizontal scroll (0x210D).</param>
    /// <param name="table">The table. A table in RAM can be changed while it is in use.</param>
    [Native("rt_hdma_start")] public static extern void Start(byte channel, HdmaMode mode, byte register, RomData table);
    /// <summary>Stops a channel.</summary>
    [Native("rt_hdma_stop")] public static extern void Stop(byte channel);
    /// <summary>Stops all channels.</summary>
    [Native("rt_hdma_stop_all")] public static extern void StopAll();
}

/// <summary>Direct access to the most used hardware registers, for things the library does not cover.</summary>
public static class Reg {
#pragma warning disable CS1591
    [Native("REG_INIDISP")] public static byte INIDISP;
    [Native("REG_OBSEL")] public static byte OBSEL;
    [Native("REG_BGMODE")] public static byte BGMODE;
    [Native("REG_MOSAIC")] public static byte MOSAIC;
    [Native("REG_BG1HOFS")] public static byte BG1HOFS;
    [Native("REG_BG1VOFS")] public static byte BG1VOFS;
    [Native("REG_BG2HOFS")] public static byte BG2HOFS;
    [Native("REG_BG2VOFS")] public static byte BG2VOFS;
    [Native("REG_BG3HOFS")] public static byte BG3HOFS;
    [Native("REG_BG3VOFS")] public static byte BG3VOFS;
    [Native("REG_VMAIN")] public static byte VMAIN;
    [Native("REG_VMADDLH")] public static ushort VMADD;
    [Native("REG_VMDATALH")] public static ushort VMDATA;
    [Native("REG_M7SEL")] public static byte M7SEL;
    [Native("REG_CGADD")] public static byte CGADD;
    [Native("REG_W12SEL")] public static byte W12SEL;
    [Native("REG_W34SEL")] public static byte W34SEL;
    [Native("REG_WOBJSEL")] public static byte WOBJSEL;
    [Native("REG_WH0")] public static byte WH0;
    [Native("REG_WH1")] public static byte WH1;
    [Native("REG_TM")] public static byte TM;
    [Native("REG_TS")] public static byte TS;
    [Native("REG_TMW")] public static byte TMW;
    [Native("REG_CGWSEL")] public static byte CGWSEL;
    [Native("REG_CGADSUB")] public static byte CGADSUB;
    [Native("REG_COLDATA")] public static byte COLDATA;
    [Native("REG_HDMAEN")] public static byte HDMAEN;
#pragma warning restore CS1591
}
