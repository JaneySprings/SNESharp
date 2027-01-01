using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Snes.Build.Debugger;

/// <summary>Something that a name or an expression stands for: a place in memory, or a number.</summary>
/// <param name="First">For a part of a long array, the index of its first element.</param>
internal sealed record Value(string Type, int Address, long? Number = null, int First = 0) {
    public bool IsPlace => Number == null;
}

/// <summary>A function call on the stack. All addresses of variables are relative to <paramref name="Stack"/>.</summary>
internal sealed record Frame(DebugInfo.Function Function, DebugInfo.Statement Statement, int Stack) {
    public int CallerStack => Stack + Function.Locals + 3 + Function.Arguments;
}

/// <summary>Reads and writes C# values in the memory of the console, and evaluates simple expressions.</summary>
internal sealed class Values(DebugInfo info, Target target) {
    private const int Part = 100;

    // ------------------------------------------------------------------ the stack

    public List<Frame> Stack(int address, int stack) {
        var frames = new List<Frame>();
        while (frames.Count < 64 && info.Functions.Find(f => f.Address <= address && address < f.End) is { } function) {
            if (function.Statements.LastOrDefault(s => s.Address <= address) is not { } statement) break;
            var frame = new Frame(function, statement, stack);
            frames.Add(frame);
            // The processor saves the address of the last byte of the call.
            address = Pointer(target.Read(stack + function.Locals + 1, 3));
            stack = frame.CallerStack;
        }
        return frames;
    }

    // ------------------------------------------------------------------ names

    public IEnumerable<(string Name, Value Value)> Locals(Frame frame) => frame.Function.Variables
        .Where(v => v.FromLine == 0 || v.FromLine <= frame.Statement.Line && frame.Statement.Line <= v.ToLine)
        .Select(v => (v.Name, Dereference(new Value(v.Type, frame.Stack + v.Address))));

    public IEnumerable<(string Name, Value Value)> Statics(string owner) => info.Statics.Where(s => s.Owner == owner).Select(s => (s.Name, new Value(s.Type, s.Address)));

    public IEnumerable<string> Owners => info.Statics.Select(s => s.Owner).Distinct().Order(StringComparer.Ordinal);

    private Value? Find(string name, Frame? frame) {
        if (name is "true" or "false") return new Value("bool", 0, name == "true" ? 1 : 0);
        if (frame == null) return null;
        // The innermost of several variables with the same name is the one that was declared last.
        if (Locals(frame).LastOrDefault(l => l.Name == name) is { Value: { } local }) return local;
        if (Locals(frame).FirstOrDefault(l => l.Name == "this") is { Value: { } self } && Member(self, name) is { } field) return field;
        return Static(frame.Function.Owner, name);
    }

    private Value? Static(string owner, string name) {
        if (info.Statics.Find(s => s.Owner == owner && s.Name == name) is { } s) return new Value(s.Type, s.Address);
        if (info.Constants.Find(c => c.Owner == owner && c.Name == name) is { } c) return new Value(c.Type, 0, c.Value);
        return info.Enums.TryGetValue(owner, out var e) && e.Members.TryGetValue(name, out var number) ? new Value("E:" + owner, 0, number) : null;
    }

    private Value? Member(Value value, string name) => value.Type.StartsWith("S:", StringComparison.Ordinal) && info.Structs[value.Type[2..]].Fields.Find(f => f.Name == name) is { } f
        ? new Value(f.Type, value.Address + f.Address) : null;

    /// <summary>"ref" variables are pointers in the ROM, but C# does not show that.</summary>
    private Value Dereference(Value value) => value.Type[0] == '&' ? new Value(value.Type[1..], Pointer(target.Read(value.Address, 3))) : value;

    private static int Pointer(byte[] b) => b[0] | b[1] << 8 | b[2] << 16;

    // ------------------------------------------------------------------ values

    private (int[] Lengths, string Element) Array(string type) {
        var end = type.IndexOf(']');
        return (type[1..end].Split(',').Select(int.Parse).ToArray(), type[(end + 1)..]);
    }

