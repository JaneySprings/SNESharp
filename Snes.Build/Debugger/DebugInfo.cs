using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Snes.Build.Debugger;

/// <summary>What the debugger knows about a ROM. Written next to it as "game.debug.json".</summary>
internal sealed class DebugInfo {
    public List<string> Files { get; set; } = [];
    public List<Function> Functions { get; set; } = [];
    public List<Variable> Statics { get; set; } = [];
    public List<Constant> Constants { get; set; } = [];
    public Dictionary<string, StructType> Structs { get; set; } = [];
    public Dictionary<string, EnumType> Enums { get; set; } = [];

    internal sealed class Function {
        public string CName { get; set; } = "";
        public string Owner { get; set; } = "";
        public string Name { get; set; } = "";
        public int File { get; set; }
        public int FromLine { get; set; }
        public int ToLine { get; set; }
        public int Address { get; set; }
        public int End { get; set; }
        /// <summary>Bytes of local variables below the return address.</summary>
        public int Locals { get; set; }
        /// <summary>Bytes of arguments above the return address.</summary>
        public int Arguments { get; set; }
        public List<Variable> Variables { get; set; } = [];
        public List<Statement> Statements { get; set; } = [];
        public string FullName => Owner + "." + Name;
    }

    internal sealed class Statement {
        public int Address { get; set; }
        public int Line { get; set; }
        public int Column { get; set; }
        public int EndLine { get; set; }
        public int EndColumn { get; set; }
    }

    /// <summary>Address is relative to the stack pointer for the variables of a function, and absolute for static fields.</summary>
    internal sealed class Variable {
        public string CName { get; set; } = "";
        public string Owner { get; set; } = "";
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public int Address { get; set; }
        public int FromLine { get; set; }
        public int ToLine { get; set; }
    }

    internal sealed class Constant {
        public string Owner { get; set; } = "";
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public long Value { get; set; }
    }

    internal sealed class StructType {
        public string Name { get; set; } = "";
        public int Size { get; set; }
        public List<Variable> Fields { get; set; } = [];
    }

    internal sealed class EnumType {
        public string Underlying { get; set; } = "";
        public bool Flags { get; set; }
        public Dictionary<string, long> Members { get; set; } = [];
    }

    public static string PathFor(string rom) => Path.ChangeExtension(rom, ".debug.json");

    public static DebugInfo Read(string rom) {
        var path = PathFor(rom);
        if (!File.Exists(path)) throw new BuildError("the ROM has no debug information. Build it in the Debug configuration, or set <SnesDebug>true</SnesDebug>.", rom);
        return JsonSerializer.Deserialize<DebugInfo>(File.ReadAllText(path))!;
    }

    public void Write(string rom) => File.WriteAllText(PathFor(rom), JsonSerializer.Serialize(this));
}

/// <summary>
/// Collects the debug information while a ROM is built. The C compiler has no line numbers in its output, so each marked
/// statement gets a call of a function that does not exist, and the call is replaced by a label in the compiler's output.
/// The place of a variable on the stack is found in the same way, by passing its address to such a function.
/// </summary>
internal sealed partial class DebugBuilder {
    private readonly DebugInfo info = new();
    private readonly List<DebugInfo.Statement> statements = [];

    /// <summary>Takes the list off the program and replaces the marks by calls.</summary>
    public string Prepare(string source, string list) {
        DebugInfo.Function? function = null;
        DebugInfo.StructType? type = null;
        foreach (var line in list.Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
            var p = line.Split('|');
            switch (p[0]) {
                case "file": info.Files.Add(line[5..]); break;
                case "function": info.Functions.Add(function = new() { CName = p[1], Owner = p[2], Name = p[3], File = Number(p[4]), FromLine = Number(p[5]), ToLine = Number(p[6]) }); break;
                case "var": function!.Variables.Add(new() { CName = p[1], Name = p[2], Type = p[3], FromLine = Number(p[4]), ToLine = Number(p[5]) }); break;
                case "static": info.Statics.Add(new() { CName = p[1], Owner = p[2], Name = p[3], Type = p[4] }); break;
                case "constant": info.Constants.Add(new() { Owner = p[1], Name = p[2], Type = p[3], Value = long.Parse(p[4], CultureInfo.InvariantCulture) }); break;
                case "struct": info.Structs[p[1]] = type = new() { Name = p[2] }; break;
                case "field": type!.Fields.Add(new() { CName = p[1], Name = p[2], Type = p[3] }); break;
                case "enum":
                    var members = new Dictionary<string, long>();
                    foreach (var m in p[4].Split(',', StringSplitOptions.RemoveEmptyEntries)) members[m.Split('=')[0]] = long.Parse(m.Split('=')[1], CultureInfo.InvariantCulture);
                    info.Enums[p[1]] = new() { Underlying = p[2], Flags = p[3] == "1", Members = members };
                    break;
            }
        }
        var functions = info.Functions.ToDictionary(f => f.CName);
        DebugInfo.Function current = null!;
        return Mark().Replace(source, m => {
            if (m.Groups[1].Success) {
                current = functions[m.Groups[1].Value];
                return "dbg_begin(); " + string.Concat(current.Variables.Select((v, i) => $"dbg_var_{i}(&{v.CName}); ")) + $"dbg_end_{current.CName}();";
            }
            var s = new DebugInfo.Statement { Line = Number(m.Groups[2].Value), Column = Number(m.Groups[3].Value), EndLine = Number(m.Groups[4].Value), EndColumn = Number(m.Groups[5].Value) };
            current.Statements.Add(s);
            statements.Add(s);
            return $"dbg_line_{statements.Count - 1}();";
        });
    }

