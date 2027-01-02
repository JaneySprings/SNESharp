// Pictures on two layers that scroll with different speeds, and a sprite between them.
//
//   front   BG3      text
//           sprites  with priority 3
//           BG1      trees, 512 pixels wide. Backgrounds.csproj gives them Priority="true"
//           sprites  with priority 2
//           BG2      mountains, 256 pixels wide
//   back    backdrop one colour, visible where everything else is transparent
//
// D-pad: scroll.  A: hold it to put the hero behind the trees.

using Snes;

namespace BackgroundsDemo;

static class Program {
    static SpriteTiles hero;
    static ushort camera;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Sprites, Color.Rgb(12, 18, 27)); // the sky is the backdrop
        Backgrounds.Load(Layer.Bg1, Assets.Forest);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        hero.Load(Assets.Hero);
        Text.Draw(2, 1, "Left/Right: scroll");
        Text.Draw(2, 2, "A: behind the trees");
    }

    static void Update() {
        // Parallax: layers that are far away move slower. Positions wrap around by themselves.
        camera += (ushort)(Pad.Horizontal() * 2);
        Bg.Scroll(Layer.Bg1, camera);
        Bg.Scroll(Layer.Bg2, camera >> 2);

        hero.Draw(120, 178, priority: Pad.Held(Key.A) ? (byte)2 : (byte)3);
    }
}