    private int SizeOf(string type) => type[0] switch {
        '&' or '*' or 'F' => 4,
        '[' => Array(type) is var (lengths, element) ? lengths.Aggregate(1, (a, b) => a * b) * SizeOf(element) : 0,
        'S' => info.Structs[type[2..]].Size,
        'E' => SizeOf(info.Enums[type[2..]].Underlying),
        _ => type switch { "byte" or "sbyte" or "bool" or "char" => 1, "long" or "ulong" or "string" => 4, _ => 2 },
    };

    public long Number(Value value) {
        if (value.Number is { } known) return known;
        var type = value.Type[0] == 'E' ? info.Enums[value.Type[2..]].Underlying : value.Type;
        if (type[0] is '[' or 'S' or '*' or 'F' or '?' || type == "string") throw new BuildError($"a value of type {TypeName(value.Type)} is not a number");
        var b = target.Read(value.Address, SizeOf(type));
        return type switch {
            "byte" or "bool" or "char" => b[0], "sbyte" => (sbyte)b[0],
            "ushort" or "uint" => BinaryPrimitives.ReadUInt16LittleEndian(b), "short" or "int" => BinaryPrimitives.ReadInt16LittleEndian(b),
            "ulong" => BinaryPrimitives.ReadUInt32LittleEndian(b), _ => BinaryPrimitives.ReadInt32LittleEndian(b),
        };
    }

