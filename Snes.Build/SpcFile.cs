using System.Text;

namespace Snes.Build;

/// <summary>
/// An .spc file: a snapshot of the sound processor while it plays a song, with its 64 KB of memory, the sound chip and the
/// processor registers. The song brings its own player program, so any song of any game works. To play it, the console
/// uploads the memory, and a small loader restores the registers and continues where the snapshot was taken.
/// </summary>
internal sealed class SpcFile {
    public const int PageSize = 256;
    // The routine that ends the song, and behind it the loader. snes_spc.asm uploads exactly 256 bytes.
    private const int StopSize = 56;
    public const int UploadSize = 256;

    /// <summary>The console writes this to the four ports to end a song.</summary>
    private static readonly byte[] StopRequest = [0xC5, 0x3A, 0xA9, 0x5C];

    private readonly byte[] ram, dsp, file;

    public string Title { get; }
    public string Artist { get; }
    /// <summary>False if the player program has no known main loop. Then nothing can end the song.</summary>
    public bool CanStop { get; }
    /// <summary>Where the stop routine and the loader go. They are part of <see cref="Page"/>, too.</summary>
    public int Address { get; }
    public int LoaderAddress => Address + StopSize;
    public byte[] Loader => ram[Address..(Address + UploadSize)];
    /// <summary>Values that the song's own game had written to the ports, often the number of the song.</summary>
    public byte[] Ports => file[(0x100 + 0xF4)..(0x100 + 0xF8)];

    public SpcFile(string path) {
        file = File.ReadAllBytes(path);
        if (file.Length < 0x10180 || !Encoding.ASCII.GetString(file, 0, 27).Equals("SNES-SPC700 Sound File Data", StringComparison.Ordinal))
            throw new BuildError("this is not an .spc file", path);
        ram = file[0x100..0x10100];
        dsp = file[0x10100..0x10180];
        Title = Tag(0x2E, 32) is { Length: > 0 } title ? title : Ascii(Path.GetFileNameWithoutExtension(path));
        Artist = ArtistTag();

        // Both programs that are added to the song go to memory that it does not use: a long run of equal bytes.
        Address = FindFree(path);
        if (StopRoutine(Address, out var hook) is { } stop) {
            stop.CopyTo(ram, Address);
            // "wait for the timer" becomes "call the routine that also looks at the ports"
            (ram[hook], ram[hook + 1], ram[hook + 2], ram[hook + 3]) = (0x3F, (byte)Address, (byte)(Address >> 8), 0x00);
            CanStop = true;
        }
        BuildLoader().CopyTo(ram, LoaderAddress);
    }

    /// <summary>A page of sound memory, 1 to 255. Page 0 contains registers and is sent in another way.</summary>
    public byte[] Page(int number) => ram[(number * PageSize)..((number + 1) * PageSize)];

    /// <summary>The variables in page 0, without the registers behind them.</summary>
    public byte[] PageZero => ram[..0xF0];

    /// <summary>Registers of the sound chip, still silent: no new notes, and muted. The loader sets these two at the end.</summary>
    public byte[] ChipRegisters => [.. dsp.Select((v, i) => i switch { 0x4C => (byte)0, 0x6C => (byte)0x60, _ => v })];

    private string Tag(int offset, int length) => Ascii(Encoding.Latin1.GetString(file, offset, length).Split('\0')[0].Trim());

    // The tag exists in two layouts. In the text layout the artist comes one byte later.
    private string ArtistTag() {
        if (file[0x23] != 0x1A) return "";
        return Tag(file[0xB0] is >= (byte)' ' and not (>= (byte)'0' and <= (byte)'9') ? 0xB0 : 0xB1, 31);
    }

    private static string Ascii(string text) => new([.. text.Select(c => c is >= ' ' and <= '~' ? c : '?')]);

    private int FindFree(string path) {
        // The song overwrites its echo buffer all the time.
        int echoStart = dsp[0x6D] << 8, echoEnd = echoStart + Math.Max(4, (dsp[0x7D] & 15) << 11);
        var echo = (dsp[0x6C] & 0x20) == 0;
        // Below 0x400 there are variables, and 0xFFC0 and up is shared with the processor's start program.
        const int top = 0xFFC0;
        var (best, bestLength) = (0, 0);
        for (int start = 0x400, at = start + 1; at <= top; at++) {
            if (at < top && ram[at] == ram[start] && !(echo && at >= echoStart && at < echoEnd)) continue;
            if (at - start > bestLength) (best, bestLength) = (start, at - start);
            start = at;
        }
        // The data before it may end with the same byte, so keep a distance. Not more: the song may use the end for echo.
        var spare = bestLength - UploadSize;
        return spare >= 9 ? best + Math.Min(spare, 32) : throw new BuildError($"the song leaves {bestLength} bytes of sound memory free, but the loader needs {UploadSize + 9}", path);
    }

