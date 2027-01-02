using Snes;

namespace Platformer;

/// <summary>All enemies of the level. What a single one does is in Enemy.cs.</summary>
/// <remarks>
/// There is no "new" and no garbage collector while the game runs. An array is memory that is reserved when the ROM is
/// built, and it stays reserved for the whole game. So all kinds of enemies share one array instead of having one each:
/// its size depends on how many enemies a level has, not on how many kinds the game has. Level 1 fills it mostly with
/// slimes, level 2 mostly with bats.
///
/// Share memory between things that are used in the same way, like here. Things of another nature (bullets, particles) are
/// better off with a struct and an array of their own.
/// </remarks>
static class Enemies {
    const byte Max = 16; // for each level; Add ignores more than that

    static Enemy[] all = new Enemy[Max];
    static byte used; // places behind this one were not needed yet, so the loops stop here

    /// <summary>Makes all places free. Call it when a level starts: the enemies of the last one are still there.</summary>
    public static void Clear() => used = 0;

    /// <summary>
    /// Copies the pictures to video memory. Every scene has to do this again. A game with many kinds loads only those of
    /// the level. They share a palette, see PaletteGroup in the project file.
    /// </summary>
    public static void LoadTiles() {
        Slimes.Tiles.Load(Assets.Slime);
        Bats.Tiles.Load(Assets.Bat);
    }

    /// <summary>Puts an enemy into the first free place.</summary>
    public static void Add(EnemyKind kind, short x, short y) {
        byte place = 0;
        while (place < used && all[place].Kind != EnemyKind.None) place++;
        if (place == Max) return; // nothing else checks this: writing to all[Max] would change another variable
        if (place == used) used++;
        all[place].Start(kind, x, y);
    }

    public static void Update() {
        for (byte i = 0; i < used; i++) {
            ref Enemy enemy = ref all[i]; // "ref" works on the array element itself instead of a copy
            if (enemy.Kind != EnemyKind.None) enemy.Update();
        }
    }

    /// <summary>Apart from Update, because sprites are also drawn while the game is paused.</summary>
    public static void Draw() {
        for (byte i = 0; i < used; i++) {
            ref Enemy enemy = ref all[i];
            if (enemy.Kind != EnemyKind.None) enemy.Draw();
        }
    }
}
