using System.Text;

namespace Snes.Build;

/// <summary>A sample for <see cref="ItFile"/>: 16-bit mono.</summary>
public sealed record ItSample(string Name, short[] Data, int Rate, int LoopStart = -1);

/// <summary>One note event. Note 60 is C-5, which plays the sample at its own rate.</summary>
public readonly record struct ItNote(int Row, int Channel, int Note, int Sample, int Volume = 64) {
    /// <summary>Note value that cuts the channel.</summary>
    public const int Cut = 254;
}

/// <summary>Writes Impulse Tracker modules, the input format of the SNES music converter.</summary>
public static class ItFile {
    /// <summary>The title inside a module, or the file name if it is empty.</summary>
    public static string ReadTitle(string path) {
        using var file = File.OpenRead(path);
        var header = new byte[30];
        var count = file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        var title = count < header.Length ? "" : new string([.. Encoding.Latin1.GetString(header, 4, 26).Split('\0')[0].Trim().Where(c => c is >= ' ' and <= '~')]);
        return title != "" ? title : new string([.. Path.GetFileNameWithoutExtension(path).Where(c => c is >= ' ' and <= '~')]);
    }

    /// <summary>Creates a module that plays the patterns in the given order.</summary>
    public static byte[] Create(string title, IReadOnlyList<ItSample> samples, IReadOnlyList<(int Rows, IReadOnlyList<ItNote> Notes)> patterns, byte[] orders, int speed, int tempo) {
        var output = new MemoryStream();
        var w = new BinaryWriter(output);
        var orderCount = orders.Length + 1;
        w.Write("IMPM"u8); w.Write(Fixed(title, 26)); w.Write((ushort)0x1004);
        w.Write((ushort)orderCount); w.Write((ushort)samples.Count); w.Write((ushort)samples.Count); w.Write((ushort)patterns.Count);
        w.Write((ushort)0x0214); w.Write((ushort)0x0200);
        w.Write((ushort)0x0D); // stereo, instruments, linear slides. The converter reads notes only through instruments.
        w.Write((ushort)0); w.Write((byte)128); w.Write((byte)48); w.Write((byte)speed); w.Write((byte)tempo);
        w.Write((byte)128); w.Write((byte)0); w.Write((ushort)0); w.Write(0); w.Write(0);
        for (var i = 0; i < 64; i++) w.Write((byte)(i < 8 ? 32 : 160)); // centred; channels above 8 are off
        for (var i = 0; i < 64; i++) w.Write((byte)64);
        w.Write(orders); w.Write((byte)255);
        var table = output.Position;
        for (var i = 0; i < samples.Count * 2 + patterns.Count; i++) w.Write(0);
        var offsets = new List<int>();
        var dataPointers = new List<long>();
        for (var i = 0; i < samples.Count; i++) { // one instrument for each sample
            offsets.Add((int)output.Position);
            w.Write("IMPI"u8); w.Write(Fixed(samples[i].Name, 12)); w.Write(0); // no new note actions
            w.Write((ushort)256); w.Write((byte)0); w.Write((byte)60); w.Write((byte)128); w.Write((byte)(32 | 128)); w.Write((ushort)0);
            w.Write((ushort)0x0214); w.Write((byte)1); w.Write((byte)0); w.Write(Fixed(samples[i].Name, 26)); w.Write(new byte[6]);
            for (var note = 0; note < 120; note++) { w.Write((byte)note); w.Write((byte)(i + 1)); }
            w.Write(new byte[3 * 82 + 4]); // unused envelopes
        }
        foreach (var s in samples) {
            offsets.Add((int)output.Position);
            var loop = s.LoopStart >= 0;
            w.Write("IMPS"u8); w.Write(Fixed(s.Name, 12)); w.Write((byte)0);
            w.Write((byte)64); w.Write((byte)(1 | 2 | (loop ? 16 : 0))); w.Write((byte)64); w.Write(Fixed(s.Name, 26));
            w.Write((byte)1); w.Write((byte)32);
            w.Write(s.Data.Length); w.Write(loop ? s.LoopStart : 0); w.Write(loop ? s.Data.Length : 0); w.Write(s.Rate);
            w.Write(0); w.Write(0); dataPointers.Add(output.Position); w.Write(0); w.Write(0);
        }
        foreach (var (rows, notes) in patterns) {
            offsets.Add((int)output.Position);
            var packed = new MemoryStream();
            for (var row = 0; row < rows; row++) {
                foreach (var n in notes.Where(n => n.Row == row).OrderBy(n => n.Channel)) {
                    packed.WriteByte((byte)(n.Channel + 1 | 128));
                    if (n.Note == ItNote.Cut) { packed.WriteByte(1); packed.WriteByte(ItNote.Cut); continue; }
                    packed.Write([7, (byte)n.Note, (byte)n.Sample, (byte)n.Volume]);
                }
                packed.WriteByte(0);
            }
            w.Write((ushort)packed.Length); w.Write((ushort)rows); w.Write(0); w.Write(packed.ToArray());
        }
        for (var i = 0; i < samples.Count; i++) {
            var at = output.Position;
            foreach (var v in samples[i].Data) w.Write(v);
            output.Position = dataPointers[i]; w.Write((int)at);
            output.Position = output.Length;
        }
        output.Position = table;
        foreach (var o in offsets) w.Write(o);
        return output.ToArray();
    }

    private static byte[] Fixed(string text, int size) {
        var bytes = new byte[size];
        Encoding.ASCII.GetBytes(text.Length < size ? text : text[..(size - 1)], bytes);
        return bytes;
    }
}
