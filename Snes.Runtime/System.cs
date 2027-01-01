using System;

namespace Snes;

/// <summary>Buttons of the standard controller. Combine them with <c>|</c>.</summary>
[Flags]
public enum Key : ushort {
#pragma warning disable CS1591
    R = 1 << 4, L = 1 << 5, X = 1 << 6, A = 1 << 7,
    Right = 1 << 8, Left = 1 << 9, Down = 1 << 10, Up = 1 << 11,
    Start = 1 << 12, Select = 1 << 13, Y = 1 << 14, B = 1 << 15,
#pragma warning restore CS1591
}

/// <summary>Controllers. Their state is refreshed once per frame by <see cref="Video.WaitVBlank"/>.</summary>
public static class Pad {
    /// <summary>True while any of the buttons is down.</summary>
    /// <param name="keys">One or more buttons.</param>
    /// <param name="player">0 or 1.</param>
    [Native("((pad_keys[{1}] & ({0})) != 0)")] public static extern bool Held(Key keys, byte player = 0);
    /// <summary>True only in the frame in which one of the buttons goes down.</summary>
    [Native("((rt_pad_down[{1}] & ({0})) != 0)")] public static extern bool Pressed(Key keys, byte player = 0);
    /// <summary>True only in the frame in which one of the buttons is let go.</summary>
    [Native("((rt_pad_up[{1}] & ({0})) != 0)")] public static extern bool Released(Key keys, byte player = 0);
    /// <summary>All buttons that are down.</summary>
    [Native("(pad_keys[{0}])")] public static extern Key Current(byte player = 0);
    /// <summary>The D-pad as a number: -1 for left, 1 for right, 0 for neither.</summary>
    [Native("((s16)((pad_keys[{0}] >> 8) & 1) - (s16)((pad_keys[{0}] >> 9) & 1))")] public static extern short Horizontal(byte player = 0);
    /// <summary>The D-pad as a number: -1 for up, 1 for down, 0 for neither.</summary>
    [Native("((s16)((pad_keys[{0}] >> 10) & 1) - (s16)((pad_keys[{0}] >> 11) & 1))")] public static extern short Vertical(byte player = 0);
    /// <summary>Like <see cref="Horizontal"/>, but only in the frame in which the button goes down. Good for menus.</summary>
    [Native("((s16)((rt_pad_down[{0}] >> 8) & 1) - (s16)((rt_pad_down[{0}] >> 9) & 1))")] public static extern short HorizontalPressed(byte player = 0);
    /// <summary>Like <see cref="Vertical"/>, but only in the frame in which the button goes down. Good for menus.</summary>
    [Native("((s16)((rt_pad_down[{0}] >> 10) & 1) - (s16)((rt_pad_down[{0}] >> 11) & 1))")] public static extern short VerticalPressed(byte player = 0);
    /// <summary>Makes <see cref="Pressed"/> and <see cref="Released"/> false until the next frame. Done by <c>Game</c> when a scene starts.</summary>
    [Native("rt_pad_forget")] public static extern void Forget();
}

/// <summary>Pair of sprite sizes available at the same time. Each sprite picks one of the two.</summary>
public enum SpriteSizes : byte {
#pragma warning disable CS1591
    Small8Large16 = 0 << 5, Small8Large32 = 1 << 5, Small8Large64 = 2 << 5,
    Small16Large32 = 3 << 5, Small16Large64 = 4 << 5, Small32Large64 = 5 << 5,
#pragma warning restore CS1591
}

/// <summary>
/// Low-level access to the 128 hardware sprites. The engine's <c>Sprites</c> class is easier: it hands out sprite
/// numbers for you.
/// </summary>
/// <remarks>Every <c>id</c> here is the sprite number times 4.</remarks>
public static class Oam {
    /// <summary>Sets the tile address (a multiple of 0x2000 words) and the two sprite sizes.</summary>
    [Native("oamInitGfxAttr")] public static extern void Setup(ushort address, SpriteSizes sizes);
    /// <summary>Sets everything about a sprite except its size.</summary>
    /// <param name="id">Sprite number (0-127) times 4.</param>
    /// <param name="x">Horizontal position. Negative values leave the screen on the left.</param>
    /// <param name="y">Vertical position.</param>
    /// <param name="priority">0 (behind most layers) to 3 (in front of them).</param>
    /// <param name="flipX">1 to mirror horizontally.</param>
    /// <param name="flipY">1 to mirror vertically.</param>
    /// <param name="tile">Number of the first 8x8 tile.</param>
    /// <param name="palette">Sprite palette, 0-7.</param>
    [Native("oamSet")] public static extern void Set(ushort id, ushort x, ushort y, byte priority, byte flipX, byte flipY, ushort tile, byte palette);
    /// <summary>Picks the small (0) or large (1) size, and hides the sprite if <paramref name="hide"/> is 1.</summary>
    [Native("oamSetEx")] public static extern void SetSize(ushort id, byte large, byte hide);
    /// <summary>Moves a sprite.</summary>
    [Native("oamSetXY")] public static extern void Move(ushort id, ushort x, ushort y);
    /// <summary>Hides a range of sprites. A count of 0 hides all of them.</summary>
    [Native("oamClear")] public static extern void Hide(ushort firstId, byte count);
}

