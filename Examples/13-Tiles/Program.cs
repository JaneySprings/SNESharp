// Tiles on the text layer: hearts for the health, a bar, icons and a frame around a message.
//
// Examples/assets/hud.png has tiles of 8x8 pixels, 8 in a row. Tiles.csproj lists it as <SnesTiles>. Tiles have numbers,
// line by line from the top left. They share the grid with the text, so a position is a column and a row.
//
// Like text, tiles stay on the screen: draw them only after a change. To erase one, write a space over it.

using System;
using Snes;

namespace TilesDemo;

static class Program {
    // Numbers in the picture
    const byte Heart = 0;       // empty, half, full
    const byte Coin = 3;
    const byte BarStart = 6, BarEnd = 7;
    const byte Bar = 8;         // 5 tiles: empty to full
    const byte Arrow = 13;
    const byte Frame = 16;      // 3x3 tiles
    const byte LargeHeart = 19, LargeHeartEmpty = 21; // 2x2 tiles

    const byte MaxHealth = 10;  // 2 for each heart
    const byte MaxEnergy = 32;  // 4 for each part of the bar

    static TileSet icons;
    static byte health = 7, energy = 21;
    static ushort coins = 25;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(6, 12, 10));
        icons.Load(Assets.Hud);

        icons.DrawFrame(2, 15, 28, 10, Frame);
        Text.Draw(7, 17, "Left/Right   health");
        Text.Draw(7, 19, "Up/Down      energy");
        Text.Draw(7, 21, "A            coin");
        for (byte i = 0; i < 3; i++) icons.Draw(5, 17 + i * 2, Arrow);

        DrawHealth();
        DrawEnergy();
        DrawCoins();
    }

    static void Update() {
        if (health.Change(Pad.HorizontalPressed(), 0, MaxHealth)) DrawHealth();
        if (energy.Change(-Pad.Vertical(), 0, MaxEnergy)) DrawEnergy();
        if (Pad.Pressed(Key.A)) {
            coins++;
            DrawCoins();
        }
    }

    static void DrawHealth() {
        int left = health;
        for (byte i = 0; i < MaxHealth / 2; i++) {
            // 2 or more: a full heart, 1: half a heart, otherwise an empty one
            icons.Draw(2 + i, 2, Heart + Math.Clamp(left, 0, 2));
            // A block of tiles makes a larger picture.
            icons.Draw(2 + i * 3, 9, left >= 2 ? LargeHeart : LargeHeartEmpty, width: 2, height: 2);
            left -= 2;
        }
    }

    static void DrawEnergy() {
        icons.Draw(1, 4, BarStart);
        int left = energy;
        for (byte i = 0; i < MaxEnergy / 4; i++) {
            icons.Draw(2 + i, 4, Bar + Math.Clamp(left, 0, 4));
            left -= 4;
        }
        icons.Draw(2 + MaxEnergy / 4, 4, BarEnd);
    }

    static void DrawCoins() {
        icons.Draw(2, 6, Coin);
        Text.Draw(4, 6, $"{coins:D3}");
    }
}
