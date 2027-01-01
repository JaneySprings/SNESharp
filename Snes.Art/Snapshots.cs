using Snes.Build;

/// <summary>
/// Creates two .spc files: the memory of the sound processor with a tiny player program, instruments and a song.
/// The song is a list of writes to the sound chip, with pauses between them.
/// </summary>
static class Snapshots {
    private const int Program = 0x400, Directory = 0x500, Samples = 0x600, Song = 0x1800, EchoBuffer = 0x6000;
    private const int Pulse = 0, Square = 1, Triangle = 2, Noise = 3;
    private const int Lead = 0, Harmony = 1, Bass = 2, Chord = 3, Snare = 4, Hat = 5;

    public static void Save(string folder) {
        int[] major = [0, 2, 4, 5, 7, 9, 11], minor = [0, 2, 3, 5, 7, 8, 10];
        // Melody letters: a is the root, h the octave, '.' a rest. Eight per bar. Chords are scale steps, one per bar.
        File.WriteAllBytes(Path.Combine(folder, "pixel-parade.spc"), Create("Pixel Parade", 72, 6, major, "03450343", [
            "h.hji.gh", "f.fhg.ef", "g.gih.fg", "b.cdefgi", "h.hji.gh", "f.fhjihf", "e.gfedcb", "h..hh...",
        ], echo: false));
        File.WriteAllBytes(Path.Combine(folder, "crystal-cave.spc"), Create("Crystal Cave", 69, 11, minor, "05360533", [
            "a..e..h.", "f..c..a.", "d..f..k.", "g..d..b.", "a.ce.hg.", "f.ac.fe.", "d.f.a.h.", "d..f....",
        ], echo: true));
    }

