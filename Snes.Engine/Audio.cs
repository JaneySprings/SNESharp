#nullable disable
namespace Snes;

/// <summary>Music and sound effects.</summary>
/// <remarks>
/// There are two kinds of songs. Modules (.it) play together with the sound effects of the project. An .spc song is a copy
/// of the whole sound memory of a game: it sounds exactly like there, but replaces everything else, so that
/// <see cref="Play"/> is silent while it runs.
/// </remarks>
public static class Audio {
    /// <summary>Starts the sound processor and loads the sound effects. Call it once at the start of the game.</summary>
    public static void Start() {
        // A project with only .spc songs does not need the driver for modules.
        if (SoundDriver.ModuleCount == 0 && Spc.EffectCount == 0) return;
        SoundDriver.StartModules();
        LoadModule(0);
    }

    /// <summary>Plays a song from the beginning. Loading takes about a second, so do it while a scene starts.</summary>
    public static void PlayMusic(Music song) {
        ushort number = (ushort)song;
        if (number > SoundDriver.ModuleCount) {
            SoundDriver.StartSnapshot((ushort)(number - SoundDriver.ModuleCount - 1));
            return;
        }
        if (!SoundDriver.PlaysModules()) {
            SoundDriver.StartModules();
            if (!SoundDriver.PlaysModules()) return; // the old song cannot be stopped
        }
        LoadModule(number);
        Spc.Play(0);
        Spc.Process();
    }

    /// <summary>Stops the music.</summary>
    public static void StopMusic() {
        if (SoundDriver.PlaysModules()) Spc.Stop();
        else if (SoundDriver.Stop()) Start();
    }

    /// <summary>Plays a sound effect.</summary>
    /// <param name="sound">The effect.</param>
    /// <param name="volume">0-15.</param>
    /// <param name="pan">0 (left) to 15 (right).</param>
    public static void Play(Sound sound, byte volume = 15, byte pan = 8) {
        if (SoundDriver.PlaysModules()) Spc.PlayEffect(4, (ushort)sound, (byte)((volume << 4) | pan));
    }

    /// <summary>Sets the music volume, 0-127. Only for modules.</summary>
    public static void SetVolume(byte volume) {
        if (SoundDriver.PlaysModules()) Spc.SetVolume(volume);
    }

    /// <summary>Pauses or continues the music. Only for modules.</summary>
    public static void Pause(bool paused) {
        if (!SoundDriver.PlaysModules()) return;
        if (paused) Spc.Pause();
        else Spc.Resume();
    }

    /// <summary>Sends commands to the sound processor. Call it once per frame.</summary>
    public static void Update() {
        if (SoundDriver.PlaysModules()) Spc.Process();
    }

    /// <summary>Number of songs in this cartridge.</summary>
    public static ushort SongCount => SoundDriver.SongCount;

    /// <summary>A song by its number, from 0 to <see cref="SongCount"/> - 1. Modules come first, then .spc files.</summary>
    public static Music Song(int number) => (Music)(number + 1);

    /// <summary>The title inside the music file, up to 32 characters.</summary>
    public static string Title(Music song) => SoundDriver.Title(song);

    /// <summary>The artist inside an .spc file. Empty for modules.</summary>
    public static string Artist(Music song) => SoundDriver.Artist(song);

    // Loading a module erases the effects from sound memory, so they are loaded again.
    private static void LoadModule(ushort module) {
        Spc.Stop();
        Spc.Load(module);
        for (ushort i = 0; i < Spc.EffectCount; i++) Spc.LoadEffect(i);
        Spc.Flush();
    }
}
