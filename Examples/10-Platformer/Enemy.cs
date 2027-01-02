using Snes;

namespace Platformer;

/// <summary>What an enemy is. Every kind has a file with its behaviour: Slimes.cs, Bats.cs.</summary>
enum EnemyKind : byte { None, Slime, Bat }

/// <summary>One enemy of any kind: its data, and what it does to itself. The array with all of them is in Enemies.cs.</summary>
/// <remarks>
/// Structs have no inheritance, so a "switch" chooses the behaviour of the kind. Methods take no space in the struct.
/// To add a kind: a value in EnemyKind, a file with its behaviour, a line in each "switch" here, and one in Enemies.LoadTiles.
/// </remarks>
struct Enemy {
    public EnemyKind Kind;  // None: this place is free
    public bool Defeated;   // cannot be touched any more, only its end is shown
    public bool Near;       // close enough to the camera to move and to be drawn
    public Body Body;
    public Countdown Timer; // slime: how long it stays flat; bat: when it turns around
    public short Home;      // bat: the height that it flies around, in pixels

    // From the level to the screen
    private int ScreenX => Body.X - Camera.X;
    private int ScreenY => Body.Y - Camera.Y;

    /// <summary>The place still has the values of the enemy that was there before, so this sets every field.</summary>
    public void Start(EnemyKind kind, short x, short y) {
        Kind = kind;
        Defeated = false;
        Near = false;
        Home = y;
        Timer.Stop();
        Body.Place(x, y, width: 16, height: 16);
        switch (kind) {
            case EnemyKind.Slime: Slimes.Start(ref this); break;
            case EnemyKind.Bat: Bats.Start(ref this); break;
        }
    }

    /// <summary>Makes the place free for another enemy.</summary>
    public void Remove() => Kind = EnemyKind.None;

    public void Update() {
        int x = ScreenX, y = ScreenY;
        Near = x > -32 && x < Video.Width + 16 && y > -48 && y < Video.Height + 16; // Draw uses it, too
        if (!Near) return;         // far away it sleeps

        switch (Kind) {
            case EnemyKind.Slime: Slimes.Update(ref this); break;
            case EnemyKind.Bat: Bats.Update(ref this); break;
        }
        if (Body.Y >= Camera.Bottom) Remove(); // fell out of the level
        else if (!Defeated && !Player.Dead && Body.Overlaps(Player.Body)) Touch();
    }

    public void Draw() {
        if (!Near) return;
        switch (Kind) {
            case EnemyKind.Slime: Slimes.Draw(ref this, ScreenX, ScreenY); break;
            case EnemyKind.Bat: Bats.Draw(ref this, ScreenX, ScreenY); break;
        }
    }

    // The hero touches this enemy. Landing on top wins, anything else loses.
    private void Touch() {
        bool above = Player.Body.CenterY < Body.Y + 4;
        if (Player.Body.SpeedY <= 0 || !above) {
            Player.Die();
            return;
        }
        Defeated = true;
        switch (Kind) {
            case EnemyKind.Slime: Slimes.Defeat(ref this); break;
            case EnemyKind.Bat: Bats.Defeat(ref this); break;
        }
        Player.Bounce();
        Audio.Play(Assets.Hit, 8);
    }
}