    private static byte[] Create(string title, int root, int ticks, int[] scale, string chords, string[] bars, bool echo) {
        var ram = new byte[0x10000];
        var dsp = new byte[128];

        var code = new Spc700(Program)
            .Label("wait").Emit(0xEB, 0xFD).Branch(0xF0, "wait")        // mov y,$FD; beq: until the timer ticks
            .Emit(0x8B, 0x02).Branch(0xD0, "wait")                      // dec $02; bne: still in a pause
            .Label("read").Emit(0x8D, 0x00, 0xF7, 0x00, 0x3A, 0x00)     // mov a,[$00]+y; incw $00
            .Emit(0x68, 0x80).Branch(0xB0, "pause")
            .Emit(0xC4, 0xF2, 0xF7, 0x00, 0x3A, 0x00, 0xC4, 0xF3).Branch(0x2F, "read")
            .Label("pause").Emit(0x68, 0xFF).Branch(0xF0, "repeat").Emit(0x28, 0x7F, 0xC4, 0x02).Branch(0x2F, "wait")
            .Label("repeat").Set(0x00, Song & 0xFF).Set(0x01, Song >> 8).Branch(0x2F, "read").ToArray();
        code.CopyTo(ram, Program);
        (ram[0], ram[1], ram[2]) = (Song & 0xFF, Song >> 8, 1);
        ram[0xF1] = 1;     // timer 0 on
        ram[0xFA] = 133;   // 8000 / 133 = 60 ticks per second

        var random = new Random(4);
        var at = Samples;
        double[][] waves = [
            [.. Enumerable.Range(0, 32).Select(i => i < 8 ? 0.7 : -0.25)],
            [.. Enumerable.Range(0, 32).Select(i => i < 16 ? 0.5 : -0.5)],
            [.. Enumerable.Range(0, 32).Select(i => 1 - Math.Abs(i - 16) / 8.0)],
            [.. Enumerable.Range(0, 4096).Select(_ => random.NextDouble() * 1.6 - 0.8)],
        ];
        for (var i = 0; i < waves.Length; i++) {
            // Directory entry: start and loop address
            (ram[Directory + i * 4], ram[Directory + i * 4 + 1], ram[Directory + i * 4 + 2], ram[Directory + i * 4 + 3]) = ((byte)at, (byte)(at >> 8), (byte)at, (byte)(at >> 8));
            var sample = Brr(waves[i]);
            sample.CopyTo(ram, at);
            at += sample.Length;
        }
        if (at > Song) throw new InvalidOperationException("the samples are too long");

        foreach (var (register, value) in ((int, int)[])[(0x0C, 0x50), (0x1C, 0x50), (0x5D, Directory >> 8), (0x6C, 0x20)]) dsp[register] = (byte)value;
        if (echo) foreach (var (register, value) in ((int, int)[])[(0x2C, 0x30), (0x3C, 0x30), (0x0D, 0x48), (0x4D, 0x0B), (0x6D, EchoBuffer >> 8), (0x7D, 4), (0x0F, 0x7F), (0x6C, 0x00)]) dsp[register] = (byte)value;
        Instrument(Lead, Pulse, 42, 34, 0xFE, 0xB0);
        Instrument(Harmony, Square, 12, 24, 0xFE, 0xB2);
        Instrument(Bass, Triangle, 52, 52, 0xFF, 0xEE);
        Instrument(Chord, Pulse, 20, 12, 0xFF, 0x74);
        Instrument(Snare, Noise, 34, 34, 0xFF, 0x18);
        Instrument(Hat, Noise, 10, 16, 0xFF, 0x1C);

        var song = new List<byte>();
        int Pitch(int step) => root + scale[(step % scale.Length + scale.Length) % scale.Length] + 12 * (int)Math.Floor((double)step / scale.Length);
        for (var eighth = 0; eighth < bars.Length * 8; eighth++) {
            int bar = eighth / 8, beat = eighth % 8, chord = chords[bar] - '0', keys = 0;
            void Note(int voice, int note) {
                // 0x1000 plays 32000 samples per second, and the waves have 32 samples.
                var pitch = (int)Math.Min(0x3FFF, 440 * Math.Pow(2, (note - 69) / 12.0) * 4.096);
                song.AddRange([(byte)(voice * 16 + 2), (byte)pitch, (byte)(voice * 16 + 3), (byte)(pitch >> 8)]);
                keys |= 1 << voice;
            }
            if (bars[bar][beat] is var letter and not '.') {
                Note(Lead, Pitch(letter - 'a'));
                if (beat % 4 == 0) Note(Harmony, Pitch(letter - 'a' - 2));
            }
            if (beat is 0 or 3 or 4 or 6) Note(Bass, Pitch(chord) - 24 + (beat == 4 ? 12 : 0));
            Note(Chord, Pitch(chord + (beat % 4) switch { 0 => 0, 1 or 3 => 2, _ => 4 }) - 12);
            if (!echo) {
                if (beat is 2 or 6) Note(Snare, 88);
                Note(Hat, 106);
            }
            song.AddRange([0x4C, (byte)keys, (byte)(0x80 | ticks)]);
        }
        song.Add(0xFF);
        if (Song + song.Count > EchoBuffer) throw new InvalidOperationException("the song is too long");
        song.ToArray().CopyTo(ram, Song);

        // The file: header with title and artist, memory, sound chip registers
        var file = new byte[0x10200];
        "SNES-SPC700 Sound File Data v0.30"u8.CopyTo(file);
        (file[0x21], file[0x22], file[0x23], file[0x24]) = (26, 26, 26, 30);
        (file[0x25], file[0x26], file[0x2B]) = (Program & 0xFF, Program >> 8, 0xEF); // program counter, stack
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(file, 0x2E);
        "SNES games in C#"u8.CopyTo(file.AsSpan(0x4E));
        "120"u8.CopyTo(file.AsSpan(0xA9));
        "5000"u8.CopyTo(file.AsSpan(0xAC));
        "Snes.Art"u8.CopyTo(file.AsSpan(0xB1));
        ram.CopyTo(file, 0x100);
        dsp.CopyTo(file, 0x10100);
        return file;

        void Instrument(int voice, int wave, int left, int right, int adsr1, int adsr2) {
            foreach (var (offset, value) in ((int, int)[])[(0, left), (1, right), (4, wave), (5, adsr1), (6, adsr2)]) dsp[voice * 16 + offset] = (byte)value;
        }
    }

    /// <summary>Compresses a looped wave: blocks of 16 samples with 4 bits each, and one scale per block.</summary>
    private static byte[] Brr(double[] wave) {
        var result = new List<byte>();
        for (var start = 0; start < wave.Length; start += 16) {
            var block = wave[start..(start + 16)].Select(v => (int)(v * 14000)).ToArray();
            var range = Enumerable.Range(1, 12).First(r => r == 12 || block.All(v => v >> (r - 1) is >= -8 and <= 7));
            var last = start + 16 >= wave.Length;
            result.Add((byte)(range << 4 | (last ? 3 : 0)));
            for (var i = 0; i < 16; i += 2) result.Add((byte)((Nibble(block[i]) << 4) | Nibble(block[i + 1])));
            int Nibble(int v) => Math.Clamp((int)Math.Round(v / Math.Pow(2, range - 1)), -8, 7) & 15;
        }
        return [.. result];
    }
}
