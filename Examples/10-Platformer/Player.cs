using Snes;

namespace Platformer;

/// <summary>The hero: running, jumping, and what happens when touching tiles.</summary>
static class Player {
    // Speeds are in 1/16 pixels per frame: 28 is 1.75 pixels. Negative is left or up.
    const short Acceleration = 2, MaxSpeed = 28, RunSpeed = 42;
    const short JumpSpeed = -80, ShortJumpSpeed = -24, BounceSpeed = -52, DeathJumpSpeed = -64;

    public static SpriteSet Sheet;
    public static Body Body;
    public static bool Dead;
    static bool left;
    static byte coyote; // jumping still works for a few frames after leaving an edge

    public static void Place(short x, short y) {
        // The body is narrower than the picture (16 pixels), so that the hero fits into gaps.
        Body.Place(x + 2, y, width: 12, height: 16);
        Dead = false;
        left = false;
    }

    public static void Update() {
        if (Dead) {
            // Falls through everything, without looking at the tiles.
            Body.Fall();
            Body.Y += Body.SpeedY;
            return;
        }
        Walk();
        Jump();
        Body.Fall();
        Physics.Move(ref Body); // stops at walls and floors
        TouchTiles();
        if (Body.PixelY > Video.Height) Die();
    }

    static void Walk() {
        short limit = Pad.Held(Key.Y) ? RunSpeed : MaxSpeed;
        int direction = Pad.Horizontal();
        // Speeds up towards the limit, or slows down to 0 without a direction.
        if (direction == 0) Body.SpeedX.MoveTowards(0, Acceleration);
        else {
            Body.SpeedX.MoveTowards((short)(direction < 0 ? -limit : limit), Acceleration);
            left = direction < 0;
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

    static void TouchTiles() {
        // The middle of the body decides.
        short x = (short)(Body.PixelX + 6);
        short y = (short)(Body.PixelY + 8);
        TileFlags tile = Tilemap.FlagsAt(x, y);
        if ((tile & TileFlags.Item) != 0) {
            Tilemap.SetTileAt(x, y, 0); // the coin becomes air
            Hud.AddCoin();
        }
        if ((tile & Level.Goal) != 0) Play.Win();
        // Spikes only hurt the feet.
        if ((Tilemap.FlagsAt(x, (short)(y + 6)) & TileFlags.Hazard) != 0) Die();
    }

    public static void Bounce() => Body.SpeedY = BounceSpeed;

    public static void Die() {
        if (Dead) return;
        Dead = true;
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
        Sheet.Draw(Body.PixelX - 2 - Tilemap.CameraX, Body.PixelY, frame, left);
    }
}
