#nullable disable
using System;

namespace Snes;

/// <summary>Options for <see cref="Sprites.Draw"/>.</summary>
[Flags]
public enum SpriteFlags : byte {
    /// <summary>Small size, not mirrored.</summary>
    None = 0,
    /// <summary>Mirrors horizontally.</summary>
    FlipX = 1,
    /// <summary>Mirrors vertically.</summary>
    FlipY = 2,
    /// <summary>Uses the larger of the two sizes chosen in <see cref="Sprites.Setup"/>.</summary>
    Large = 4,
}

/// <summary>
/// Immediate-mode sprites: call <see cref="Draw"/> for everything that should be visible, every frame. Sprites not
/// drawn again disappear. Earlier calls are in front. The console shows up to 128 sprites, 32 per line.
/// </summary>
public static class Sprites {
    private static ushort tiles;
    [Native("rt_sprite_next")] private static ushort next;
    private static ushort previous;
    private static byte largeSize;
    private static ushort freeTile;
    private static byte freePalette;

    /// <summary>Chooses the two sprite sizes. Call it before <see cref="Load"/>.</summary>
    /// <param name="sizes">The small and the large size.</param>
    /// <param name="tilesAt">Word address of the tiles. In mode 7 use 0x4000, because the picture fills the first half.</param>
    public static void Setup(SpriteSizes sizes, ushort tilesAt = VramLayout.Sprites) {
        tiles = tilesAt;
        freeTile = 0;
        freePalette = 0;
        largeSize = sizes switch {
            SpriteSizes.Small8Large16 => 16,
            SpriteSizes.Small8Large32 or SpriteSizes.Small16Large32 => 32,
            _ => 64,
        };
        Oam.Setup(tilesAt, sizes);
    }

    /// <summary>Uploads a sprite sheet and its palette. The screen must be off.</summary>
    /// <param name="sheet">A <c>SnesSprite</c> asset.</param>
    /// <param name="palette">Sprite palette to fill, 0-7. Colour math only affects 4-7.</param>
    /// <param name="firstTile">Tile number to load at (0-511), to hold several sheets. Use multiples of 32.</param>
    public static void Load(in SpriteSheet sheet, byte palette = 0, ushort firstTile = 0) {
        Vram.Copy(sheet.Tiles, (ushort)(tiles + (firstTile << 4)), sheet.TilesSize);
        Vram.CopyPalette(sheet.Palette, (ushort)(128 + (palette << 4)), sheet.PaletteSize);
    }

    /// <summary>
    /// Uploads a sheet to the next free tiles and the next free palette. <see cref="SpriteSet.Load"/> calls this.
    /// </summary>
    internal static void Place(in SpriteSheet sheet, ref SpriteSet set) {
        set.FirstTile = freeTile;
        set.Palette = freePalette;
        set.FrameSize = sheet.FrameSize;
        set.Size = sheet.FrameSize == largeSize ? SpriteFlags.Large : SpriteFlags.None;
        Load(sheet, freePalette, freeTile);
        // 32 bytes for a tile; sheets begin at multiples of 32 tiles
        freeTile += (ushort)(((sheet.TilesSize >> 5) + 31) & ~31);
        freePalette++;
    }

    /// <summary>First tile of a 16x16 frame. Add the sheet's first tile if it is not 0.</summary>
    public static ushort Frame16(int frame) => (ushort)(((frame & 0xF8) << 2) | ((frame & 7) << 1));

    /// <summary>First tile of a 32x32 frame. Add the sheet's first tile if it is not 0.</summary>
    public static ushort Frame32(int frame) => (ushort)(((frame & 0xFC) << 4) | ((frame & 3) << 2));

