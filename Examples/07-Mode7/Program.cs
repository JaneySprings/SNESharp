// Mode 7: one layer that can be rotated and scaled. With a different scale on each line it looks like a landscape.
//
// D-pad: move.  L/R: rotate.  X/B: zoom.  A: switch between the map and the landscape.

using Snes;

namespace Mode7Demo;

static class Program {
    static ushort x = 512, y = 512; // the picture has 1024x1024 pixels
    static byte angle;              // 256 steps are a full turn
    static ushort scale = 0x100;    // 0x100 is the original size; larger numbers show more of the picture
    static bool landscape;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Mode7.Load(Assets.World);
        Mode7.Start(wrap: true);
        Video.Show(Layers.Bg1);
        Color.Set(0, Color.Rgb(12, 20, 30)); // the sky of the landscape
    }

    static void Update() {
        if (Pad.Pressed(Key.A)) {
            landscape = !landscape;
            if (landscape) Effects.Landscape(horizon: 48);
            else Effects.StopLandscape();
        }

        // "& 1023" continues at the other side after the edge of the picture.
        x = (ushort)((x + Pad.Horizontal() * 3) & 1023);
        y = (ushort)((y + Pad.Vertical() * 3) & 1023);
        Mode7.LookAt(x, y);

        if (landscape) return; // it has its own scale for each line
        if (Pad.Held(Key.L)) angle++;
        if (Pad.Held(Key.R)) angle--;
        if (Pad.Held(Key.X) && scale > 0x40) scale -= 4;
        if (Pad.Held(Key.B) && scale < 0x380) scale += 4;
        Mode7.Transform(angle, scale);
    }
}
