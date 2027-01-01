using System.Buffers.Binary;
using System.IO.Compression;

/// <summary>A small RGBA picture with a few drawing functions. Colours are 0xRRGGBB, -1 is transparent.</summary>
sealed class Canvas(int width, int height) {
    private readonly int[] pixels = Enumerable.Repeat(-1, width * height).ToArray();

    public int this[int x, int y] {
        get => x < 0 || y < 0 || x >= width || y >= height ? -1 : pixels[y * width + x];
        set { if (x >= 0 && y >= 0 && x < width && y < height) pixels[y * width + x] = value; }
    }

    public void Rect(int x, int y, int w, int h, int color) {
        for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) this[i, j] = color;
    }

    public void Ellipse(double cx, double cy, double rx, double ry, int color) {
        for (var y = (int)(cy - ry); y <= cy + ry; y++)
            for (var x = (int)(cx - rx); x <= cx + rx; x++)
                if (Math.Pow((x + 0.5 - cx) / rx, 2) + Math.Pow((y + 0.5 - cy) / ry, 2) <= 1) this[x, y] = color;
    }

    /// <summary>Draws rows of characters; each character is looked up in the palette.</summary>
    public void Text(int x, int y, string rows, Dictionary<char, int> palette) {
        foreach (var (row, j) in rows.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select((r, j) => (r, j)))
            for (var i = 0; i < row.Length; i++) if (row[i] != '.') this[x + i, y + j] = palette[row[i]];
    }

    public void Save(string path) {
        var raw = new byte[height * (width * 4 + 1)];
        for (var y = 0; y < height; y++) {
            for (var x = 0; x < width; x++) {
                var c = pixels[y * width + x];
                if (c >= 0) BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(y * (width * 4 + 1) + 1 + x * 4), (uint)c << 8 | 255);
            }
        }
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(raw);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        Chunk("IHDR", header); Chunk("IDAT", packed.ToArray()); Chunk("IEND", []);

        void Chunk(string name, byte[] data) {
            byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(name), .. data];
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length); file.Write(number);
            file.Write(body);
            var crc = 0xFFFFFFFF;
            foreach (var b in body) { crc ^= b; for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc); file.Write(number);
        }
    }
}
