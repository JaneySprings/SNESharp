using Snes;

namespace Platformer;

/// <summary>The line at the top: coins and lives. Also the text of a sign.</summary>
static class Hud {
    const byte MaxLives = 3;
    const byte EmptyHeart = 0, FullHeart = 2, Coin = 3; // tiles in hud.png

    public static byte Coins, Lives;

    static TextTiles icons;
    static bool hint; // visible

    public static void Load() {
        icons.Load(Assets.Hud);
        hint = false;
    }

    /// <summary>Shows or hides what is written on the sign of the level.</summary>
    public static void ShowHint(bool visible) {
        if (visible == hint) return; // drawing text takes time
        hint = visible;
        if (!visible) Text.ClearRow(4);
        else if (Level.Number == 1) Text.Center(4, "UP OPENS DOORS, Y RUNS");
        else Text.Center(4, "WAIT FOR THE LIFT");
    }

    public static void Reset() {
        Coins = 0;
        Lives = MaxLives;
    }

    public static void AddCoin() {
        Coins++;
        Audio.Play(Assets.Coin, 12);
        DrawCoins(); // only what has changed
    }

    /// <summary>Only called after a change, because drawing takes time. Text and tiles stay on the screen.</summary>
    public static void Draw() {
        icons.Draw(2, 1, Coin);
        DrawCoins();
        for (byte i = 0; i < MaxLives; i++) icons.Draw(27 + i, 1, i < Lives ? FullHeart : EmptyHeart);
    }

    static void DrawCoins() => Text.Draw(4, 1, $"{Coins:D2}");
}
