using Snes;

namespace Platformer;

/// <summary>Doors lead to the other door with the same number. Also an example for places that react to a button.</summary>
static class Doors {
    struct Door {
        public byte Number;
        public short X, Y; // of the lower half
    }

    const byte Max = 8;
    static Door[] all = new Door[Max];
    static byte count;

    public static void Clear() => count = 0;

    public static void Add(byte number, short x, short y) {
        if (count == Max) return;
        all[count].Number = number;
        all[count].X = x;
        all[count].Y = y;
        count++;
    }

    /// <summary>Goes through the door behind the hero, if there is one.</summary>
    public static void Enter() {
        for (byte i = 0; i < count; i++) {
            if (!Player.Body.Overlaps(all[i].X + 4, all[i].Y, 8, 16)) continue;
            for (byte other = 0; other < count; other++) {
                if (other == i || all[other].Number != all[i].Number) continue;
                Audio.Play(Assets.Select);
                Transitions.Close();
                Video.ScreenOff();
                Player.Place(all[other].X, all[other].Y);
                Camera.Jump();
                Play.Draw();
                Game.NextFrame();
                Transitions.Open();
                return;
            }
        }
    }
}
