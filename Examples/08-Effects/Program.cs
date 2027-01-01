// Hardware effects. Left and right choose one.
//
// HDMA       changes video registers between two lines: gradients, waves
// Window     hides layers in a part of each line: spotlights, screen transitions
// Colour math   mixes layers with each other or with one colour: glass, night, flashes
// Mosaic and brightness   for transitions

using Snes;

namespace EffectsDemo;

static class Program {
    // An enum is a byte here. It makes the numbers of the effects readable and costs nothing.
    enum Effect : byte { Gradient, Wave, Spotlight, Transparency, Night, Mosaic, Brightness, Count }

    static byte selected;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg1 | Layers.Bg2 | Layers.Bg3, Color.Rgb(12, 18, 27));
        Backgrounds.Load(Layer.Bg1, Assets.Forest);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        Text.Draw(2, 26, "Left/Right: next effect");

        // Effects that are set up once
        switch ((Effect)selected) {
            case Effect.Gradient:
                // Writes another backdrop colour every 8 lines.
                Text.Draw(2, 1, "HDMA GRADIENT");
                Effects.Gradient(Color.Rgb(4, 6, 20), Color.Rgb(31, 20, 12));
                break;
            case Effect.Wave:
                Text.Draw(2, 1, "HDMA WAVE");
                break;
            case Effect.Spotlight:
                Text.Draw(2, 1, "WINDOW");
                Color.Set(0, Color.Black);
                Window.HideOutside(Layers.Bg1 | Layers.Bg2);
                break;
            case Effect.Transparency:
                // BG1 is drawn on the main screen, BG2 on the hidden "sub screen", and the hardware averages both.
                Text.Draw(2, 1, "COLOR MATH: TRANSPARENCY");
                Video.Show(Layers.Bg1 | Layers.Bg3);
                Video.ShowOnSubScreen(Layers.Bg2);
                ColorMath.Enable(BlendWith.SubScreen, BlendMode.Average, Layers.Bg1);
                break;
            case Effect.Night:
                // Subtracts one colour from everything except the text. Update changes the colour.
                Text.Draw(2, 1, "COLOR MATH: NIGHT");
                ColorMath.Enable(BlendWith.FixedColor, BlendMode.Subtract, Layers.Bg1 | Layers.Bg2 | Layers.Backdrop);
                break;
            case Effect.Mosaic:
                Text.Draw(2, 1, "MOSAIC");
                break;
            case Effect.Brightness:
                Text.Draw(2, 1, "BRIGHTNESS");
                break;
        }
    }

    static void Update() {
        // Runs from 0 up to 15 and down again, one step in 4 frames.
        int step = Game.Cycle(32, 4);
        int level = step < 16 ? step : 31 - step;

        // Effects that move
        switch ((Effect)selected) {
            case Effect.Wave: Effects.Wave(Layer.Bg1, 0, size: 6, phase: (byte)(Game.Frame << 1)); break;
            case Effect.Spotlight: Effects.Spotlight(128 + Fixed.CircleX(70, (byte)Game.Frame), 130, radius: 50); break;
            case Effect.Night: ColorMath.FixedColor(level, level, level >> 1); break; // less blue is taken away
            case Effect.Mosaic: Video.Mosaic(level, Layers.Bg1 | Layers.Bg2); break;
            case Effect.Brightness: Video.SetBrightness(level); break;
        }

        // Rotate goes round at the ends. Starting the scene again switches the old effect off.
        if (selected.Rotate(Pad.HorizontalPressed(), (byte)Effect.Count)) Game.Restart();
    }
}
