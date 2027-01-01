using System.Globalization;

namespace Snes.Build;

/// <summary>How much of the cartridge and of the console's memory a game needs, from the symbols that the linker writes.</summary>
internal sealed class MemoryUse {
    private const int FastStart = 0x7E2000, LibraryStart = 0x7E8000, LargeStart = 0x7F0000, RamEnd = 0x800000;

    private sealed record Section(string Name, int Start, int End) {
        public int Size => End - Start;
    }

    private readonly List<Section> sections = [];

    public MemoryUse(IEnumerable<string> lines) {
        var starts = new List<(int Address, string Name)>();
        var ends = new List<(int Address, string Name)>();
        foreach (var line in lines) {
            var parts = line.Split(' ', 2);
            if (parts.Length != 2 || !int.TryParse(parts[0].Replace(":", ""), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var address)) continue;
            if (parts[1].StartsWith("SECTIONSTART_")) starts.Add((address, parts[1]["SECTIONSTART_".Length..]));
            else if (parts[1].StartsWith("SECTIONEND_")) ends.Add((address, parts[1]["SECTIONEND_".Length..]));
        }
        // Several sections can have the same name. They do not overlap, so the first start belongs to the first end.
        var endsByName = ends.ToLookup(e => e.Name, e => e.Address);
        foreach (var group in starts.GroupBy(s => s.Name, s => s.Address))
            sections.AddRange(group.Order().Zip(endsByName[group.Key].Order(), (start, end) => new Section(group.Key, start, end)));
    }

    /// <summary>The linker does not report variables that do not fit: it puts them over other ones. RamPlacement should prevent that.</summary>
    public void Check() {
        var ram = sections.Where(s => s.Size > 0 && s.Start is >= FastStart and < RamEnd).OrderBy(s => s.Start).ToList();
        for (var i = 1; i < ram.Count; i++)
            if (ram[i].Start < ram[i - 1].End) throw new BuildError($"not enough RAM: {ram[i - 1].Name} and {ram[i].Name} overlap at ${ram[i].Start:X6}");
    }

    /// <summary>The lines for the build output. Video memory is missing: the running game decides what it loads.</summary>
    /// <param name="romSize">Size of the file, which is the size of the cartridge.</param>
    public IEnumerable<string> Summary(long romSize) {
        var rom = sections.Where(s => s.Start < FastStart && (s.Start & 0x8000) != 0).Sum(s => s.Size);
        // PVSnesLib's buffers are not counted: games cannot have that memory.
        var fast = sections.Where(s => s.Start is >= FastStart and < LibraryStart || s.Name == ".high_game").Sum(s => s.Size);
        var large = sections.Where(s => s.Start is >= LargeStart and < RamEnd).Sum(s => s.Size);
        yield return $"ROM   {Kilobytes(rom)} ({romSize / 1024}) of {RomBuilder.LargestRom / 1024} KB";
        yield return $"RAM   {Kilobytes(fast)} of {RamPlacement.FastSize / 1024} KB fast, {Kilobytes(large)} of {RamPlacement.LargeSize / 1024} KB large";
    }

    public static string Kilobytes(int bytes) => bytes == 0 ? "0" : Math.Max(0.1, bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture);
}
