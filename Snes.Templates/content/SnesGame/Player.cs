using Snes;

namespace GameNamespace;

/// <summary>The player walks in all directions and stays on the screen.</summary>
static class Player {
    // Positions and speeds are in 1/16 pixels, because there are no fractions: 24 is 1.5 pixels per frame.
    const short Speed = 24, Acceleration = 2;

    public static Body Body;
    static SpriteSet sheet;
    static bool left;

    /// <summary>Copies the picture to video memory. Call it while a scene starts.</summary>
    public static void Load() {
        sheet.Load(Assets.Hero);
        Body.Place(120, 104, width: 16, height: 16);
        left = false;
    }

    public static void Update() {
        int x = Pad.Horizontal(), y = Pad.Vertical(); // -1, 0 or 1
        Body.SpeedX.MoveTowards((short)(x * Speed), Acceleration);
        Body.SpeedY.MoveTowards((short)(y * Speed), Acceleration);
        if (x != 0) left = x < 0;

        // In a game with levels, Physics.Move does this and stops at walls. See also Tilemap.
        Body.X.Change(Body.SpeedX, 0, 240 << 4);
        Body.Y.Change(Body.SpeedY, 24 << 4, 208 << 4);
    }

    public static void Draw() {
        bool walks = Body.SpeedX != 0 || Body.SpeedY != 0;
        sheet.Draw(Body.PixelX, Body.PixelY, walks ? 1 + Game.Cycle(2, 7) : 0, left);
    }
}