/// <summary>
/// The battery-backed memory that keeps saves. Set <c>&lt;SnesSramKilobytes&gt;8&lt;/SnesSramKilobytes&gt;</c> in the project.
/// </summary>
public static class Sram {
    /// <summary>Saves a struct.</summary>
    /// <param name="value">The data to save.</param>
    /// <param name="offset">Position in the save memory.</param>
    [Native("consoleCopySramWithOffset((u8 *)({0}), sizeof({T0}), {1})")] public static extern void Save<T>(in T value, ushort offset = 0) where T : unmanaged;
    /// <summary>Loads a struct. A new cartridge contains garbage; <see cref="SaveFile"/> recognizes that.</summary>
    [Native("consoleLoadSramWithOffset((u8 *)({0}), sizeof({T0}), {1})")] public static extern void Load<T>(out T value, ushort offset = 0) where T : unmanaged;
}

/// <summary>
/// Saves that check themselves. A new cartridge, a damaged save, and a save with another layout are recognized. Needs
/// <c>&lt;SnesSramKilobytes&gt;8&lt;/SnesSramKilobytes&gt;</c> in the project.
/// </summary>
public static class SaveFile {
    /// <summary>Saves a struct together with a checksum (4 bytes).</summary>
    /// <param name="value">The data to save.</param>
    /// <param name="offset">Position in the save memory, for several saves.</param>
    [Native("rt_save((u8 *)({0}), sizeof({T0}), {1})")] public static extern void Write<T>(in T value, ushort offset = 0) where T : unmanaged;
    /// <summary>Loads a struct. Returns false, and sets all fields to zero, if there is no valid save.</summary>
    /// <param name="value">Receives the data.</param>
    /// <param name="offset">Position in the save memory.</param>
    [Native("rt_load((u8 *)({0}), sizeof({T0}), {1})")] public static extern bool Read<T>(out T value, ushort offset = 0) where T : unmanaged;
}

/// <summary>Text on a 32x28 character grid. Set it up with <c>Text.Start</c> from the engine.</summary>
public static class TextScreen {
    /// <summary>Writes text. Supports interpolation of numbers and strings, e.g. <c>$"{score:D5}"</c> or <c>{flags:X4}</c>.</summary>
    [Native("consoleDrawText")] public static extern void Draw(ushort x, ushort y, [Format] string text);
    /// <summary>Loads a font and its palette into video memory and clears the text layer.</summary>
    [Native("consoleInitText")] public static extern void Init(byte palette, byte paletteBytes, RomData font, RomData fontPalette);
    /// <summary>Sets the word address of the font tiles.</summary>
    [Native("consoleSetTextGfxPtr")] public static extern void SetFontAddress(ushort address);
    /// <summary>Sets the word address of the text map.</summary>
    [Native("consoleSetTextMapPtr")] public static extern void SetMapAddress(ushort address);
    /// <summary>Sets the number of the font's first tile, relative to the layer's tile address.</summary>
    [Native("consoleSetTextOffset")] public static extern void SetTileOffset(ushort tile);
    /// <summary>Erases all text.</summary>
    [Native("rt_text_clear")] public static extern void Clear();
}

/// <summary>Pseudo-random numbers from the library.</summary>
public static class Rand {
    /// <summary>Starts a sequence. The same seed always gives the same numbers.</summary>
    [Native("srand")] public static extern void Seed(ushort seed);
    /// <summary>The next number, 0-65535.</summary>
    [Native("rand")] public static extern ushort Next();
}

