/// <summary>What an enemy is. Every kind has a file with its behaviour: Slimes.cs, Bats.cs.</summary>
enum EnemyKind : byte { None, Slime, Bat }

/// <summary>One enemy of any kind.</summary>
struct Enemy {
    public EnemyKind Kind;  // None: this place is free
    public bool Defeated;   // cannot be touched any more, only its end is shown
    public bool Near;       // close enough to the camera to move and to be drawn
    public Body Body;
    public Countdown Timer; // slime: how long it stays flat; bat: when it turns around
    public short Home;      // bat: the height that it flies around, in pixels
}

/// <summary>All enemies of the level, and what the kinds have in common.</summary>
/// <remarks>
/// There is no "new" and no garbage collector while the game runs. An array is memory that is reserved when the ROM is
/// built, and it stays reserved for the whole game. So all kinds of enemies share one array instead of having one each:
/// its size depends on how many enemies a level has, not on how many kinds the game has. Level 1 fills it mostly with
/// slimes, level 2 mostly with bats.
///
/// Share memory between things that are used in the same way, like here. Things of another nature (bullets, particles) are
/// better off with a struct and an array of their own. To add a kind: a value in EnemyKind, a file with its behaviour, and
/// a line in LoadSheets, Add, Update, Draw and Touch.
/// </remarks>
static class Enemies {
    const byte Max = 16; // for each level; Add ignores more than that

    static Enemy[] all = new Enemy[Max];
    static byte used; // places behind this one were not needed yet, so the loops stop here

    /// <summary>Makes all places free. Call it when a level starts: the enemies of the last one are still there.</summary>
    public static void Clear() => used = 0;

    /// <summary>Copies the pictures to video memory. That memory starts empty in every scene.</summary>
    public static void LoadSheets() {
        Slimes.Sheet.Load(Assets.Creatures);
        Bats.Sheet.Load(Assets.Bat);
    }

    /// <summary>Puts an enemy into the first free place.</summary>
    public static void Add(EnemyKind kind, short x, short y) {
        byte place = 0;
        while (place < used && all[place].Kind != EnemyKind.None) place++;
        if (place == Max) return; // nothing else checks this: writing to all[Max] would change another variable
        if (place == used) used++;

        ref Enemy enemy = ref all[place]; // "ref" works on the array element itself instead of a copy
        enemy.Kind = kind;
        // The place still has the values of the enemy that was there before, so set every field.
        enemy.Defeated = false;
        enemy.Near = false;
        enemy.Home = y;
        enemy.Timer.Stop();
        enemy.Body.Place(x, y, width: 16, height: 16);
        switch (kind) {
            case EnemyKind.Slime: Slimes.Start(ref enemy); break;
            case EnemyKind.Bat: Bats.Start(ref enemy); break;
        }
    }

    /// <summary>Makes the place free for another enemy.</summary>
    public static void Remove(ref Enemy enemy) => enemy.Kind = EnemyKind.None;

    public static void Update() {
        for (byte i = 0; i < used; i++) {
            ref Enemy enemy = ref all[i];
            if (enemy.Kind == EnemyKind.None) continue;

            int x = enemy.Body.PixelX - Tilemap.CameraX;
            enemy.Near = x > -32 && x < 272; // Draw uses it, too
            if (!enemy.Near) continue;       // far away it sleeps

            switch (enemy.Kind) {
                case EnemyKind.Slime: Slimes.Update(ref enemy); break;
                case EnemyKind.Bat: Bats.Update(ref enemy); break;
            }
            if (enemy.Body.PixelY > Video.Height) Remove(ref enemy); // fell out of the level
            else if (!enemy.Defeated && !Player.Dead && Physics.Overlap(Player.Body, enemy.Body)) Touch(ref enemy);
        }
    }

    /// <summary>Apart from Update, because sprites are also drawn while the game is paused.</summary>
    public static void Draw() {
        for (byte i = 0; i < used; i++) {
            ref Enemy enemy = ref all[i];
            if (enemy.Kind == EnemyKind.None || !enemy.Near) continue;

            int x = enemy.Body.PixelX - Tilemap.CameraX; // from the level to the screen
            switch (enemy.Kind) {
                case EnemyKind.Slime: Slimes.Draw(ref enemy, x); break;
                case EnemyKind.Bat: Bats.Draw(ref enemy, x); break;
            }
        }
    }

    // Landing on top wins, anything else loses.
    static void Touch(ref Enemy enemy) {
        bool above = Player.Body.PixelY + 8 < enemy.Body.PixelY + 4;
        if (Player.Body.SpeedY <= 0 || !above) {
            Player.Die();
            return;
        }
        enemy.Defeated = true;
        switch (enemy.Kind) {
            case EnemyKind.Slime: Slimes.Defeat(ref enemy); break;
            case EnemyKind.Bat: Bats.Defeat(ref enemy); break;
        }
        Player.Bounce();
        Audio.Play(Assets.Hit, 8);
    }
}
