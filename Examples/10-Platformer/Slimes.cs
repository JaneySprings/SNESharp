using Snes;

namespace Platformer;

/// <summary>Slimes walk, and turn around at walls and edges. After a hit they lie flat on the ground for a moment.</summary>
static class Slimes {
    const short Speed = 8; // 1/16 pixels per frame

    public static SpriteSet Sheet;

    public static void Start(ref Enemy slime) => slime.Body.SpeedX = -Speed;

    public static void Defeat(ref Enemy slime) => slime.Timer.Start(30);

    public static void Update(ref Enemy slime) {
        if (slime.Defeated) {
            if (slime.Timer.Tick()) slime.Remove();
            return;
        }
        short speed = slime.Body.SpeedX; // Move sets it to 0 at a wall
        slime.Body.Fall();
        Physics.Move(ref slime.Body);
        if (slime.Body.HitWall) slime.Body.SpeedX = (short)-speed;
        else if (slime.Body.OnGround) {
            // Turns around if there is no floor below the next step.
            short ahead = (short)(slime.Body.PixelX + (speed > 0 ? 16 : -1));
            if (Tilemap.FlagsAt(ahead, (short)(slime.Body.PixelY + 16)) == TileFlags.None) slime.Body.SpeedX = (short)-speed;
        }
    }

    public static void Draw(ref Enemy slime, int x) =>
        Sheet.Draw(x, slime.Body.PixelY, slime.Defeated ? 2 : Game.Cycle(2, 16), slime.Body.SpeedX > 0);
}
