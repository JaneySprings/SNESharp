// Saving to battery-backed cartridge memory.
//
// SaveData.csproj gives the cartridge 8 KB of memory with <SnesSramKilobytes>. The emulator keeps it in a .srm file.
//
// A: one more coin.  Start: save.  Select: erase. Then close the emulator and start it again.

using Snes;

namespace SaveData;

// Everything that is saved. Any struct works.
struct Progress {
    public ushort Coins;
    public ushort Saves;
}

static class Program {
    static Progress progress;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(2, 6, 10));
        Text.Draw(6, 18, "A       one more coin");
        Text.Draw(6, 20, "START   save");
        Text.Draw(6, 22, "SELECT  erase");

        // Without a valid save, for example in a new cartridge, Read returns false and all fields are 0.
        Show(SaveFile.Read(out progress) ? "Loaded" : "No save");
    }

    static void Update() {
        if (Pad.Pressed(Key.A)) {
            progress.Coins++;
            Show("Not saved yet");
        }
        if (Pad.Pressed(Key.Start)) {
            progress.Saves++;
            SaveFile.Write(progress);
            Show("Saved");
        }
        if (Pad.Pressed(Key.Select)) {
            progress = new Progress();
            SaveFile.Write(progress);
            Show("Erased");
        }
    }

    static void Show(string state) {
        Text.Draw(6, 6, $"Coins  {progress.Coins,5}"); // ",5" fills up to 5 characters with spaces
        Text.Draw(6, 8, $"Saves  {progress.Saves,5}");
        Text.ClearRow(12);
        Text.Draw(6, 12, state);
    }
}
