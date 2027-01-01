#nullable disable
using System;

namespace Snes;

/// <summary>
/// Where the engine puts things in the 32768 words of video memory. All addresses are word addresses.
/// </summary>
public static class VramLayout {
    /// <summary>Sprite tiles, 16 KB: 512 tiles of 8x8.</summary>
    public const ushort Sprites = 0x0000;
    /// <summary>Tiles of BG1, 16 KB.</summary>
    public const ushort Bg1Tiles = 0x2000;
    /// <summary>Tiles of BG2, 16 KB.</summary>
    public const ushort Bg2Tiles = 0x4000;
    /// <summary>Font, or tiles of BG3, 4 KB.</summary>
    public const ushort Font = 0x6000;
    /// <summary>Map of the text layer, or of BG3.</summary>
    public const ushort TextMap = 0x6800;
    /// <summary>Map of BG1, up to 64x32 tiles.</summary>
    public const ushort Bg1Map = 0x7000;
    /// <summary>Map of BG2, up to 64x32 tiles.</summary>
    public const ushort Bg2Map = 0x7800;
}

/// <summary>The main loop and scene switching.</summary>
/// <example>
/// A scene is a pair of static methods: one that loads it while the screen is off, one that runs 60 times per second.
/// <code>
/// static void Main() => Game.Run(Title.Start, Title.Update);
/// // later: Game.SwitchTo(Level.Start, Level.Update);
/// </code>
/// </example>
public static class Game {
    /// <summary>Frames since the current scene started.</summary>
    public static ushort Frame;

    private static Action currentStart;
    private static Action update;
    private static Action nextStart;
    private static Action nextUpdate;

    /// <summary>Runs the game, beginning with the given scene. Never returns.</summary>
    /// <param name="start">Loads graphics and resets variables. The screen is off while it runs.</param>
    /// <param name="onUpdate">Called once per frame.</param>
    public static void Run(Action start, Action onUpdate) {
        Video.ScreenOff();
        Video.Defer();
        Load(start, onUpdate);
        while (true) {
            update();
            Sprites.End();
            Tilemap.End();
            Video.WaitVBlank();
            Video.Apply();
            Tilemap.Flush();
            Frame++;
            if (nextStart != null) {
                Video.FadeOut();
                Video.ScreenOff();
                Load(nextStart, nextUpdate);
            }
        }
    }

    /// <summary>Fades out and starts another scene after the current update.</summary>
    public static void SwitchTo(Action start, Action onUpdate) {
        nextStart = start;
        nextUpdate = onUpdate;
    }

    /// <summary>Starts the current scene again.</summary>
    public static void Restart() => SwitchTo(currentStart, update);

    /// <summary>
    /// Counts from 0 to <paramref name="count"/> - 1 and starts again, for simple animations:
    /// <c>hero.Draw(x, y, Game.Cycle(4, 8))</c> shows 4 frames for 8/60 seconds each.
    /// </summary>
    public static ushort Cycle(int count, int frames) => (ushort)(Frame / (ushort)frames % (ushort)count);

    /// <summary>True once in every so many frames.</summary>
    public static bool Every(int frames) => Frame % (ushort)frames == 0;

    private static void Load(Action start, Action onUpdate) {
        nextStart = null;
        Hdma.StopAll();
        Color.Set(0, Color.Black);
        ColorMath.Disable();
        Window.Disable();
        Video.Mosaic(0, Layers.None);
        Video.ShowOnSubScreen(Layers.None);
        Bg.Scroll(Layer.Bg1, 0, 0);
        Bg.Scroll(Layer.Bg2, 0, 0);
        Bg.Scroll(Layer.Bg3, 0, 0);
        Tilemap.Unload();
        Sprites.HideAll();
        Frame = 0;
        currentStart = start;
        update = onUpdate;
        start();
        // Draw the first frame before it becomes visible.
        Pad.Forget();
        update();
        Sprites.End();
        Tilemap.End();
        Video.WaitVBlank();
        Video.Apply();
        Tilemap.Flush();
        Video.FadeIn();
    }
}
