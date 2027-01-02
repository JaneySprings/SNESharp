using Snes;

namespace Platformer;

/// <summary>The hero: running, jumping, and what happens when touching tiles.</summary>
static class Player {
    // Speeds are in 1/16 pixels per frame: 28 is 1.75 pixels. Negative is left or up.
    const short Acceleration = 2, MaxSpeed = 28, RunSpeed = 42;
    const short JumpSpeed = -80, ShortJumpSpeed = -24, BounceSpeed = -52, DeathJumpSpeed = -64;
    public const short Gravity = 4, MaxFall = 96;

    public static SpriteTiles Tiles;
    public static Body Body;
    public static bool Dead, LooksLeft;
    static byte coyote; // jumping still works for a few frames after leaving an edge

    public static void Place(short x, short y) {
        // The body is narrower than the picture (16 pixels), so that the hero fits into gaps.
        Body.Place(x + 2, y, width: 12, height: 16);
        Dead = false;
        LooksLeft = false;
    }

    public static void Update() {
        Body.SpeedY.MoveTowards(MaxFall, Gravity);
        if (Dead) {
            Body.Move(); // falls through everything, without looking at the tiles
            return;
        }
        if (Pad.Pressed(Key.Up) && Body.OnGround) Doors.Enter();
        Walk();
        Jump();

        Level.Map.Move(ref Body);
        // The engine only tells what the body touches. What follows from that is decided here.
        if (Body.HitWall) Body.SpeedX = 0;
        if (Body.HitCeiling) {
            Body.SpeedY = 0;
            Bump();
        }
        if (Body.OnGround) Body.SpeedY = 0;
        Body.X.Limit(0, Level.Map.Width - Body.Width);

        TouchTiles();
        if (Body.Bottom >= Camera.Bottom) Die();
    }

    static void Walk() {
        short limit = Pad.Held(Key.Y) ? RunSpeed : MaxSpeed;
        int direction = Pad.Horizontal();
        // Speeds up towards the limit, or slows down to 0 without a direction.
        if (direction == 0) Body.SpeedX.MoveTowards(0, Acceleration);
        else {
            Body.SpeedX.MoveTowards((short)(direction < 0 ? -limit : limit), Acceleration);
            LooksLeft = direction < 0;
        }
    }

    static void Jump() {
        if (Body.OnGround) coyote = 6;
        else if (coyote > 0) coyote--;
        if (Pad.Pressed(Key.B) && coyote > 0) {
            Body.SpeedY = JumpSpeed;
            coyote = 0;
            Audio.Play(Assets.Jump, 8);
        }
        // Letting go of the button early makes a smaller jump.
        if (!Pad.Held(Key.B) && Body.SpeedY < ShortJumpSpeed) Body.SpeedY = ShortJumpSpeed;
    }

    // The head hits a block. The middle decides, so that only one block reacts.
    static void Bump() {
        short x = Body.CenterX, y = (short)(Body.Y - 1);
        if (Level.Map.TileAt(x, y) != (byte)Tile.Question) return;
        Level.Map.SetTile(x, y, (byte)Tile.UsedBlock);
        Hud.AddCoin();
    }

    static void TouchTiles() {
        short x = Body.CenterX, y = Body.CenterY;
        bool reads = false;
        switch ((Tile)Level.Map.TileAt(x, y)) {
            case Tile.Coin:
                Level.Map.SetTile(x, y, (byte)Tile.Air);
                Hud.AddCoin();
                break;
            case Tile.Pole:
            case Tile.Flag:
                Play.Win();
                break;
            case Tile.Sign:
                reads = true;
                break;
        }
        Hud.ShowHint(reads);
        // Spikes only hurt the feet.
        if (Level.Map.TileAt(x, y + 6) == (byte)Tile.Spikes) Die();
    }

    public static void Bounce() => Body.SpeedY = BounceSpeed;

    public static void Die() {
        if (Dead) return;
        Dead = true;
        Body.Stop();
        Body.SpeedY = DeathJumpSpeed;
        Audio.Play(Assets.Hit);
        Play.Lose();
    }

    public static void Draw() {
        int frame;
        if (Dead) frame = 6;
        else if (!Body.OnGround) frame = Body.SpeedY < 0 ? 4 : 5; // jumping, falling
        else if (Body.SpeedX != 0) frame = 1 + Game.Cycle(2, 7);  // walking
        else frame = 0;
        // Level position minus camera position is the screen position. The picture begins 2 pixels left of the body.
        Tiles.Draw(Body.X - 2 - Camera.X, Body.Y - Camera.Y, frame, LooksLeft);
    }
}
