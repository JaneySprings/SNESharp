namespace Snes.Build;

/// <summary>Collects machine code for the sound processor. Opcodes are written as bytes, jump targets as names.</summary>
internal sealed class Spc700(int origin) {
    private readonly List<byte> code = [];
    private readonly Dictionary<string, int> labels = [];
    private readonly List<(int At, string Label, int Offset, bool Relative)> fixes = [];

    public int Here => origin + code.Count;
    public int this[string label] => labels[label];

    public Spc700 Label(string name) { labels.Add(name, Here); return this; }
    public Spc700 Emit(params byte[] bytes) { code.AddRange(bytes); return this; }

    /// <summary>A branch: the last operand byte is the distance to the label.</summary>
    public Spc700 Branch(byte opcode, string label) { code.Add(opcode); fixes.Add((code.Count, label, 0, true)); code.Add(0); return this; }

    /// <summary>An instruction with a 16-bit address.</summary>
    public Spc700 Absolute(byte opcode, string label, int offset = 0) { code.Add(opcode); fixes.Add((code.Count, label, offset, false)); code.AddRange([0, 0]); return this; }

    /// <summary>mov dp,#value</summary>
    public Spc700 Set(byte address, int value) => Emit(0x8F, (byte)value, address);

    /// <summary>Writes a register of the sound chip (DSP).</summary>
    public Spc700 Dsp(byte register, int value) => Set(0xF2, register).Set(0xF3, value);

    public byte[] ToArray() {
        foreach (var (at, label, offset, relative) in fixes) {
            var target = labels[label] + offset;
            if (relative) {
                var distance = target - (origin + at + 1);
                if (distance is < -128 or > 127) throw new InvalidOperationException($"'{label}' is too far away");
                code[at] = (byte)distance;
            } else (code[at], code[at + 1]) = ((byte)target, (byte)(target >> 8));
        }
        return [.. code];
    }
}
