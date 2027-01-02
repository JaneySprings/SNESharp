// Fonts: your own letters from a picture, and text in several colours.
//
// A font is a PNG with 128x48 pixels: 96 characters of 8x8, 16 in a row, in ASCII order. Fonts.csproj lists it as
// <SnesFont>, and it appears here as Assets.GoldenFont. To make your own, paint over Examples/assets/golden-font.png.

using Snes;

namespace Fonts;

static class Program {
    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(3, 2, 8));

        // Screen.Start has loaded the built-in font. Text.Start replaces it with another one.
        Text.Start(Assets.GoldenFont);
        Text.Center(6, "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        Text.Center(7, "abcdefghijklmnopqrstuvwxyz");
        Text.Center(8, "0123456789 !\"#$%&'()*+,-./");

        // Styles: the same font with other colours. Style 0 has the colours of the picture.
        Text.SetColors(1, Color.Rgb(20, 31, 20), Color.Rgb(6, 24, 10), Color.Rgb(0, 8, 4));
        Text.SetColors(2, Color.Rgb(31, 22, 24), Color.Rgb(28, 8, 12), Color.Rgb(10, 0, 4));
        Text.SetColors(3, Color.Rgb(22, 28, 31), Color.Rgb(10, 18, 30), Color.Rgb(2, 4, 14));
        Text.Center(13, "Style 0: from the picture");
        Text.UseStyle(1);
        Text.Center(15, "Style 1: you got a key");
        Text.UseStyle(2);
        Text.Center(17, "Style 2: low health!");
        Text.UseStyle(3);
        Text.Center(19, "Style 3: press start");
        Text.UseStyle(0);
    }

    static void Update() { } // text stays on the screen
}
