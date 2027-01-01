using System.Text;

namespace Snes.Roslyn;

/// <summary>Turns file names into identifiers. Shared with snesc, which must come to the same result.</summary>
internal static class AssetNames {
    /// <summary>True for music that is a snapshot of the sound processor (.spc) instead of a module (.it).</summary>
    public static bool IsSnapshot(string path) => path.EndsWith(".spc", System.StringComparison.OrdinalIgnoreCase);

    /// <summary>"forest-back 2.png" becomes "ForestBack2".</summary>
    public static string FromFile(string path) {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        var text = new StringBuilder();
        var upper = true;
        foreach (var c in name) {
            var valid = c < 128 && char.IsLetterOrDigit(c);
            if (!valid) { upper = true; continue; }
            if (text.Length == 0 && char.IsDigit(c)) text.Append('_');
            text.Append(upper ? char.ToUpperInvariant(c) : c);
            upper = false;
        }
        return text.Length == 0 ? "Asset" : text.ToString();
    }
}
