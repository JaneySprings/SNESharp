// Fonts: your own letters from a picture, text in several colours, and large letters that move.
//
// A font is a PNG with 128x48 pixels: 96 characters of 8x8, 16 in a row, in ASCII order. Fonts.csproj lists it as
// <SnesFont>, and it appears here as Assets.GoldenFont. To make your own, paint over Examples/assets/golden-font.png.

using Snes;

namespace Fonts;

static class Program {
    const string Title = "SUPER C#";

    static SpriteTiles letters;
    static bool builtIn;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3 | Layers.Sprites, Color.Rgb(3, 2, 8));
        letters.Load(Assets.BigLetters);

        // Screen.Start has loaded the built-in font. Text.Start replaces it with another one.
        if (!builtIn) Text.Start(Assets.GoldenFont);

        Text.Center(9, builtIn ? "The built-in font" : "A font from a picture");
        Text.Center(11, "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        Text.Center(12, "abcdefghijklmnopqrstuvwxyz");
        Text.Center(13, "0123456789 !\"#$%&'()*+,-./");

        // Styles: the same font with other colours. Style 0 has the colours of the picture.
        Text.SetColors(1, Color.Rgb(20, 31, 20), Color.Rgb(6, 24, 10), Color.Rgb(0, 8, 4));
        Text.SetColors(2, Color.Rgb(31, 22, 24), Color.Rgb(28, 8, 12), Color.Rgb(10, 0, 4));
        Text.SetColors(3, Color.Rgb(22, 28, 31), Color.Rgb(10, 18, 30), Color.Rgb(2, 4, 14));
        Text.UseStyle(1);
        Text.Center(16, "Style 1: you got a key");
        Text.UseStyle(2);
        Text.Center(18, "Style 2: low health!");
        Text.UseStyle(3);
        Text.Center(20, "Style 3: press start");
        Text.UseStyle(0);

        Text.Center(25, "A: change the font");
    }

    static void Update() {
        DrawTitle();
        if (Pad.Pressed(Key.A)) {
            builtIn = !builtIn;
            Game.Restart();
        }
    }

    // Layers move as a whole, but each sprite has its own position. So the title is made of sprites and can wave.
    static void DrawTitle() {
        int x = (Video.Width - Title.Length * 16) / 2;
        for (byte i = 0; i < Title.Length; i++) {
            char letter = Title[i];
            // The sheet begins with the space, so the frame is the distance to it.
            if (letter != ' ') letters.Draw(x, 32 + Fixed.CircleY(6, (byte)((Game.Frame << 2) + i * 24)), letter - ' ');
            x += 16;
        }
    }
}
