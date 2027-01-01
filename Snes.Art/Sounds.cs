using Snes.Build;

/// <summary>Synthesizes the sound effects and songs.</summary>
static class Sounds {
    private const int Rate = 16000;
    private static readonly Random random = new(1);

    private static double Square(double phase, double duty = 0.5) => phase % 1 < duty ? 1 : -1;

    public static void SaveAll(string folder) {
        Save("jump", 0.22, t => Sweep(t, 220, 2600) * (1 - t / 0.22));
        Save("coin", 0.32, t => Square(t * (t < 0.07 ? 988 : 1319)) * Math.Exp(-7 * Math.Max(0, t - 0.07)));
        Save("hit", 0.30, t => (random.NextDouble() * 2 - 1) * Math.Exp(-9 * t) * 0.7 + Sweep(t, 300, -900) * Math.Exp(-12 * t) * 0.5);
        Save("laser", 0.20, t => Sweep(t, 1800, -7500) * (1 - t / 0.20));
        Save("select", 0.10, t => Square(t * 880, 0.25) * (1 - t / 0.10));

        void Save(string name, double seconds, Func<double, double> wave) {
            var data = Enumerable.Range(0, (int)(seconds * Rate)).Select(i => (short)(Math.Clamp(wave((double)i / Rate), -1, 1) * 20000)).ToArray();
            using var w = new BinaryWriter(File.Create(Path.Combine(folder, name + ".wav")));
            w.Write("RIFF"u8); w.Write(36 + data.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(data.Length * 2);
            foreach (var v in data) w.Write(v);
        }
        static double Sweep(double t, double from, double slope) => Square(from * t + slope * t * t / 2);
    }

    // Sample numbers in the songs
    private const int Lead = 1, Bass = 2, Kick = 3, Snare = 4, Hat = 5, Pad = 6;

    private static ItSample[] Instruments() {
        // One cycle of 32 samples at this rate is the note C-5 (523 Hz), which is number 60.
        const int rate = 16744;
        short[] Make(int count, Func<int, double> f) => [.. Enumerable.Range(0, count).Select(i => (short)(Math.Clamp(f(i), -1, 1) * 24000))];
        return [
            new("lead", Make(5600, i => (Square(i / 32.0, 0.25) * 0.6 + Math.Sin(i / 32.0 * 2 * Math.PI) * 0.4) * Math.Exp(-i / 1700.0)), rate),
            new("bass", Make(64, i => 1 - 4 * Math.Abs(i / 64.0 - 0.5)), rate, LoopStart: 0),
            new("kick", Make(1600, i => Math.Sin(2 * Math.PI * (30 * i / 16744.0 + 9 * (1 - Math.Exp(-i / 300.0)))) * Math.Exp(-i / 500.0)), rate),
            new("snare", Make(1920, i => (random.NextDouble() * 2 - 1) * Math.Exp(-i / 450.0) + Math.Sin(i * 0.07) * Math.Exp(-i / 250.0) * 0.5), rate),
            new("hat", Make(640, i => (random.NextDouble() * 2 - 1) * Math.Exp(-i / 120.0)), rate),
            new("pad", Make(32, i => Math.Sin(i / 32.0 * 2 * Math.PI) * 0.7 + Math.Sin(i / 16.0 * 2 * Math.PI) * 0.2), rate, LoopStart: 0),
        ];
    }

    /// <summary>A song of 64-row patterns with one chord per 16 rows. Melodies are lists of scale steps, '.' is a rest.</summary>
    private static byte[] Song(string title, int tempo, int root, int[] scale, string[] chords, string[] melodies, bool drums) {
        int Pitch(int step) => root + scale[(step % scale.Length + scale.Length) % scale.Length] + 12 * (int)Math.Floor((double)step / scale.Length);
        var patterns = new List<(int, IReadOnlyList<ItNote>)>();
        for (var p = 0; p < melodies.Length; p++) {
            var notes = new List<ItNote>();
            for (var bar = 0; bar < 4; bar++) {
                var chord = chords[p % chords.Length][bar] - '0';
                for (var eighth = 0; eighth < 8; eighth++) {
                    var row = bar * 16 + eighth * 2;
                    if (eighth is 0 or 3 or 4 or 6) notes.Add(new(row, 0, Pitch(chord) - 24 + (eighth == 4 ? 12 : 0) + 12, Bass, 40));
                    else if (eighth is 2 or 5 or 7) notes.Add(new(row, 0, ItNote.Cut, 0));
                    notes.Add(new(row, 1, Pitch(chord + (eighth % 4) switch { 0 => 0, 1 => 2, 2 => 4, _ => 2 }), Lead, 18));
                    var m = melodies[p][bar * 8 + eighth];
                    if (m != '.') notes.Add(new(row, 2, Pitch(m - 'a') + 12, Lead, 44));
                    if (!drums) continue;
                    if (eighth is 0 or 5) notes.Add(new(row, 3, 60, Kick, 56));
                    if (eighth is 2 or 6) notes.Add(new(row, 3, 60, Snare, 40));
                    notes.Add(new(row, 4, 60, Hat, eighth % 2 == 0 ? 20 : 12));
                }
                notes.Add(new(bar * 16, 5, Pitch(chord), Pad, 14));
                notes.Add(new(bar * 16, 6, Pitch(chord + 2), Pad, 14));
            }
            patterns.Add((64, notes));
        }
        return ItFile.Create(title, Instruments(), patterns, [.. Enumerable.Range(0, melodies.Length).Select(i => (byte)i)], 3, tempo);
    }

    public static void SaveSongs(string folder) {
        int[] major = [0, 2, 4, 5, 7, 9, 11], minor = [0, 2, 3, 5, 7, 8, 10];
        // Melody letters: a is the root, h the octave. Eight per bar, four bars per line.
        File.WriteAllBytes(Path.Combine(folder, "overworld.it"), Song("overworld", 125, 60, major, ["0453", "0433"], [
            "a.ce.ec." + "b.dg.gd." + "c.eh.he." + "f.dc.ba.",
            "e.eg.ec." + "d.dg.bd." + "c.ca.ce." + "f.fe.d..",
            "h.gh.ec." + "g.fg.db." + "a.cf.ca." + "a.bc.dc.",
            "h.hg.ge." + "g.gf.fd." + "e.fg.af." + "g...g...",
        ], drums: true));
        File.WriteAllBytes(Path.Combine(folder, "starlight.it"), Song("starlight", 95, 57, minor, ["0536", "0354"], [
            "a...e..." + "c..f.a.." + "d...f..." + "g..f.e..",
            "h...g..." + "e..d.c.." + "a...c..." + "b..e.b..",
        ], drums: false));
    }
}
