/// <summary>The world: tiles, and what they mean. The level itself is drawn with characters in level1.txt.</summary>
static class Level {
    /// <summary>Flags from 0x10 on belong to the game.</summary>
    public const TileFlags Goal = (TileFlags)0x10;

    // One character for each tile of tiles.png, in order:
    //   space  #grass  %soil  Brick  =plank  ^spikes  o coin  |pole
    //   Flag   bush    ( ) cloud     Stone   *flower  X crate ?sign
    // Other characters place the player (@) and slimes (m).
    const string Symbols = " #%B=^o|Fb()S*X?";

    // What each of these tiles does, in the same order
    static readonly TileFlags[] Flags = {
        TileFlags.None, TileFlags.Solid, TileFlags.Solid, TileFlags.Solid, TileFlags.Platform, TileFlags.Hazard, TileFlags.Item, Goal,
        Goal, TileFlags.None, TileFlags.None, TileFlags.None, TileFlags.Solid, TileFlags.None, TileFlags.Solid, TileFlags.None,
    };

    public static void Load() {
        Slimes.Clear();
        Tilemap.LoadText(Assets.Tiles, Assets.Level1, Symbols, Flags, palette: 2, Spawn);
    }

    // Called for each character that is not a tile.
    static void Spawn(char symbol, short x, short y) {
        if (symbol == '@') Player.Place(x, y);
        else if (symbol == 'm') Slimes.Add(x, y);
    }
}
