using Snes;

namespace GameNamespace;

/// <summary>The player walks in all directions and stays on the screen.</summary>
static class Player {
    // Speeds are in 1/16 pixels per frame, because there are no fractions: 24 is 1.5 pixels.
    const short Speed = 24, Acceleration = 2;

    public static Body Body;
    static SpriteTiles tiles;
    static bool left;

    /// <summary>Copies the picture to video memory. Call it while a scene starts.</summary>
    public static void Load() {
        tiles.Load(Assets.Hero);
        Body.Place(120, 104, width: 16, height: 16);
        left = false;
    }

    public static void Update() {
        int x = Pad.Horizontal(), y = Pad.Vertical(); // -1, 0 or 1
        Body.SpeedX.MoveTowards((short)(x * Speed), Acceleration);
        Body.SpeedY.MoveTowards((short)(y * Speed), Acceleration);
        if (x != 0) left = x < 0;

        // In a game with levels, the method Move of a Tilemap does this instead, and stops at walls and on slopes.
        Body.Move();
        Body.X.Limit(0, Video.Width - Body.Width);
        Body.Y.Limit(24, Video.Height - Body.Height); // the score is at the top
    }

    public static void Draw() {
        bool walks = Body.SpeedX != 0 || Body.SpeedY != 0;
        tiles.Draw(Body.X, Body.Y, walks ? 1 + Game.Cycle(2, 7) : 0, left);
    }
}