    /// <summary>Draws a sprite in this frame.</summary>
    /// <param name="x">Left edge in pixels; may be partly or fully off screen.</param>
    /// <param name="y">Top edge in pixels.</param>
    /// <param name="tile">First tile, see <see cref="Frame16"/>.</param>
    /// <param name="palette">Sprite palette, 0-7.</param>
    /// <param name="flags">Mirroring and size.</param>
    /// <param name="priority">3 is in front of all layers, 2 in front of BG1 and BG2, 0 behind them.</param>
    [Native("rt_sprite_draw")] public static extern void Draw(int x, int y, ushort tile, byte palette = 0, SpriteFlags flags = SpriteFlags.None, byte priority = 2);

    /// <summary>Ends the frame and hides sprites that were not drawn. <see cref="Game.Run"/> calls this for you.</summary>
    public static void End() {
        for (ushort id = next; id < previous; id += 4) Oam.SetSize(id, 0, 1);
        previous = next;
        next = 0;
    }

    /// <summary>Hides all sprites.</summary>
    public static void HideAll() {
        Oam.Hide(0, 0);
        next = 0;
        previous = 0;
    }
}

/// <summary>
/// A loaded sprite sheet. It remembers its place in video memory, its palette and its size, so that drawing only needs a
/// position and a frame number.
/// </summary>
/// <example><code>
/// static SpriteSet hero;
/// // while the scene starts:  hero.Load(Assets.Hero);
/// // every frame:             hero.Draw(x, y, frame);
/// </code></example>
public struct SpriteSet {
    /// <summary>First tile of the sheet.</summary>
    public ushort FirstTile;
    /// <summary>Sprite palette, 0-7.</summary>
    public byte Palette;
    /// <summary>Width and height of a frame in pixels.</summary>
    public byte FrameSize;
    /// <summary><see cref="SpriteFlags.Large"/> if the frames have the larger sprite size.</summary>
    public SpriteFlags Size;

    /// <summary>
    /// Uploads a sheet behind those that are already loaded. The screen must be off. Call <see cref="Screen.Start"/> or
    /// <see cref="Sprites.Setup"/> before the first one; they free the memory of the previous scene.
    /// </summary>
    public void Load(in SpriteSheet sheet) => Sprites.Place(sheet, ref this);

    /// <summary>The tile number of a frame, for <see cref="Sprites.Draw"/>.</summary>
    public ushort Tile(int frame) => (ushort)(FirstTile + FrameSize switch {
        16 => Sprites.Frame16(frame),
        32 => Sprites.Frame32(frame),
        8 => frame,
        _ => ((frame & ~1) << 6) | ((frame & 1) << 3),
    });

    /// <summary>Draws a frame. Call it every frame, see <see cref="Sprites"/>.</summary>
    /// <param name="x">Left edge in pixels; may be partly or fully off screen.</param>
    /// <param name="y">Top edge in pixels.</param>
    /// <param name="frame">Number of the frame in the sheet.</param>
    /// <param name="flipX">Mirrors horizontally, for example to look to the left.</param>
    /// <param name="priority">3 is in front of all layers, 2 in front of BG1 and BG2, 0 behind them.</param>
    public void Draw(int x, int y, int frame = 0, bool flipX = false, byte priority = 2) =>
        Sprites.Draw(x, y, Tile(frame), Palette, flipX ? Size | SpriteFlags.FlipX : Size, priority);
}

/// <summary>Plays a range of frames in a loop.</summary>
public struct Animation {
    /// <summary>First frame.</summary>
    public byte First;
    /// <summary>Number of frames.</summary>
    public byte Count;
    /// <summary>How long each frame is shown, in 1/60 seconds.</summary>
    public byte Delay;
    private byte index;
    private byte timer;

    /// <summary>Switches to another range. Does nothing if it is already playing.</summary>
    public void Play(byte first, byte count, byte delay) {
        if (First == first && Count == count) return;
        First = first;
        Count = count;
        Delay = delay;
        index = 0;
        timer = 0;
    }

    /// <summary>Advances by one frame of time and returns the sprite frame to draw.</summary>
    public byte Tick() {
        timer++;
        if (timer >= Delay) {
            timer = 0;
            index++;
            if (index >= Count) index = 0;
        }
        return (byte)(First + index);
    }
}
