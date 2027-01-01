// Music (Impulse Tracker modules) and sound effects (WAV files), played by the console's sound processor.
//
// Songs and effects are listed in Audio.csproj. They share 64 KB of sound memory: one song and all effects at a time.
// For songs from .spc files see 12-SpcMusic.

using Snes;

namespace AudioDemo;

static class Program {
    static byte volume = 127;
    static byte pan = 8; // 0 is left, 15 is right
    static bool paused;

    static void Main() {
        Audio.Start(); // once, before anything plays
        Game.Run(Start, Update);
    }

    static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(7, 2, 8));

        Text.Center(2, "AUDIO");
        Text.Draw(3, 6, "L / R       change song");
        Text.Draw(3, 8, "A           coin");
        Text.Draw(3, 9, "B           jump");
        Text.Draw(3, 10, "X           laser");
        Text.Draw(3, 11, "Y           hit");
        Text.Draw(3, 13, "Left/Right  effect position");
        Text.Draw(3, 14, "Up/Down     music volume");
        Text.Draw(3, 15, "Start       pause");
        PlaySong(Assets.Overworld);
    }

    static void PlaySong(Music song) {
        Audio.PlayMusic(song);
        Audio.SetVolume(volume);
        paused = false;
        Text.ClearRow(19);
        Text.Draw(3, 19, $"Song {Audio.Title(song)}");
    }

    static void Update() {
        if (Pad.Pressed(Key.L)) PlaySong(Assets.Overworld);
        if (Pad.Pressed(Key.R)) PlaySong(Assets.Starlight);

        // Effect, volume from 0 to 15, position
        if (Pad.Pressed(Key.A)) Audio.Play(Assets.Coin, 15, pan);
        if (Pad.Pressed(Key.B)) Audio.Play(Assets.Jump, 12, pan);
        if (Pad.Pressed(Key.X)) Audio.Play(Assets.Laser, 12, pan);
        if (Pad.Pressed(Key.Y)) Audio.Play(Assets.Hit, 15, pan);
        if (Pad.Pressed(Key.Select)) Audio.Play(Assets.Select);

        // Change adds a number, stays between the limits, and tells whether the value is a new one.
        pan.Change(Pad.HorizontalPressed(), 0, 15);
        if (volume.Change(-Pad.Vertical(), 0, 127)) Audio.SetVolume(volume);

        if (Pad.Pressed(Key.Start)) {
            paused = !paused;
            Audio.Pause(paused);
        }

        Text.Draw(3, 21, $"Volume {volume:D3}   Position {pan:D2}");

        // Sends the commands to the sound processor. Needed once per frame.
        Audio.Update();
    }
}
