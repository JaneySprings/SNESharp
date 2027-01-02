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
/// <remarks>
/// <see cref="Run"/> is made of the other public methods of the SDK. If a game needs another order, write a loop of your
/// own: <c>while (true) { Update(); Game.NextFrame(); }</c>
/// </remarks>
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

    /// <summary>
    /// Hides the old scene before the next one loads. At first it fades to black. Assign a method of your own, or
    /// <c>null</c> for a hard cut. It may take as many frames as it likes, see <see cref="Hold"/>.
    /// </summary>
    public static Action Leave = FadeOut;

    /// <summary>
    /// Shows a scene whose first frame is ready. The screen is still off: call <see cref="Video.ScreenOn"/> or
    /// <see cref="Video.FadeIn"/>. At first it fades in. With <c>null</c>, the scene is there at once.
    /// </summary>
    public static Action Enter = FadeIn;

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
            NextFrame();
            if (nextStart != null) {
                Leave?.Invoke();
                Video.ScreenOff();
                Load(nextStart, nextUpdate);
            }
        }
    }

    /// <summary>Starts another scene after the current update.</summary>
    public static void SwitchTo(Action start, Action onUpdate) {
        nextStart = start;
        nextUpdate = onUpdate;
    }

    /// <summary>Starts the current scene again.</summary>
    public static void Restart() => SwitchTo(currentStart, update);

    /// <summary>Ends a frame: shows the sprites that were drawn, waits for the next picture and makes all changes that wait for it.</summary>
    public static void NextFrame() {
        Sprites.End();
        Hold();
        Frame++;
    }

    /// <summary>
    /// Waits for the next picture like <see cref="NextFrame"/>, but keeps the sprites. For effects while the game stands
    /// still, such as transitions.
    /// </summary>
    public static void Hold() {
        Video.WaitVBlank();
        Video.Apply();
        VramQueue.Flush();
    }

    /// <summary>
    /// Counts from 0 to <paramref name="count"/> - 1 and starts again, for simple animations:
    /// <c>hero.Draw(x, y, Game.Cycle(4, 8))</c> shows 4 frames for 8/60 seconds each.
    /// </summary>
    public static ushort Cycle(int count, int frames) => (ushort)(Frame / (ushort)frames % (ushort)count);

    /// <summary>True once in every so many frames.</summary>
    public static bool Every(int frames) => Frame % (ushort)frames == 0;

    private static void FadeOut() => Video.FadeOut();
    private static void FadeIn() => Video.FadeIn();

    private static void Load(Action start, Action onUpdate) {
        nextStart = null;
        Screen.Reset();
        Frame = 0;
        currentStart = start;
        update = onUpdate;
        start();
        // Draw the first frame before it becomes visible.
        Pad.Forget();
        update();
        VramQueue.FlushAll();
        NextFrame();
        if (Enter == null) Video.ScreenOn();
        else Enter();
    }
}