    public void Assign(Value place, long number) {
        if (!place.IsPlace) throw new BuildError("only variables can be changed");
        Number(place); // checks the type
        if (place.Address >> 16 is not (0x7E or 0x7F or 0x00) || place.Address is >= 0x2000 and < 0x10000) throw new BuildError("this value is in the ROM and cannot be changed");
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, place.Type == "bool" && number != 0 ? 1 : number);
        target.Write(place.Address, bytes[..SizeOf(place.Type)]);
    }

    public string TypeName(string type) => type[0] switch {
        '&' => "ref " + TypeName(type[1..]), '*' => TypeName(type[1..]) + "[]", 'F' => "delegate", '?' => "unknown type",
        '[' => TypeName(Array(type).Element) + "[" + string.Join(", ", Array(type).Lengths) + "]",
        'S' => info.Structs[type[2..]].Name, 'E' => type[2..], _ => type,
    };

    public string Format(Value value) {
        switch (value.Type[0]) {
            case 'S' or '[': return "{" + TypeName(value.Type) + "}";
            case '?': return "{unknown type}";
            case '*': return Pointer(target.Read(value.Address, 3)) is var start and not 0 ? $"{{{TypeName(value.Type)} at 0x{start:X6}}}" : "null";
            case 'F':
                var address = Pointer(target.Read(value.Address, 3));
                return address == 0 ? "null" : "{" + (info.Functions.Find(f => f.Address == address)?.FullName ?? $"0x{address:X6}") + "}";
            case 'E': return FormatEnum(info.Enums[value.Type[2..]], Number(value));
        }
        if (value.Type == "string") return Text(Pointer(target.Read(value.Address, 3)));
        var number = Number(value);
        return value.Type switch {
            "bool" => number != 0 ? "true" : "false",
            "char" => number is >= 32 and < 127 ? $"{number} '{(char)number}'" : number.ToString(CultureInfo.InvariantCulture),
            _ => number.ToString(CultureInfo.InvariantCulture),
        };
    }

    private static string FormatEnum(DebugInfo.EnumType type, long number) {
        if (type.Members.FirstOrDefault(m => m.Value == number) is { Key: { } name }) return name;
        if (type.Flags && number != 0) {
            var rest = number;
            var names = new List<string>();
            foreach (var (member, bits) in type.Members) if (bits != 0 && (rest & bits) == bits) { names.Add(member); rest &= ~bits; }
            if (rest == 0) return string.Join(" | ", names);
        }
        return number.ToString(CultureInfo.InvariantCulture);
    }

    private string Text(int address) {
        if (address == 0) return "null";
        var text = new StringBuilder();
        while (text.Length < 256) {
            foreach (var b in target.Read(address + text.Length, 32)) {
                if (b == 0) return $"\"{text}\"";
                text.Append((char)b);
            }
        }
        return $"\"{text}...\"";
    }

    public bool HasChildren(Value value) => value.Type[0] is 'S' or '[';

    public IEnumerable<(string Name, Value Value)> Children(Value value) {
        if (value.Type[0] == 'S') return info.Structs[value.Type[2..]].Fields.Select(f => (f.Name, new Value(f.Type, value.Address + f.Address)));
        if (value.Type[0] != '[') return [];
        var (lengths, element) = Array(value.Type);
        // Long arrays come in parts.
        if (lengths[0] > 2 * Part) {
            return Enumerable.Range(0, (lengths[0] + Part - 1) / Part).Select(i => {
                var count = Math.Min(Part, lengths[0] - i * Part);
                var type = $"[{string.Join(",", lengths.Skip(1).Prepend(count))}]{element}";
                return ($"[{i * Part}..{i * Part + count - 1}]", new Value(type, Element(value, i * Part).Address, First: i * Part));
            });
        }
        return Enumerable.Range(0, lengths[0]).Select(i => ($"[{value.First + i}]", Element(value, i)));
    }

    private Value Element(Value array, long index) {
        if (array.Type[0] == '*') return new Value(array.Type[1..], Pointer(target.Read(array.Address, 3)) + (int)index * SizeOf(array.Type[1..]));
        if (array.Type[0] != '[') throw new BuildError($"a value of type {TypeName(array.Type)} has no elements");
        var (lengths, element) = Array(array.Type);
        if (index < 0 || index >= lengths[0]) throw new BuildError($"the index {index} is outside of the array, which has {lengths[0]} elements");
        var type = lengths.Length == 1 ? element : $"[{string.Join(",", lengths.Skip(1))}]{element}";
        return new Value(type, array.Address + (int)index * SizeOf(type));
    }

    // ------------------------------------------------------------------ expressions

    /// <summary>
    /// Names, numbers, members, elements and the operators of C#, also "a = b". Methods cannot be called: that would need
    /// code in the ROM that is not there.
    /// </summary>
    public Value Evaluate(string expression, Frame? frame) {
        var tokens = Tokens(expression);
        var at = 0;
        var result = Assignment();
        if (at < tokens.Count) throw Unexpected();
        return result;

        string Next() => at < tokens.Count ? tokens[at] : "";
        bool Take(string token) { if (Next() != token) return false; at++; return true; }
        void Expect(string token) { if (!Take(token)) throw Unexpected(); }
        BuildError Unexpected() => new(at < tokens.Count ? $"'{tokens[at]}' is not possible here. Only names, fields, elements and operators can be evaluated." : "the expression is not complete");

        Value Assignment() {
            var left = Choice();
            if (!Take("=")) return left;
            Assign(left, Number(Assignment()));
            return left;
        }

        Value Choice() {
            var condition = Binary(0);
            if (!Take("?")) return condition;
            var yes = Choice();
            Expect(":");
            var no = Choice();
            return Number(condition) != 0 ? yes : no;
        }

        Value Binary(int level) {
            if (level == Operators.Length) return Unary();
            var left = Binary(level + 1);
            while (Operators[level].Contains(Next())) {
                var symbol = tokens[at++];
                if (symbol is "&&" or "||") {
                    // Reads the right side in any case, but it must not fail when C# would not look at it.
                    var decided = Number(left) != 0 == (symbol == "||");
                    var start = at;
                    try { var right = Binary(level + 1); left = Bool(decided ? symbol == "||" : Number(right) != 0); }
                    catch (BuildError) when (decided) { at = start; Skip(level + 1); left = Bool(symbol == "||"); }
                    continue;
                }
                var (a, b) = (Number(left), Number(Binary(level + 1)));
                if (symbol is "/" or "%" && b == 0) throw new BuildError("division by zero");
                left = symbol switch {
                    "|" => Same(a | b), "^" => Same(a ^ b), "&" => Same(a & b), "==" => Bool(a == b), "!=" => Bool(a != b), "<" => Bool(a < b), ">" => Bool(a > b),
                    "<=" => Bool(a <= b), ">=" => Bool(a >= b), "<<" => Int(a << (int)b), ">>" => Int(a >> (int)b),
                    "+" => Int(a + b), "-" => Int(a - b), "*" => Int(a * b), "/" => Int(a / b), _ => Int(a % b),
                };
                Value Same(long n) => left.Type[0] == 'E' || left.Type == "bool" ? new Value(left.Type, 0, n) : Int(n);
            }
            return left;
        }

        void Skip(int level) {
            // To the end of the operand: the next operator that binds less, outside of brackets.
            var lower = Operators.Take(level).SelectMany(o => o).Append("?").Append(":").Append(")").Append("]").Append("=").ToHashSet();
            for (var depth = 0; at < tokens.Count && (depth > 0 || !lower.Contains(tokens[at])); at++) depth += tokens[at] is "(" or "[" ? 1 : tokens[at] is ")" or "]" ? -1 : 0;
        }

        Value Unary() {
            if (Take("-")) return Int(-Number(Unary()));
            if (Take("+")) return Int(Number(Unary()));
            if (Take("~")) return Int(~Number(Unary()));
            if (Take("!")) return Bool(Number(Unary()) == 0);
            return Postfix();
        }

        Value Postfix() {
            Value? value;
            if (Take("(")) { value = Choice(); Expect(")"); }
            else {
                var name = Next();
                if (name == "") throw Unexpected();
                at++;
                if (char.IsDigit(name[0])) value = Int(Literal(name));
                else if (name[0] == '\'' && name.Length == 3) value = new Value("char", 0, name[1]);
                else if (!char.IsLetter(name[0]) && name[0] != '_') { at--; throw Unexpected(); }
                else {
                    value = Find(name, frame);
                    // Class.Field or Enum.Member
                    if (value == null && Next() == "." && at + 1 < tokens.Count && Static(name, tokens[at + 1]) is { } other) { value = other; at += 2; }
                    if (value == null) throw new BuildError($"there is no variable '{name}' here. Properties, methods and unused fields do not exist in the ROM as such.");
                }
            }
            while (true) {
                if (Take(".")) {
                    var name = Next();
                    if (name == "Length" && value.Type[0] == '[') value = Int(Array(value.Type).Lengths.Aggregate(1, (a, b) => a * b));
                    else value = Member(value, name) ?? throw new BuildError($"{TypeName(value.Type)} has no field '{name}'. Properties and methods cannot be evaluated.");
                    at++;
                } else if (Take("[")) {
                    do value = Element(value, Number(Choice())); while (Take(","));
                    Expect("]");
                } else return value;
            }
        }
    }

    private static readonly string[][] Operators = [["||"], ["&&"], ["|"], ["^"], ["&"], ["==", "!="], ["<", ">", "<=", ">="], ["<<", ">>"], ["+", "-"], ["*", "/", "%"]];

    private static Value Int(long n) => new("int", 0, n);
    private static Value Bool(bool b) => new("bool", 0, b ? 1 : 0);

    private static long Literal(string text) {
        text = text.Replace("_", "");
        var ok = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n)
            : text.StartsWith("0b", StringComparison.OrdinalIgnoreCase) ? long.TryParse(text[2..], NumberStyles.BinaryNumber, CultureInfo.InvariantCulture, out n)
            : long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        return ok ? n : throw new BuildError($"'{text}' is not a whole number");
    }

    private static List<string> Tokens(string text) {
        var tokens = new List<string>();
        for (var i = 0; i < text.Length;) {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            var start = i;
            if (char.IsLetterOrDigit(text[i]) || text[i] == '_') while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
            else if (text[i] == '\'' && i + 2 < text.Length && text[i + 2] == '\'') i += 3;
            else i += i + 1 < text.Length && text.Substring(i, 2) is "&&" or "||" or "==" or "!=" or "<=" or ">=" or "<<" or ">>" ? 2 : 1;
            tokens.Add(text[start..i]);
        }
        return tokens;
    }
}