/// <summary>The sound processor driver (SNESMOD). The engine's <c>Audio</c> class is easier.</summary>
public static class Spc {
    /// <summary>Uploads the driver. Call it once, before anything else; it takes a moment.</summary>
    [Native("spcBoot")] public static extern void Boot();
    /// <summary>Selects the sound bank built from the project's music and sounds.</summary>
    [Native("spcSetBank(&SOUNDBANK__)")] public static extern void UseSoundBank();
    /// <summary>Loads a module: 0 is the sound effect set, 1 and up are songs.</summary>
    [Native("spcLoad")] public static extern void Load(ushort module);
    /// <summary>Loads a sound effect. Needed again after every <see cref="Load"/>.</summary>
    [Native("spcLoadEffect")] public static extern void LoadEffect(ushort effect);
    /// <summary>Plays a sound effect.</summary>
    /// <param name="pitch">Sample rate in units of about 4 kHz: 4 is 16 kHz, the rate <c>SnesSound</c> files are converted to.</param>
    /// <param name="effect">Effect number.</param>
    /// <param name="volumePan">Volume (0-15) times 16 plus panning (0-15, 8 is the centre).</param>
    [Native("spcEffect")] public static extern void PlayEffect(ushort pitch, ushort effect, byte volumePan);
    /// <summary>Starts the loaded song at a pattern position.</summary>
    [Native("spcPlay")] public static extern void Play(byte position);
    /// <summary>Stops the song.</summary>
    [Native("spcStop")] public static extern void Stop();
    /// <summary>Pauses the song.</summary>
    [Native("spcPauseMusic")] public static extern void Pause();
    /// <summary>Continues a paused song.</summary>
    [Native("spcResumeMusic")] public static extern void Resume();
    /// <summary>Sets the song volume, 0-255.</summary>
    [Native("spcSetModuleVolume")] public static extern void SetVolume(byte volume);
    /// <summary>Slides the song volume to a target.</summary>
    [Native("spcFadeModuleVolume")] public static extern void FadeVolume(ushort volume, ushort speed);
    /// <summary>Waits until all commands have been received.</summary>
    [Native("spcFlush")] public static extern void Flush();
    /// <summary>Sends queued commands. Call it once per frame.</summary>
    [Native("spcProcess")] public static extern void Process();
    /// <summary>Number of sound effects in this cartridge.</summary>
    [Native("asset_sound_count")] public static readonly ushort EffectCount;
}

/// <summary>
/// Changes the program on the sound processor: either SNESMOD (see <see cref="Spc"/>) or the one inside an .spc song. The
/// engine's <c>Audio</c> class is easier.
/// </summary>
public static class SoundDriver {
    /// <summary>Ends what is playing and starts SNESMOD with the sound bank of the project.</summary>
    [Native("rt_sound_boot")] public static extern void StartModules();
    /// <summary>Uploads an .spc song and starts it. Takes about a second. Returns false if the old song cannot be stopped.</summary>
    /// <param name="number">0 is the first .spc file of the project.</param>
    [Native("rt_song_start")] public static extern bool StartSnapshot(ushort number);
    /// <summary>Ends what is playing. Returns false if the song cannot be stopped (warning SNES104).</summary>
    [Native("rt_sound_reset")] public static extern bool Stop();
    /// <summary>True while SNESMOD runs.</summary>
    [Native("(rt_sound_driver == 1)")] public static extern bool PlaysModules();
    /// <summary>Writes one of the four bytes that the sound processor sees.</summary>
    [Native("(((vuint8 *)0x2140)[{0}] = (u8)({1}))")] public static extern void WritePort(byte port, byte value);
    /// <summary>Number of .it modules in this cartridge.</summary>
    [Native("asset_module_count")] public static readonly ushort ModuleCount;
    /// <summary>Number of all songs in this cartridge.</summary>
    [Native("asset_song_count")] public static readonly ushort SongCount;
    /// <summary>The title inside the music file.</summary>
    [Native("rt_song_title((u16)({0}))")] public static extern string Title(Music song);
    /// <summary>The artist inside an .spc file, or an empty string.</summary>
    [Native("rt_song_artist((u16)({0}))")] public static extern string Artist(Music song);
}

/// <summary>Assets that ship with the SDK.</summary>
public static class BuiltIn {
    /// <summary>The font that <c>Text.Start</c> uses if you do not name one.</summary>
    [Native("asset_sdk_font")] public static readonly Font Font;
    /// <summary>96-character font for 4-colour layers (BG3 in mode 1, all layers in mode 0).</summary>
    [Native("asset_sdk_font2")] public static readonly RomData Font4Colors;
    /// <summary>96-character font for 16-colour layers.</summary>
    [Native("asset_sdk_font4")] public static readonly RomData Font16Colors;
    /// <summary>Palette for both fonts.</summary>
    [Native("asset_sdk_fontpal")] public static readonly RomData FontPalette;
}

/// <summary>Help for debugging in Mesen.</summary>
public static class Debug {
    /// <summary>Stops in Mesen's debugger (enable "break on WDM" in its debugger settings). Does nothing on a console.</summary>
    [Native("consoleMesenBreakpoint")] public static extern void Break();
}
