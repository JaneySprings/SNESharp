// The same console, different trades of layers against colours. Left and right switch the mode.
//
//   Mode 0   4 layers with 4 colours per tile
//   Mode 1   2 layers with 16 colours, 1 with 4     most games
//   Mode 3   1 layer with 256 colours, 1 with 16    title pictures
//
// Mode 7 has its own example. Modes 2 and 4 add per-column scrolling, modes 5 and 6 double the resolution.

using Snes;

namespace VideoModes;

static class Program {
    static byte selected;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        switch (selected) {
            case 0: StartMode0(); break;
            case 1: StartMode1(); break;
            case 2: StartMode3(); break;
        }
        Text.Draw(2, 26, "Left/Right: change mode");
    }

    static void Update() {
        // Starts the scene again, with another mode.
        if (selected.Rotate(Pad.HorizontalPressed(), 3)) Game.Restart();
    }

    static void StartMode0() {
        Video.SetMode(BgMode.Mode0);
        Video.Show(Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Bg4);
        Color.Set(0, Color.Rgb(2, 2, 7));
        Text.Start(Layer.Bg1);

        // Backgrounds.Load knows places for two pictures. Here four layers share the 64 KB of video memory, so the
        // addresses of tiles and maps are chosen by hand. In this mode each layer also has its own 32 palette entries.
        Backgrounds.LoadAt(Layer.Bg2, Assets.LayerStreet, tilesAt: 0x2000, mapAt: 0x7000, firstColor: 32);
        Backgrounds.LoadAt(Layer.Bg3, Assets.LayerCity, tilesAt: 0x3000, mapAt: 0x7400, firstColor: 64);
        Backgrounds.LoadAt(Layer.Bg4, Assets.LayerStars, tilesAt: 0x4000, mapAt: 0x7800, firstColor: 96);
        Text.Draw(2, 1, "MODE 0: 4 layers, 4 colors");
    }

    static void StartMode1() {
        // Screen.Start selects mode 1 and puts the text on BG3.
        Screen.Start(Layers.Bg1 | Layers.Bg2 | Layers.Bg3, Color.Rgb(12, 18, 27));
        Backgrounds.Load(Layer.Bg1, Assets.Forest);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        Text.Draw(2, 1, "MODE 1: 2 layers, 16 colors");
        Text.Draw(2, 2, "        1 layer,  4 colors");
    }

    static void StartMode3() {
        Video.SetMode(BgMode.Mode3);
        Video.Show(Layers.Bg1 | Layers.Bg2);
        Backgrounds.Load(Layer.Bg1, Assets.Sunset);
        Text.Start(Layer.Bg2, colors16: true); // BG2 has 16 colours here, so the font needs that format
        Text.Draw(2, 1, "MODE 3: 1 layer, 256 colors");
        Text.Draw(2, 2, "        1 layer,  16 colors");
    }
}
