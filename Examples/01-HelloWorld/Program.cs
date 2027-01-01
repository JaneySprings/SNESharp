// The smallest program: set up a video mode, draw text, loop.
//
// This example calls the hardware step by step to show what happens. The other examples let Screen.Start and Game.Run
// do the same work.

using Snes;

namespace HelloWorld;

static class Program {
    static ushort seconds;

    static void Main() {
        // Video memory can only be filled while the screen is off.
        Video.ScreenOff();

        Text.Start();                                          // loads the built-in font onto layer BG3
        Video.SetMode(BgMode.Mode1, BgModeOptions.Bg3OnTop);   // three layers, and BG3 in front of the others
        Video.Show(Layers.Bg3);
        Color.Set(0, Color.Rgb(2, 4, 12));                     // colour 0 is the backdrop; components go from 0 to 31

        // Positions are characters, not pixels: 32 columns and 28 rows.
        Text.Center(10, "HELLO, SNES!");
        Text.Center(13, "This is C# on a 1990 CPU.");
        Video.ScreenOn();

        // A console program never ends. There is nothing to return to.
        while (true) {
            if (Video.FrameCount % Video.FramesPerSecond == 0) seconds++;
            Text.Draw(8, 20, $"Running for {seconds,3} s");

            // Waits until the picture is complete. Without it, the loop would run as fast as it can.
            Video.WaitVBlank();
        }
    }
}
