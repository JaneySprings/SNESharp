using System.Text.RegularExpressions;

namespace Snes.Build;

/// <summary>
/// Decides where the variables of a game are in RAM. The C compiler puts all of them into one block in bank $7E, which
/// PVSnesLib's buffers limit to 24 KB. This uses the rest of the memory as well:
/// <code>
/// 7E:2000-7FFF  fast   24 KB, together with the variables of the library
/// 7E:8000-AFFF         buffers of PVSnesLib
/// 7E:B000-FFFF  fast   20 KB
/// 7F:0000-FFFF  large  64 KB, together with arrays that have initial values
/// </code>
/// Code reaches a variable in bank $7E with shorter instructions. Elements with a calculated index take the same time.
/// </summary>
internal sealed partial class RamPlacement {
    public const int FastSize = LowSize + HighSize, LargeSize = 0x10000;
    private const int LowSize = 0x6000, HighSize = 0x5000;
    private const int Library = 64; // small variables in the library's object files

    private sealed record Variable(string Name, int Size);

    private List<Variable> low = [], high = [], large = [];

    /// <param name="assembly">What the C compiler wrote for the game, before the optimizer. Only that one shortens instructions, and only for variables in ".bss".</param>
    /// <param name="wishes">The [Ram] attributes: names and areas.</param>
    /// <param name="others">Bytes that variables of other C files need in the first area.</param>
    public string MoveLarge(string assembly, IReadOnlyDictionary<string, string> wishes, int others) {
        var block = Block().Match(assembly);
        if (!block.Success) return assembly;
        var all = Variables(block.Groups[1].Value);
        var initialized = Initialized().Matches(assembly).Sum(m => Variables(m.Groups[1].Value).Sum(v => v.Size));
        large = [.. all.Where(v => wishes.GetValueOrDefault(v.Name) == "Large")];
        var fast = all.Except(large).ToList();
        // Without an attribute, variables move only if they have to, the largest first.
        foreach (var next in fast.Where(v => !wishes.ContainsKey(v.Name)).OrderByDescending(v => v.Size).ToList()) {
            if (FitsFast(fast, others)) break;
            if (initialized + large.Sum(v => v.Size) + next.Size > LargeSize) continue;
            fast.Remove(next);
            large.Add(next);
        }
        if (!FitsFast(fast, others)) throw Full("fast", fast, fast.Sum(v => v.Size) + others, FastSize, " in pieces of 24 KB and 20 KB");
        if (initialized + large.Sum(v => v.Size) > LargeSize) throw Full("large", large, initialized + large.Sum(v => v.Size), LargeSize, "");
        if (large.Count == 0) return assembly;
        return assembly.Replace(block.Value, Section(".bss", "BANK $7e SLOT 2", fast) + Section(".large_game", "BANK $7f SLOT 3", large));
    }

    /// <summary>Divides the fast variables into the two free parts of bank $7E, after the optimizer.</summary>
    public string SplitFast(string assembly) => high.Count == 0 ? assembly
        : Block().Replace(assembly, Section(".bss", "BANK $7e SLOT 2", low) + Section(".high_game", "BANK $7e SLOT 2 ORGA $B000 FORCE", high), 1);

    /// <summary>The sections that the game has to clear when it starts.</summary>
    public IEnumerable<string> Sections {
        get {
            if (high.Count > 0) yield return ".high_game";
            if (large.Count > 0) yield return ".large_game";
        }
    }

    public static int SizeOfBlock(string assembly) => Variables(Block().Match(assembly).Groups[1].Value).Sum(v => v.Size);

    private bool FitsFast(List<Variable> fast, int others) {
        var free = LowSize - others - Library;
        low = [];
        high = [];
        if (fast.Sum(v => v.Size) <= free) { low = fast; return true; }
        var inLow = new HashSet<Variable>();
        foreach (var v in fast.OrderByDescending(v => v.Size)) {
            if (v.Size > free) continue;
            free -= v.Size;
            inLow.Add(v);
        }
        low = [.. fast.Where(inLow.Contains)];
        high = [.. fast.Where(v => !inLow.Contains(v))];
        return high.Sum(v => v.Size) <= HighSize;
    }

    private static BuildError Full(string area, List<Variable> variables, int needed, int size, string detail) =>
        new($"the variables need {MemoryUse.Kilobytes(needed)} KB of {area} RAM, but it has {size / 1024} KB{detail}. The largest: "
            + string.Join(", ", variables.OrderByDescending(v => v.Size).Take(3).Select(v => $"{v.Name} ({MemoryUse.Kilobytes(v.Size)} KB)")));

    private static List<Variable> Variables(string lines) => [.. Line().Matches(lines).Select(m => new Variable(m.Groups[1].Value, int.Parse(m.Groups[2].Value)))];

    private static string Section(string name, string place, List<Variable> variables) =>
        variables.Count == 0 ? "" : $".RAMSECTION \"{name}\" {place}\n{string.Concat(variables.Select(v => $"{v.Name} dsb {v.Size}\n"))}.ENDS\n";

    [GeneratedRegex(@"^\.RAMSECTION ""\.bss"" [^\n]*\n(.*?)^\.ENDS\n?", RegexOptions.Multiline | RegexOptions.Singleline)] private static partial Regex Block();
    [GeneratedRegex(@"^\.RAMSECTION ""[^""\n]*\.data"" [^\n]*\n(.*?)^\.ENDS", RegexOptions.Multiline | RegexOptions.Singleline)] private static partial Regex Initialized();
    [GeneratedRegex(@"^\s*(\S+) dsb (\d+)", RegexOptions.Multiline)] private static partial Regex Line();
}
