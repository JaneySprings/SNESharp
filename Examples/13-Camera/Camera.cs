using System;
using Snes;

namespace CameraDemo;

enum CameraKind : byte { Linear, Follow }

/// <summary>
/// The engine has no camera. It is only a position in the world: the upper left corner of the screen. This one follows the
/// hero in one of two ways, stops at the edges of the level, and slides to the next level like in Mega Man.
/// </summary>
static class Camera {
    /// <summary>A body without a size, because it can have a speed in parts of a pixel.</summary>
    public static Body View;
    public static CameraKind Kind;
    /// <summary>True on the way to another level. The game waits.</summary>
    public static bool Slides;

    static byte level; // number in World.Levels
    static short targetX, targetY;

    public static void Update() {
        FindLevel();
        FindTarget();
        if (Slides) Slide();
        else if (Kind == CameraKind.Linear) Linear();
        else Follow();
    }

    /// <summary>Linear: always the same speed, until the hero is in the middle. Faster than the hero, it stays with them.</summary>
    static void Linear() {
        const short Speed = 4; // pixels per frame
        View.X.MoveTowards(targetX, Speed);
        View.Y.MoveTowards(targetY, Speed);
    }

    /// <summary>Following: starts gently, gets faster the further away the hero is, and slows down before it arrives.</summary>
    static void Follow() {
        // Speeds are in 1/16 pixels. So the distance in pixels, used as a speed, is 1/16 of the way in each frame.
        const short MaxSpeed = 4 * Fixed.One, Acceleration = 4;
        int speedX = Math.Clamp(targetX - View.X, -MaxSpeed, MaxSpeed);
        int speedY = Math.Clamp(targetY - View.Y, -MaxSpeed, MaxSpeed);
        View.SpeedX.MoveTowards((short)speedX, Acceleration);
        View.SpeedY.MoveTowards((short)speedY, Acceleration);
        View.Move();
    }

    /// <summary>The way from one level to the next.</summary>
    static void Slide() {
        const short Speed = 4;
        const short Margin = 20; // behind the opening in the wall
        View.X.MoveTowards(targetX, Speed);
        View.Y.MoveTowards(targetY, Speed);

        // Takes the hero along, away from the edge. Otherwise one step back would start the next slide.
        ref Level next = ref World.Levels[level];
        ref Body hero = ref Program.Hero;
        hero.X.MoveTowards((short)Math.Clamp(hero.X, next.Left + Margin, next.Right - Margin - hero.Width), 1);

        Slides = View.X != targetX || View.Y != targetY;
    }

    // The middle of the hero decides which level it is.
    static void FindLevel() {
        short x = Program.Hero.CenterX, y = Program.Hero.CenterY;
        if (World.Levels[level].Contains(x, y)) return;
        for (byte i = 0; i < World.Levels.Length; i++) {
            if (!World.Levels[i].Contains(x, y)) continue;
            level = i;
            Slides = true;
            View.Stop();
        }
    }

    // Where the camera has to be to show the hero in the middle, without leaving the level. In a level as high as the
    // screen only one Y is possible, so there it only moves sideways. In one as wide as the screen it only moves up and down.
    static void FindTarget() {
        ref Level now = ref World.Levels[level];
        targetX = (short)Math.Clamp(Program.Hero.CenterX - Video.Width / 2, now.Left, now.Right - Video.Width);
        targetY = (short)Math.Clamp(Program.Hero.CenterY - Video.Height / 2, now.Top, now.Bottom - Video.Height);
    }
}
