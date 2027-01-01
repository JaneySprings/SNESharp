using Snes;

namespace Platformer;

/// <summary>The line at the top: coins and lives.</summary>
static class Hud {
    public static byte Coins, Lives;

    public static void Reset() {
        Coins = 0;
        Lives = 3;
    }

    public static void AddCoin() {
        Coins++;
        Audio.Play(Assets.Coin, 12);
        Draw();
    }

    /// <summary>Only called after a change, because drawing text takes time.</summary>
    public static void Draw() => Text.Draw(2, 1, $"COINS {Coins:D2}          LIVES {Lives}");
}
