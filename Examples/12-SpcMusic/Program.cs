// A music player for .spc files, the format in which SNES music is collected (SMW Central, game rips, AddMusicK).
//
// An .spc file is a copy of the sound processor's whole memory: the player program, the instruments and the song. So it
// sounds exactly like in its game, but
//   - it replaces the driver of this SDK. Audio.Play is silent until a module (.it) plays again.
//   - loading takes about a second, because up to 64 KB go through four small ports.
//   - it needs about 40 KB in the cartridge. Songs from the same game share most of it.
//
// The project file adds all .spc files in a folder with one line. Left and right choose one.

using Snes;

namespace SpcMusic;

static class Program {
    static byte selected;

    static void Main() {
        Audio.Start();
        Game.Run(Start, Update);
    }

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(3, 6, 9));
        Text.Draw(2, 26, "Left/Right: change song");
        PlaySelected();
    }

    static void Update() {
        if (selected.Rotate(Pad.HorizontalPressed(), (byte)Audio.SongCount)) PlaySelected();
        Audio.Update();
    }

    static void PlaySelected() {
        // A single song has a name: Audio.PlayMusic(Assets.PixelParade). Audio.Song finds it by number.
        Music song = Audio.Song(selected);
        Text.ClearRow(10);
        Text.ClearRow(12);
        Text.Draw(2, 8, $"Song {selected + 1,3} of {Audio.SongCount}");
        Text.Draw(2, 10, $"{Audio.Title(song)}");
        Text.Draw(2, 12, $"by {Audio.Artist(song)}");
        Audio.PlayMusic(song);
    }
}
