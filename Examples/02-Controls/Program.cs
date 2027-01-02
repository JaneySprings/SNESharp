// Reading the controllers: held, pressed and released buttons of two players.
//
// Held      true as long as the button is down          walking, running
// Pressed   true only in the frame it goes down         jumping, menus
// Released  true only in the frame it is let go         ending a charged shot
// Horizontal, Vertical   the D-pad as -1, 0 or 1        moving

using Snes;

namespace Controls;

static class Program {
    static SpriteTiles hero;
    static short x = 120, y = 150;
    static bool facingLeft;
    static ushort presses, releases;

    // Start runs once while the screen is off, Update runs 60 times per second.
    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3 | Layers.Sprites, Color.Rgb(4, 8, 8));
        hero.Load(Assets.Hero);

        Text.Center(2, "CONTROLLERS");
        Text.Draw(3, 5, "PLAYER 1");
        Text.Draw(19, 5, "PLAYER 2");
        Text.Center(25, "D-pad moves, B runs, Y flips");
    }

    static void Update() {
        ShowPad(3, 0);
        ShowPad(19, 1);

        // The D-pad gives a direction for each axis, so moving is an addition.
        int speed = Pad.Held(Key.B) ? 3 : 1;
        int directionX = Pad.Horizontal(), directionY = Pad.Vertical();
        x += (short)(directionX * speed);
        y += (short)(directionY * speed);
        if (directionX != 0) facingLeft = directionX < 0;

        if (Pad.Pressed(Key.Y)) facingLeft = !facingLeft;
        if (Pad.Pressed(Key.A)) presses++;
        if (Pad.Released(Key.A)) releases++;
        Text.Draw(3, 22, $"A pressed {presses:D3}, released {releases:D3}");

        // Frame 0 stands still; frames 1 and 2 walk and change every 8/60 seconds.
        bool walking = directionX != 0 || directionY != 0;
        hero.Draw(x, y, walking ? 1 + Game.Cycle(2, 8) : 0, facingLeft);
    }

    // Shows all buttons of one controller.
    static void ShowPad(byte column, byte player) {
        ShowButton(column, 7, Pad.Held(Key.Up, player), "UP    ");
        ShowButton(column, 8, Pad.Held(Key.Down, player), "DOWN  ");
        ShowButton(column, 9, Pad.Held(Key.Left, player), "LEFT  ");
        ShowButton(column, 10, Pad.Held(Key.Right, player), "RIGHT ");
        ShowButton(column, 11, Pad.Held(Key.A, player), "A     ");
        ShowButton(column, 12, Pad.Held(Key.B, player), "B     ");
        ShowButton(column, 13, Pad.Held(Key.X, player), "X     ");
        ShowButton(column, 14, Pad.Held(Key.Y, player), "Y     ");
        ShowButton(column, 15, Pad.Held(Key.L, player), "L     ");
        ShowButton(column, 16, Pad.Held(Key.R, player), "R     ");
        ShowButton(column, 17, Pad.Held(Key.Start, player), "START ");
        ShowButton(column, 18, Pad.Held(Key.Select, player), "SELECT");
    }

    static void ShowButton(byte column, byte row, bool held, string name) {
        // Writing text takes time, so each frame refreshes only every fourth line.
        if (((row ^ Game.Frame) & 3) != 0) return;
        Text.Draw(column, row, name);
        Text.Draw(column + 7, row, held ? "*" : "-");
    }
}
