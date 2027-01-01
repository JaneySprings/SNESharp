using Snes;

namespace Platformer;

/// <summary>Bats fly to and fro in waves, also through walls. After a hit they fall out of the level.</summary>
static class Bats {
    const short Speed = 14;        // 1/16 pixels per frame
    const ushort TurnAfter = 110;  // frames

    public static SpriteSet Sheet;

    public static void Start(ref Enemy bat) {
        bat.Body.SpeedX = -Speed;
        bat.Timer.Start(TurnAfter);
    }

    public static void Defeat(ref Enemy bat) => bat.Body.SpeedY = 0;

    public static void Update(ref Enemy bat) {
        if (bat.Defeated) {
            bat.Body.Fall();
            bat.Body.Y += bat.Body.SpeedY;
            return; // Enemy.Update removes it below the screen
        }
        bat.Body.X += bat.Body.SpeedX;
        // An angle is a byte, and 256 steps are a full turn: one wave takes 64 frames.
        bat.Body.Y = Fixed.FromPixels(bat.Home + Fixed.CircleY(14, (byte)(Game.Frame << 2)));
        if (bat.Timer.Tick()) {
            bat.Body.SpeedX = (short)-bat.Body.SpeedX;
            bat.Timer.Start(TurnAfter);
        }
    }

    public static void Draw(ref Enemy bat, int x) =>
        Sheet.Draw(x, bat.Body.PixelY, bat.Defeated ? 2 : Game.Cycle(2, 6), bat.Body.SpeedX > 0);
}
