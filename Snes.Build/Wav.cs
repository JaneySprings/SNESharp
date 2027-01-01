using System.Text;

namespace Snes.Build;

internal static class Wav {
    /// <summary>Reads a PCM .wav file as mono and resamples it.</summary>
    public static short[] Load(string file, int rate) {
        using var r = new BinaryReader(File.OpenRead(file));
        if (r.BaseStream.Length < 44 || Tag() != "RIFF") throw new BuildError("not a WAV file", file);
        r.ReadInt32();
        if (Tag() != "WAVE") throw new BuildError("not a WAV file", file);
        int channels = 0, sourceRate = 0, bits = 0;
        double[]? samples = null;
        while (samples == null) {
            if (r.BaseStream.Position + 8 > r.BaseStream.Length) throw new BuildError("has no sound data", file);
            var (tag, size) = (Tag(), r.ReadInt32());
            var next = r.BaseStream.Position + size + (size & 1);
            if (tag == "fmt ") {
                if (r.ReadUInt16() is not (1 or 0xFFFE)) throw new BuildError("only uncompressed PCM WAV files are supported", file);
                (channels, sourceRate) = (r.ReadUInt16(), r.ReadInt32());
                r.ReadInt32(); r.ReadUInt16();
                bits = r.ReadUInt16();
                if (bits is not (8 or 16)) throw new BuildError("only 8 and 16-bit WAV files are supported", file);
            } else if (tag == "data" && channels > 0) {
                samples = new double[size / (bits / 8) / channels];
                for (var i = 0; i < samples.Length; i++) {
                    for (var c = 0; c < channels; c++) samples[i] += bits == 8 ? (r.ReadByte() - 128) * 256 : r.ReadInt16();
                    samples[i] /= channels;
                }
            }
            r.BaseStream.Position = Math.Min(next, r.BaseStream.Length);
        }
        var result = new short[(int)((long)samples.Length * rate / sourceRate)];
        for (var i = 0; i < result.Length; i++) {
            var at = (double)i * sourceRate / rate;
            var a = (int)at;
            var b = Math.Min(a + 1, samples.Length - 1);
            result[i] = (short)Math.Clamp(samples[a] + (samples[b] - samples[a]) * (at - a), short.MinValue, short.MaxValue);
        }
        return result;

        string Tag() => Encoding.ASCII.GetString(r.ReadBytes(4));
    }
}