    /// <summary>A C file whose only content is the sizes of the structs and the offsets of their fields.</summary>
    public string LayoutSource(string source) {
        // The types are at the top of the program, in front of the first thing that is not one.
        var types = Typedefs().Match(source).Value;
        var values = info.Structs.SelectMany(s => s.Value.Fields.Select(f => $"(u16)&(({s.Key} *)0)->{f.CName}").Prepend($"sizeof({s.Key})"));
        return "#include \"snes_rt.h\"\n" + types + "\nconst u16 dbg_layout[] = { " + string.Join(", ", values) + " };\n";
    }

    public void ReadLayout(string assembly) {
        var bytes = Layout().Match(assembly).Groups[1].Value;
        var values = HexByte().Matches(bytes).Select(m => Convert.ToInt32(m.Groups[1].Value, 16)).Chunk(2).Select(b => b[0] | b[1] << 8).GetEnumerator();
        foreach (var s in info.Structs.Values) {
            s.Size = Next();
            foreach (var f in s.Fields) f.Address = Next();
        }
        int Next() => values.MoveNext() ? values.Current : throw new BuildError("cannot read the layout of the structs for the debugger");
    }

    /// <summary>Replaces the calls by labels, and reads the places of the variables.</summary>
    public string ReadAssembly(string assembly) {
        foreach (Match m in Frame().Matches(assembly))
            if (info.Functions.Find(f => f.CName == m.Groups[1].Value) is { } f) f.Locals = Number(m.Groups[2].Value);
        assembly = Variables().Replace(assembly, m => {
            var function = info.Functions.First(f => f.CName == m.Groups[2].Value);
            foreach (Match v in Variable().Matches(m.Groups[1].Value)) {
                var variable = function.Variables[Number(v.Groups[2].Value)];
                variable.Address = Number(v.Groups[1].Value) + function.Locals + 1;
                // The return address takes 3 bytes, the arguments follow.
                if (Number(v.Groups[1].Value) >= 3) function.Arguments = Math.Max(function.Arguments, Number(v.Groups[1].Value) - 3 + SizeOf(variable.Type));
            }
            return "";
        });
        return Lines().Replace(assembly, "$1:\n");
    }

    private int SizeOf(string type) => type.StartsWith("E:", StringComparison.Ordinal) ? SizeOf(info.Enums[type[2..]].Underlying) : type[0] is '&' or '*' or 'F' ? 4 : type switch {
        "byte" or "sbyte" or "bool" or "char" => 1, "long" or "ulong" or "string" => 4, _ => 2,
    };

    /// <summary>Fills in the addresses that the linker has chosen.</summary>
    public DebugInfo Finish(IEnumerable<string> symbols) {
        var addresses = new Dictionary<string, int>();
        foreach (var line in symbols) {
            var p = line.Replace(":", "").Split(' ');
            if (p.Length == 2 && int.TryParse(p[0], NumberStyles.HexNumber, null, out var address)) addresses.TryAdd(p[1], address);
        }
        for (var i = 0; i < statements.Count; i++) statements[i].Address = addresses.GetValueOrDefault("dbg_line_" + i);
        var ends = addresses.Where(a => a.Key.StartsWith("SECTIONEND_.", StringComparison.Ordinal)).Select(a => a.Value).Order().ToList();
        foreach (var f in info.Functions) {
            f.Address = addresses.GetValueOrDefault(f.CName);
            f.End = ends.Find(e => e > f.Address);
            f.Statements.RemoveAll(s => s.Address == 0);
        }
        info.Functions.RemoveAll(f => f.Address == 0);
        foreach (var s in info.Statics) s.Address = addresses.GetValueOrDefault(s.CName);
        info.Statics.RemoveAll(s => s.Address == 0);
        return info;
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"/\*@(?:vars (\w+)|(\d+):(\d+):(\d+):(\d+))\*/")] private static partial Regex Mark();
    [GeneratedRegex(@"(?<=#include ""snes_rt.h""\n\n)(?:typedef struct \{\n(?:    .*\n)*\} \w+;\n|typedef .*\n)*")] private static partial Regex Typedefs();
    [GeneratedRegex(@"^dbg_layout:(.*(?:\n\.db.*)*)", RegexOptions.Multiline)] private static partial Regex Layout();
    [GeneratedRegex(@"\$([0-9a-fA-F]+)")] private static partial Regex HexByte();
    [GeneratedRegex(@"^\.define __(\w+)_locals (\d+)", RegexOptions.Multiline)] private static partial Regex Frame();
    [GeneratedRegex(@"^jsr\.l dbg_begin\n((?:.*\n)*?)jsr\.l dbg_end_(\w+)\n", RegexOptions.Multiline)] private static partial Regex Variables();
    [GeneratedRegex(@"adc #\((-?\d+) \+ __\w+_locals \+ 1\)\n(?:(?!jsr\.l).*\n)*jsr\.l dbg_var_(\d+)\n")] private static partial Regex Variable();
    [GeneratedRegex(@"^jsr\.l (dbg_line_\d+)\n", RegexOptions.Multiline)] private static partial Regex Lines();
}
