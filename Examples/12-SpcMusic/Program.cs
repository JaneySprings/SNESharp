// A music player for .spc files, the format in which SNES music is collected (SMW Central, game rips, AddMusicK).
//
// An .spc file is a copy of the sound processor's whole memory: the player program, the instruments and the song. So it
// sounds exactly like in its game, but
//   - it replaces the driver of this SDK. Audio.Play is silent until a module (.it) plays again.
//   - loading takes about a second, because up to 64 KB go through four small ports.
//   - it needs about 40 KB in the cartridge. Songs from the same game share most of it.
//
// The project file adds all .spc files in a folder with one line, and the list below shows whatever is there.

using Snes;

namespace SpcMusic;

static class Program {
    const byte Rows = 16;

    static byte selected, playing;

    static void Main() {
        Audio.Start();
        Game.Run(Start, Update);
    }

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(3, 6, 9));
        Text.SetColors(1, Color.Rgb(31, 28, 10), Color.Rgb(24, 18, 4), Color.Black); // yellow for the chosen song
        Text.Center(2, "SPC MUSIC");
        Text.Center(26, "Up/Down: choose  A: play");
        ShowList();
        PlaySelected();
    }

    static void Update() {
        if (selected.Rotate(Pad.VerticalPressed(), (byte)Audio.SongCount)) ShowList();
        if (Pad.Pressed(Key.A)) PlaySelected();
        Audio.Update();
    }

    static void PlaySelected() {
        playing = selected;
        // A single song has a name: Audio.PlayMusic(Assets.PixelParade). Audio.Song finds it by number.
        Music song = Audio.Song(playing);
        Audio.PlayMusic(song);
        Text.ClearRow(23);
        Text.ClearRow(24);
        Text.Draw(2, 23, $"Playing {Audio.Title(song)}");
        Text.Draw(2, 24, $"by {Audio.Artist(song)}");
    }

    // Shows the page of the list with the chosen song.
    static void ShowList() {
        int first = selected / Rows * Rows;
        for (int row = 0; row < Rows; row++) {
            int number = first + row;
            Text.ClearRow(5 + row);
            if (number >= Audio.SongCount) continue;
            if (number == selected) Text.UseStyle(1);
            Text.Draw(2, 5 + row, number == selected ? ">" : " ");
            Text.Draw(4, 5 + row, $"{Audio.Title(Audio.Song(number))}");
            Text.UseStyle(0);
        }
    }
}