    /// <summary>
    /// Finds the loop in which the player waits for a timer: "mov y,$FD / beq" or the same with another register or timer.
    /// Players by Nintendo, by hobbyists (AddMusic) and many others have it.
    /// </summary>
    private byte[]? StopRoutine(int address, out int hook) {
        var pc = file[0x25] | file[0x26] << 8;
        hook = -1;
        for (var at = 0x200; at < 0xFFBC; at++) {
            if (ram[at] is not (0xEB or 0xE4 or 0xF8) || ram[at + 1] is not (>= 0xFD and <= 0xFF) || ram[at + 2] != 0xF0 || ram[at + 3] != 0xFC) continue;
            if (Math.Abs(at - pc) < 0x400 && (hook < 0 || Math.Abs(at - pc) < Math.Abs(hook - pc))) hook = at;
        }
        // The snapshot must not continue in the middle of the replaced instructions.
        if (hook < 0 || pc == hook + 1 || pc == hook + 3) return null;
        var load = ram[hook];
        var compare = load switch { 0xEB => (byte)0xAD, 0xE4 => (byte)0x68, _ => (byte)0xC8 };
        var code = new Spc700(address).Label("wait");
        for (byte i = 0; i < 4; i++) code.Emit(load, (byte)(0xF4 + i), compare, StopRequest[i]).Branch(0xD0, "timer");
        code.Dsp(0x6C, 0x60).Dsp(0x5C, 0xFF).Dsp(0x7D, 0) // silence; echo length 0, see BuildLoader
            .Set(0xF1, 0xB0)                     // clears the ports, shows the start program
            .Emit(0x5F, 0xC0, 0xFF)              // jmp $FFC0: as after power-on
            .Label("timer").Emit(load, ram[hook + 1]).Branch(0xF0, "wait")
            .Emit(0x6F);                         // ret
        var bytes = code.ToArray();
        return bytes.Length <= StopSize ? bytes : throw new InvalidOperationException("the stop routine is too long");
    }

    /// <summary>
    /// The loader runs on the sound processor. Ports: 0 is a counter, 1 a command (0 fill, 1 copy, 2 start, 3 write one
    /// byte in page 0), 2 a page or address, 3 a value. While copying, ports 2 and 3 carry the data. See snes_spc.asm for the other side.
    /// </summary>
    private byte[] BuildLoader() {
        int pc = file[0x25] | file[0x26] << 8, flags = dsp[0x6C];
        if (CanStop) pc = HookedStart(pc);
        var code = new Spc700(LoaderAddress);
        code.Emit(0x20)                                                         // clrp
            .Dsp(0x6C, 0x60).Dsp(0x5C, 0xFF)                                     // silence, no echo
            // The chip keeps the old echo length for up to 1/4 second. If the next song turned echo on in this time, it
            // would be written over the program. The upload takes longer than that, so set it to 0 before.
            .Dsp(0x7D, 0)
            .Set(0xF8, 0).Emit(0xCD, 0xF1)                                       // pointer in $F8, mov x,#$F1 (first counter)
            .Set(0xF5, 0xA5)                                                     // "ready"
            .Label("next").Emit(0x3E, 0xF4).Branch(0xD0, "next")                 // cmp x,$F4
            .Emit(0xE4, 0xF6, 0xC4, 0xF9, 0xE4, 0xF7).Absolute(0xC5, "value", 1) // page, value
            .Emit(0xEB, 0xF5, 0xD8, 0xF4, 0x7D, 0x48, 0x02, 0x5D)                // mov y,$F5; answer; x ^= 2
            .Emit(0xAD, 0x01).Branch(0xF0, "copy").Emit(0xAD, 0x02).Branch(0xF0, "start").Branch(0xB0, "poke") // cmp y,#
            .Label("value").Emit(0xE8, 0x00, 0x8D, 0x00)                         // mov a,#value; mov y,#0
            .Label("fill").Emit(0xD7, 0xF8, 0xFC).Branch(0xD0, "fill").Branch(0x2F, "next")
            .Label("copy").Emit(0x8D, 0x00)
            .Label("word").Emit(0x7E, 0xF4).Branch(0xD0, "word")                 // cmp y,$F4
            .Emit(0xE4, 0xF6, 0xD7, 0xF8, 0xE4, 0xF7, 0xCB, 0xF4, 0xFC, 0xD7, 0xF8, 0xFC).Branch(0xD0, "word").Branch(0x2F, "next")
            .Label("poke").Emit(0xEB, 0xF9).Set(0xF9, 0).Absolute(0xE5, "value", 1).Emit(0xD7, 0xF8).Branch(0x2F, "next")
            .Label("start");
        code.Set(0xF1, 0).Set(0xFA, ram[0xFA]).Set(0xFB, ram[0xFB]).Set(0xFC, ram[0xFC])
            .Set(0xF5, 0x5A)                                                     // "send the port values"
            .Label("ports").Emit(0xE4, 0xF4, 0x68, Ports[0]).Branch(0xD0, "ports")
            .Set(0xF4, 0).Set(0xF5, 0).Set(0xF6, 0).Set(0xF7, 0)
            .Set(0xF8, ram[0xF8]).Set(0xF9, ram[0xF9])
            .Set(0xF1, ram[0xF1] & 0x87)
            .Dsp(0x6C, flags).Dsp(0x4C, dsp[0x4C]).Set(0xF2, ram[0xF2])
            .Emit(0xCD, file[0x2B], 0xBD, 0xE8, file[0x2A], 0x2D)                // stack pointer, push flags
            .Emit(0xE8, file[0x27], 0xCD, file[0x28], 0x8D, file[0x29], 0x8E)    // a, x, y, pop flags
            .Emit(0x5F, (byte)pc, (byte)(pc >> 8));
        var bytes = code.ToArray();
        return bytes.Length <= UploadSize - StopSize ? bytes : throw new InvalidOperationException($"the .spc loader is too long: {bytes.Length}");
    }

    // In the middle of the replaced loop, continue at its beginning.
    private int HookedStart(int pc) => pc >= 2 && ram[pc - 2] == 0x3F && ram[pc + 1] == 0x00 && (ram[pc - 1] | ram[pc] << 8) == Address ? pc - 2 : pc;
}
