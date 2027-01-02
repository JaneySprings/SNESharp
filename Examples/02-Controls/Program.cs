// Reading the controllers of two players.
//
// Pad.Held       true as long as the button is down          walking, running
// Pad.Pressed    true only in the frame it goes down         jumping, menus
// Pad.Released   true only in the frame it is let go         ending a charged shot
// Pad.Horizontal, Pad.Vertical   the D-pad as -1, 0 or 1     moving
//
// The other buttons work like A: Key.B, X, Y, L, R, Start, Select, Up, Down, Left, Right.

using Snes;

namespace Controls;

static class Program {
    static ushort[] presses = new ushort[2], releases = new ushort[2]; // for each player

    // Start runs once while the screen is off, Update runs 60 times per second.
    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(4, 8, 8));
        Text.Draw(13, 4, "PLAYER 1 PLAYER 2");
        Text.Draw(2, 7, "Horizontal");
        Text.Draw(2, 9, "Vertical");
        Text.Draw(2, 12, "A held");
        Text.Draw(2, 14, "A pressed");
        Text.Draw(2, 16, "A released");
    }

    static void Update() {
        ShowPad(player: 0, column: 13);
        ShowPad(player: 1, column: 22);
    }

    static void ShowPad(byte player, byte column) {
        Text.Draw(column, 7, Sign(Pad.Horizontal(player)));
        Text.Draw(column, 9, Sign(Pad.Vertical(player)));
        Text.Draw(column, 12, Pad.Held(Key.A, player) ? "yes" : "no ");

        // Text with numbers takes more time, so it is only written after a change.
        if (Pad.Pressed(Key.A, player)) {
            presses[player]++;
            Text.Draw(column, 14, $"{presses[player]}");
        }
        if (Pad.Released(Key.A, player)) {
            releases[player]++;
            Text.Draw(column, 16, $"{releases[player]}");
        }
    }

    static string Sign(int direction) => direction < 0 ? "-1" : direction > 0 ? "1 " : "0 ";
}
