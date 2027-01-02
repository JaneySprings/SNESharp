// Saving to battery-backed cartridge memory, and switching between scenes.
//
// SaveData.csproj gives the cartridge 8 KB of memory with <SnesSramKilobytes>. The emulator keeps it in a .srm file, so
// the best score survives a restart.

using Snes;

namespace SaveData;

// Everything that is saved. Any struct works.
struct Progress {
    public ushort Best;
    public ushort Plays;
}

static class Program {
    const byte Seconds = 5;

    static Progress progress;
    static SpriteTiles creatures;
    static Countdown time;
    static ushort score;
    static bool newBest;

    static void Main() {
        // If the cartridge is new, all fields are 0 afterwards. Read returns false then; this game does not need to know.
        SaveFile.Read(out progress);
        Game.Run(StartTitle, UpdateTitle);
    }

    // ---- Title ----

    static void StartTitle() {
        Screen.Start(Layers.Bg3 | Layers.Sprites, Color.Rgb(2, 6, 10));
        creatures.Load(Assets.Creatures);
        Text.Center(6, "BUTTON MASHER");
        Text.Draw(6, 10, $"Best score  {progress.Best,5}"); // ",5" fills up to 5 characters with spaces
        Text.Draw(6, 12, $"Games       {progress.Plays,5}");
        if (newBest) Text.Center(15, "A new record was saved!");
        Text.Draw(6, 20, "START   play");
        Text.Draw(6, 22, "SELECT  erase the save");
    }

    static void UpdateTitle() {
        creatures.Draw(120, 64, 4 + Game.Cycle(4, 8)); // a spinning coin

        if (Pad.Pressed(Key.Start)) Game.SwitchTo(StartPlay, UpdatePlay);
        if (Pad.Pressed(Key.Select)) {
            progress = new Progress();
            SaveFile.Write(progress);
            newBest = false;
            Game.Restart(); // draws the numbers again
        }
    }

    // ---- Game ----

    static void StartPlay() {
        Screen.Start(Layers.Bg3 | Layers.Sprites, Color.Rgb(10, 3, 5));
        creatures.Load(Assets.Creatures);
        score = 0;
        newBest = false;
        time.Start(Seconds * 60);
        Text.Center(8, "Press A as fast as you can!");
    }

    static void UpdatePlay() {
        if (Pad.Pressed(Key.A)) score++;
        Text.Draw(10, 12, $"Score {score,5}");
        Text.Draw(10, 14, $"Time  {time.Seconds,5}");
        creatures.Draw(120, 140, Pad.Held(Key.A) ? 1 : 0); // the slime gets flat under the button

        if (!time.Tick()) return; // true once, when the time is over

        progress.Plays++;
        if (score > progress.Best) {
            progress.Best = score;
            newBest = true;
        }
        SaveFile.Write(progress);
        Game.SwitchTo(StartTitle, UpdateTitle);
    }
}
