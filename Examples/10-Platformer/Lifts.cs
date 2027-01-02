using Snes;

namespace Platformer;

/// <summary>A platform that moves to and fro, and takes the hero along.</summary>
struct Lift {
    const short Speed = 14;
    const ushort TurnAfter = 110;
    const byte Width = 48;

    public Body Body;
    Countdown turn;

    public void Start(short x, short y, bool vertical) {
        Body.Place(x, y, Width, 8);
        if (vertical) Body.SpeedY = -Speed;
        else Body.SpeedX = Speed;
        turn.Start(TurnAfter);
    }

    public void Update() {
        ref Body hero = ref Player.Body;
        // He stands on it if his feet are at its upper edge, before it moves. Falling makes up to 6 pixels per frame.
        bool rides = !Player.Dead && hero.SpeedY >= 0 && hero.Bottom >= Body.Y && hero.Bottom <= Body.Y + 7
            && hero.X < Body.Right && hero.Right > Body.X;

        short x = Body.StepX();
        Body.X += x;
        Body.Y += Body.StepY();
        if (turn.Tick()) {
            Body.SpeedX = (short)-Body.SpeedX;
            Body.SpeedY = (short)-Body.SpeedY;
            turn.Start(TurnAfter);
        }
        if (!rides) return;

        // Each part of a move can be used alone: this one pushes him to the side, but not into a wall.
        Level.Map.MoveX(ref hero, x);
        hero.Y = (short)(Body.Y - hero.Height);
        hero.SpeedY = 0;
        hero.Contacts |= Contact.Floor; // so he can jump
    }

    public void Draw() {
        int x = Body.X - Camera.X, y = Body.Y - Camera.Y;
        if (x <= -Width || x >= Video.Width) return; // saves the time for the parts
        for (byte i = 0; i < Width; i += 16) Lifts.Tiles.Draw(x + i, y);
    }
}

/// <summary>All lifts of the level.</summary>
static class Lifts {
    const byte Max = 6;

    public static SpriteTiles Tiles;
    static Lift[] all = new Lift[Max];
    static byte count;

    public static void Clear() => count = 0;

    public static void Add(short x, short y, bool vertical) {
        if (count < Max) all[count++].Start(x, y, vertical);
    }

    public static void Update() {
        for (byte i = 0; i < count; i++) all[i].Update();
    }

    public static void Draw() {
        for (byte i = 0; i < count; i++) all[i].Draw();
    }
}
