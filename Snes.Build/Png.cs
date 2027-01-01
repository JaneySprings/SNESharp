using System.Buffers.Binary;
using System.IO.Compression;

namespace Snes.Build;

/// <summary>A decoded picture. Indexed files keep their palette order.</summary>
internal sealed class Picture {
    public required int Width, Height;
    /// <summary>SNES colour (15 bits) per pixel, or -1 if transparent.</summary>
    public required int[] Pixels;
    /// <summary>Palette index per pixel, for indexed files.</summary>
    public byte[]? Indices;
    /// <summary>SNES colours of the palette, for indexed files.</summary>
    public int[]? Palette;

    private static int ToSnes(int r, int g, int b) => (r >> 3) | (g >> 3 << 5) | (b >> 3 << 10);

    public static Picture Load(string path) {
        var data = File.ReadAllBytes(path);
        if (data.Length < 33 || data[1] != 'P' || data[2] != 'N' || data[3] != 'G') throw new BuildError("not a PNG file", path);
        int width = 0, height = 0, depth = 0, kind = 0;
        byte[] palette = [], alpha = [];
        using var packed = new MemoryStream();
        for (var at = 8; at + 8 <= data.Length;) {
            var size = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(at));
            var name = System.Text.Encoding.ASCII.GetString(data, at + 4, 4);
            var chunk = data.AsSpan(at + 8, size);
            switch (name) {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(chunk);
                    height = BinaryPrimitives.ReadInt32BigEndian(chunk[4..]);
                    (depth, kind) = (chunk[8], chunk[9]);
                    if (chunk[12] != 0) throw new BuildError("interlaced PNG files are not supported", path);
                    break;
                case "PLTE": palette = chunk.ToArray(); break;
                case "tRNS": alpha = chunk.ToArray(); break;
                case "IDAT": packed.Write(chunk); break;
            }
            at += size + 12;
        }
        if (depth == 16) throw new BuildError("16-bit PNG files are not supported, save it with 8 bits per channel", path);
        var channels = kind switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new BuildError("unknown PNG colour type", path) };
        var bits = depth * channels;
        var stride = (width * bits + 7) / 8;
        var step = Math.Max(1, bits / 8);
        packed.Position = 0;
        using var unpacked = new ZLibStream(packed, CompressionMode.Decompress);
        var rows = new byte[height][];
        var previous = new byte[stride];
        for (var y = 0; y < height; y++) {
            var filter = unpacked.ReadByte();
            var row = new byte[stride];
            unpacked.ReadExactly(row);
            for (var i = 0; i < stride; i++) {
                int a = i >= step ? row[i - step] : 0, b = previous[i], c = i >= step ? previous[i - step] : 0;
                row[i] += (byte)(filter switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => Paeth(a, b, c), _ => 0 });
            }
            rows[y] = previous = row;
        }
        var picture = new Picture { Width = width, Height = height, Pixels = new int[width * height] };
        if (kind == 3) {
            picture.Indices = new byte[width * height];
            picture.Palette = [.. palette.Chunk(3).Select(p => ToSnes(p[0], p[1], p[2]))];
        }
        for (var y = 0; y < height; y++) {
            for (var x = 0; x < width; x++) {
                var row = rows[y];
                int r, g, b, a = 255;
                if (channels == 1) {
                    var v = depth == 8 ? row[x] : row[x * depth / 8] >> (8 - depth - x * depth % 8) & ((1 << depth) - 1);
                    if (kind == 3) {
                        picture.Indices![y * width + x] = (byte)v;
                        (r, g, b) = (palette[v * 3], palette[v * 3 + 1], palette[v * 3 + 2]);
                        if (v < alpha.Length) a = alpha[v];
                    } else r = g = b = v * 255 / ((1 << depth) - 1);
                } else {
                    var i = x * channels;
                    (r, g, b) = channels >= 3 ? (row[i], row[i + 1], row[i + 2]) : (row[i], row[i], row[i]);
                    if (channels is 2 or 4) a = row[i + channels - 1];
                }
                picture.Pixels[y * width + x] = a < 128 ? -1 : ToSnes(r, g, b);
            }
        }
        return picture;

        static int Paeth(int a, int b, int c) {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }
}
