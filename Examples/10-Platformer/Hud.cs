using Snes;

namespace Platformer;

/// <summary>The line at the top: coins and lives.</summary>
static class Hud {
    const byte MaxLives = 3;
    const byte EmptyHeart = 0, FullHeart = 2, Coin = 3; // tiles in hud.png

    public static byte Coins, Lives;

    static TileSet icons;

    public static void Load() => icons.Load(Assets.Hud);

    public static void Reset() {
        Coins = 0;
        Lives = MaxLives;
    }

    public static void AddCoin() {
        Coins++;
        Audio.Play(Assets.Coin, 12);
        Draw();
    }

    /// <summary>Only called after a change, because drawing takes time. Text and tiles stay on the screen.</summary>
    public static void Draw() {
        icons.Draw(2, 1, Coin);
        Text.Draw(4, 1, $"{Coins:D2}");
        for (byte i = 0; i < MaxLives; i++) icons.Draw(27 + i, 1, i < Lives ? FullHeart : EmptyHeart);
    }
}
