using Snes;

namespace Platformer;

/// <summary>The world: tiles, and what they mean. The levels are drawn with characters in level1.txt and level2.txt.</summary>
static class Level {
    /// <summary>Flags from 0x10 on belong to the game.</summary>
    public const TileFlags Goal = (TileFlags)0x10;

    public const byte Count = 2;
    public static byte Number; // from 1 on

    // One character for each tile of tiles.png, in order:
    //   space  #grass  %soil  Brick  =plank  ^spikes  o coin  |pole
    //   Flag   bush    ( ) cloud     Stone   *flower  X crate ?sign
    // Other characters place the player (@), slimes (m) and bats (v).
    const string Symbols = " #%B=^o|Fb()S*X?";

    // What each of these tiles does, in the same order
    static readonly TileFlags[] Flags = {
        TileFlags.None, TileFlags.Solid, TileFlags.Solid, TileFlags.Solid, TileFlags.Platform, TileFlags.Hazard, TileFlags.Item, Goal,
        Goal, TileFlags.None, TileFlags.None, TileFlags.None, TileFlags.Solid, TileFlags.None, TileFlags.Solid, TileFlags.None,
    };

    public static void Load() {
        Enemies.Clear();
        // The maps stay in the ROM. Only the current one is copied to RAM, always into the same array of the Tilemap.
        switch (Number) {
            case 2: Load(Assets.Level2); break;
            default: Load(Assets.Level1); break;
        }
    }

    static void Load(RomData map) => Tilemap.LoadText(Assets.Tiles, map, Symbols, Flags, palette: 2, Spawn);

    // Called for each character that is not a tile.
    static void Spawn(char symbol, short x, short y) {
        if (symbol == '@') Player.Place(x, y);
        else if (symbol == 'm') Enemies.Add(EnemyKind.Slime, x, y);
        else if (symbol == 'v') Enemies.Add(EnemyKind.Bat, x, y);
    }
}
