// The same console, different trades of layers against colours. Left and right switch the mode.
//
//   Mode 0   4 layers with 4 colours per tile
//   Mode 1   2 layers with 16 colours, 1 with 4     most games
//   Mode 3   1 layer with 256 colours, 1 with 16    title pictures
//
// Mode 7 has its own example. Modes 2 and 4 add per-column scrolling, modes 5 and 6 double the resolution.
// Each mode is a scene here: a Start and an Update method. Game.SwitchTo fades from one to the other.

using Snes;

namespace VideoModes;

static class Program {
    static ushort camera;

    static void Main() => Game.Run(StartMode0, UpdateMode0);

    static void Title(string name, string layers) {
        Text.Draw(2, 1, name);
        Text.Draw(2, 2, layers);
        Text.Draw(2, 26, "Left/Right: change mode");
    }

    // ---- Mode 0 ----

    static void StartMode0() {
        Text.Start(Layer.Bg1);

        // Backgrounds.Load knows places for two pictures. Here four layers share the 64 KB of video memory, so the
        // addresses of tiles and maps are chosen by hand. In this mode each layer also has its own 32 palette entries.
        Backgrounds.LoadAt(Layer.Bg2, Assets.LayerStreet, tilesAt: 0x2000, mapAt: 0x7000, firstColor: 32);
        Backgrounds.LoadAt(Layer.Bg3, Assets.LayerCity, tilesAt: 0x3000, mapAt: 0x7400, firstColor: 64);
        Backgrounds.LoadAt(Layer.Bg4, Assets.LayerStars, tilesAt: 0x4000, mapAt: 0x7800, firstColor: 96);

        Video.SetMode(BgMode.Mode0);
        Video.Show(Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Bg4);
        Color.Set(0, Color.Rgb(2, 2, 7));
        Title("MODE 0", "4 layers of 4 colors");
    }

    static void UpdateMode0() {
        camera++;
        Bg.Scroll(Layer.Bg2, camera << 1); // the street is near and moves fast
        Bg.Scroll(Layer.Bg3, camera >> 1);
        Bg.Scroll(Layer.Bg4, camera >> 3); // the stars hardly move

        if (Pad.Pressed(Key.Right)) Game.SwitchTo(StartMode1, UpdateMode1);
        if (Pad.Pressed(Key.Left)) Game.SwitchTo(StartMode3, UpdateMode3);
    }

    // ---- Mode 1 ----

    static void StartMode1() {
        // Screen.Start selects mode 1 and puts the text on BG3.
        Screen.Start(Layers.Bg1 | Layers.Bg2 | Layers.Bg3, Color.Rgb(12, 18, 27));
        Backgrounds.Load(Layer.Bg1, Assets.Forest);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        Title("MODE 1", "2 layers of 16 colors, 1 of 4");
    }

    static void UpdateMode1() {
        camera++;
        Bg.Scroll(Layer.Bg1, camera);
        Bg.Scroll(Layer.Bg2, camera >> 2);

        if (Pad.Pressed(Key.Right)) Game.SwitchTo(StartMode3, UpdateMode3);
        if (Pad.Pressed(Key.Left)) Game.SwitchTo(StartMode0, UpdateMode0);
    }

    // ---- Mode 3 ----

    static void StartMode3() {
        Backgrounds.Load(Layer.Bg1, Assets.Sunset);
        Text.Start(Layer.Bg2, colors16: true); // BG2 has 16 colours here, so the font needs that format
        Video.SetMode(BgMode.Mode3);
        Video.Show(Layers.Bg1 | Layers.Bg2);
        Title("MODE 3", "One of 256 colors, one of 16");
    }

    static void UpdateMode3() {
        if (Pad.Pressed(Key.Right)) Game.SwitchTo(StartMode0, UpdateMode0);
        if (Pad.Pressed(Key.Left)) Game.SwitchTo(StartMode1, UpdateMode1);
    }
}
