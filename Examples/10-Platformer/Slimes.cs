using Snes;

namespace Platformer;

/// <summary>Slimes walk, also up and down slopes, and turn around at walls and edges. After a hit they lie flat on the ground for a moment.</summary>
static class Slimes {
    const short Speed = 8; // 1/16 pixels per frame

    public static SpriteTiles Tiles;

    public static void Start(ref Enemy slime) => slime.Body.SpeedX = -Speed;

    public static void Defeat(ref Enemy slime) => slime.Timer.Start(30);

    public static void Update(ref Enemy slime) {
        if (slime.Defeated) {
            if (slime.Timer.Tick()) slime.Remove();
            return;
        }
        ref Body body = ref slime.Body;
        body.SpeedY.MoveTowards(Player.MaxFall, Player.Gravity);
        Level.Map.Move(ref body);
        if (!body.OnGround) return;
        body.SpeedY = 0;

        // No floor in front of the feet? 12 pixels are enough to notice a slope.
        short ahead = body.SpeedX > 0 ? body.Right : (short)(body.X - 1);
        if (body.HitWall || Level.Map.FloorBelow(ahead, body.Bottom - 8, 20) == TileCollision.Nothing) body.SpeedX = (short)-body.SpeedX;
    }

    public static void Draw(ref Enemy slime, int x, int y) =>
        Tiles.Draw(x, y, slime.Defeated ? 2 : Game.Cycle(2, 16), slime.Body.SpeedX > 0);
}
