// Mode 1: two picture layers with 16 colours per tile, a text layer, and sprites in between.
//
//   front   BG3      text
//           sprites  with priority 2
//           BG1      trees, 512 pixels wide
//           BG2      mountains, 256 pixels wide
//   back    backdrop one colour, visible where everything else is transparent

using Snes;

namespace BackgroundsDemo;

static class Program {
    static SpriteTiles hero;
    static ushort camera;
    static Layers layers = Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Sprites;
    static bool behindTrees;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(layers, Color.Rgb(12, 18, 27)); // the sky is the backdrop
        Backgrounds.Load(Layer.Bg1, Assets.Forest);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        hero.Load(Assets.Hero);

        Text.Draw(2, 1, "LAYERS     Left/Right: scroll");
        Text.Draw(2, 2, "A: trees   B: mountains");
        Text.Draw(2, 3, "X: sprite  Y: sprite depth");
    }

    static void Update() {
        // Scrolls slowly by itself until a direction is held.
        int direction = Pad.Horizontal();
        camera += (ushort)(direction == 0 ? 1 : direction * 2);

        // Parallax: layers that are far away move slower. Positions wrap around by themselves.
        Bg.Scroll(Layer.Bg1, camera);
        Bg.Scroll(Layer.Bg2, camera >> 2);

        // Layers is a set of flags, so ^= switches one of them on or off.
        if (Pad.Pressed(Key.A)) layers ^= Layers.Bg1;
        if (Pad.Pressed(Key.B)) layers ^= Layers.Bg2;
        if (Pad.Pressed(Key.X)) layers ^= Layers.Sprites;
        if (Pad.Pressed(Key.Y)) behindTrees = !behindTrees;
        Video.Show(layers);

        // Priority 2 is in front of BG1 and BG2; 1 is behind both, unless they are transparent there.
        hero.Draw(120, 180, 1 + Game.Cycle(2, 8), priority: (byte)(behindTrees ? 1 : 2));
    }
}
