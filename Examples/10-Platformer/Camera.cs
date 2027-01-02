using Snes;

namespace Platformer;

/// <summary>Decides which part of the level is visible.</summary>
/// <remarks>
/// The engine has no camera: Tilemap.ScrollTo shows any position. So the behaviour here can be changed freely. This one
/// looks ahead in the direction of the hero, and ignores small jumps.
/// </remarks>
static class Camera {
    const short LookAhead = 36;

    public static short X, Y; // the upper left corner of the screen in the level
    public static short Top, Bottom; // the limits of the area: the hills, or the cave below them
    static short ahead;

    /// <summary>Goes straight to the hero, at the start of a level or behind a door. The screen must be off.</summary>
    public static void Jump() {
        bool cave = Player.Body.Y >= Level.CaveTop;
        Top = cave ? Level.CaveTop : (short)0;
        Bottom = cave ? Level.Map.Height : Level.CaveTop;
        Scenery.Sky(cave);
        ahead = 0;
        X = TargetX();
        Y = TargetY();
        Clamp();
        Level.Map.Show(X, Y);
    }

    public static void Update() {
        // Sideways: the view slides slowly to the side that the hero looks to.
        ahead.MoveTowards(Player.LooksLeft ? (short)-LookAhead : LookAhead, 1);
        X = TargetX();

        // Up and down: follows calmly when the hero stands somewhere else, and at once before he leaves the screen.
        short y = TargetY();
        if (Player.Body.OnGround) Y.MoveTowards(y, 3);
        Y.Limit(y - 56, y + 72);

        Clamp();
        Level.Map.ScrollTo(X, Y);
        // The mountains are far away and move slower.
        Bg.Scroll(Layer.Bg2, X >> 2, Y >> 3);
    }

    static short TargetX() => (short)(Player.Body.CenterX - Video.Width / 2 + ahead);
    static short TargetY() => (short)(Player.Body.CenterY - 136);

    static void Clamp() {
        X.Limit(0, Level.Map.Width - Video.Width);
        Y.Limit(Top, Bottom - Video.Height);
    }
}
