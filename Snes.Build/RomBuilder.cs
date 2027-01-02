using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;
using Snes.Build.Debugger;
using Snes.Roslyn;

namespace Snes.Build;

/// <summary>
/// "snesc rom": takes the C program out of the game assembly, converts the assets, and runs the PVSnesLib toolchain.
/// Called by Snes.Sdk.targets after the C# compiler.
/// </summary>
internal static partial class RomBuilder {
    private const int SoundRate = 16000;
    private const int SoundBank = 5;
    public const int LargestRom = 128 * 0x8000;

    private sealed record Asset(string Kind, string Name, string File, Dictionary<string, string> Options) {
        public string Get(string key, string fallback) => Options.TryGetValue(key, out var v) && v != "" ? v : fallback;
        public int Number(string key, int fallback) => int.TryParse(Get(key, fallback.ToString()), out var n) ? n : throw new BuildError($"{key} must be a number", File);
    }

    public static int Run(Options options) {
        var work = Path.GetFullPath(options.Need("work"));
        var rom = Path.GetFullPath(options.Need("out"));
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(Path.GetDirectoryName(rom)!);

        var source = ReadProgram(options.Need("assembly"));
        var assets = File.ReadAllLines(options.Need("assets")).Where(l => l != "").Select(ParseAsset).ToList();
        foreach (var clash in assets.GroupBy(a => a.Name).Where(g => g.Count() > 1))
            throw new BuildError($"two assets are called '{clash.Key}'. Set the Name attribute on one of them.", clash.Last().File);

        var assembly = new StringBuilder(".include \"hdr.asm\"\n\n");
        var bytes = WriteAssets(assets, work, assembly);
        bytes += WriteSounds(assets, work, assembly, out var soundObject);
        bytes += WriteSnapshots(assets.Where(a => a.Kind == "Music" && AssetNames.IsSnapshot(a.File)).ToList(), work, assembly);
        File.WriteAllText(Path.Combine(work, "assets.asm"), assembly.ToString());

        // Code of a typical game stays below 128 KB. Cartridge sizes are powers of two.
        var banks = 8;
        while (banks * 0x8000 < bytes + 0x20000) banks *= 2;
        if (banks * 0x8000 > LargestRom) throw new BuildError($"the assets take {bytes / 1024} KB; a cartridge holds 4 MB");
        WriteHeader(work, options.Get("title", "SNES GAME"), banks, int.Parse(options.Get("sram", "0")), options.Get("region", "ntsc"));

        // A program that was compiled for debugging has a list of its functions and variables at the end.
        const string marker = "\n/*@debug*/\n";
        var list = source.IndexOf(marker, StringComparison.Ordinal);
        debug = list < 0 ? null : new DebugBuilder();
        if (debug != null) source = debug.Prepare(source[..list], source[(list + marker.Length)..]);
        File.WriteAllText(Path.Combine(work, "game.c"), source);
        foreach (var file in (string[])["snes_rt.c", "snes_rt.h", "snes_spc.asm", "snes_sprite.asm", "snes_tiles.asm", "snes_upload.asm"]) File.Copy(Path.Combine(Paths.Native, file), Path.Combine(work, file), overwrite: true);
        var objects = new List<string> { "game.obj", "snes_rt.obj", "snes_spc.obj", "snes_sprite.obj", "snes_tiles.obj", "snes_upload.obj", "assets.obj" };
        if (debug != null) {
            File.WriteAllText(Path.Combine(work, "layout.c"), debug.LayoutSource(source));
            debug.ReadLayout(File.ReadAllText(CompileToAssembly(work, "layout")));
        }
        CompileC(work, "snes_rt");
        Assemble(work, "snes_spc");
        Assemble(work, "snes_sprite");
        Assemble(work, "snes_tiles");
        Assemble(work, "snes_upload");
        foreach (var extra in options.Get("native").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            var name = "native_" + Path.GetFileNameWithoutExtension(extra);
            File.Copy(extra, Path.Combine(work, name + Path.GetExtension(extra)), overwrite: true);
            if (Path.GetExtension(extra) == ".c") CompileC(work, name); else Assemble(work, name);
            objects.Add(name + ".obj");
        }
        ramWishes = RamWish().Matches(source).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        CompileC(work, "game"); // last, because its variables get the memory that the other files leave
        File.AppendAllText(Path.Combine(work, "assets.asm"), ClearRam());
        Assemble(work, "assets");
        if (soundObject) { Assemble(work, "soundbank"); objects.Add("soundbank.obj"); }
        var memory = Link(work, objects, rom);
        // Printed by Snes.Sdk.targets, also if the ROM is up to date and this program does not run.
        File.WriteAllLines(Path.Combine(work, "memory.txt"), memory.Summary(new FileInfo(rom).Length));
        return 0;
    }

    private static Asset ParseAsset(string line) {
        var parts = line.Split('|');
        if (parts.Length < 4) throw new BuildError("bad asset list: " + line);
        var options = parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
        if (!File.Exists(parts[2])) throw new BuildError("file not found", parts[2]);
        return new Asset(parts[0], parts[1] == "" ? AssetNames.FromFile(parts[2]) : parts[1], parts[2], options);
    }

    /// <summary>Reads the argument of [assembly: SnesProgram("...")] without loading the assembly.</summary>
    private static string ReadProgram(string path) {
        using var pe = new PEReader(File.OpenRead(path));
        var reader = pe.GetMetadataReader();
        foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes()) {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var parent = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
            if (parent.Kind != HandleKind.TypeReference || reader.GetString(reader.GetTypeReference((TypeReferenceHandle)parent).Name) != "SnesProgramAttribute") continue;
            var blob = reader.GetBlobReader(attribute.Value);
            blob.ReadUInt16();
            return blob.ReadSerializedString() ?? "";
        }
        throw new BuildError("the assembly contains no translated program. Is the Snes.Roslyn analyzer loaded?", path);
    }

    // ------------------------------------------------------------------ assets

    private static int WriteAssets(List<Asset> assets, string work, StringBuilder asm) {
        var total = 0;
        // Tiles with the same PaletteGroup share one palette. The engine recognizes it by the number of the group, from 1 on.
        var grouped = assets.Where(a => a.Kind == "Tiles" && a.Get("PaletteGroup", "") != "").ToList();
        foreach (var a in grouped.Where(a => a.Number("Colors", 16) == 4)) throw new BuildError("PaletteGroup is only for tiles with Colors=\"16\"", a.File);
        var groups = grouped.GroupBy(a => a.Get("PaletteGroup", ""))
            .Select((g, i) => (g.Key, Number: i + 1, Palette: Graphics.GroupPalette(g.Key, g.Select(a => a.File)))).ToDictionary(g => g.Key);
        if (groups.Count > 255) throw new BuildError("a game can have at most 255 palette groups");
        foreach (var a in assets) {
            switch (a.Kind) {
                case "Background": {
                    var b = Graphics.Background(a.File, a.Number("Colors", 16), a.Number("Palette", 1), a.Get("Priority", "false").Equals("true", StringComparison.OrdinalIgnoreCase));
                    var first = b.Tiles.Length > 0x8000 ? b.Tiles[..0x8000] : b.Tiles;
                    var second = b.Tiles[first.Length..];
                    Data("tiles", first); Data("map", b.Map); Data("palette", b.Palette);
                    if (second.Length > 0) Data("tiles2", second);
                    Record(Pointer("tiles"), second.Length > 0 ? Pointer("tiles2") : ".dw 0, 0", Pointer("map"), Pointer("palette"),
                        $".dw {first.Length}, {second.Length}, {b.Map.Length}, {b.Palette.Length}, {b.PaletteStart}", $".db {b.MapShape}, 0");
                    Log($"{b.TileCount} tiles, {b.Palette.Length / 2} colours", b.Tiles.Length + b.Map.Length);
                    if (b.Tiles.Length > 0x4000 && a.Get("Colors", "16") != "256")
                        Console.WriteLine($"{a.File} : warning SNES103: {b.TileCount} different tiles need {(b.Tiles.Length + 1023) / 1024} KB, but Backgrounds.Load has 16 KB for each layer. Repeat more 8x8 tiles, or choose addresses with Backgrounds.LoadAt.");
                    break;
                }
                case "Tiles": {
                    var group = groups.GetValueOrDefault(a.Get("PaletteGroup", ""));
                    var t = Graphics.Tiles(a.File, a.Number("Size", 16), a.Number("Colors", 16), a.Get("Palette", "") == "" ? null : a.Number("Palette", 1), group.Palette);
                    Data("tiles", t.Tiles); Data("palette", t.Palette);
                    if (t.Entries.Length > 0) Data("entries", t.Entries);
                    Record(Pointer("tiles"), Pointer("palette"), t.Entries.Length > 0 ? Pointer("entries") : ".dw 0, 0",
                        $".dw {t.Tiles.Length}, {t.Palette.Length}, {t.Count}", $".db {t.Size}, {t.Columns}, {t.PaletteStart}, {group.Number}");
                    Log($"{t.Count} tiles of {t.Size}x{t.Size}" + (t.Entries.Length > 0 ? $", {t.Palette.Length / 8} palettes of 3 colours" : "") + (group.Number > 0 ? $", palette group {group.Key} with {group.Palette.Count - 1} of 15 colours" : ""), t.Tiles.Length);
                    break;
                }
                case "Mode7": {
                    var m = Graphics.Mode7(a.File);
                    Data("tiles", m.Tiles); Data("map", m.Map); Data("palette", m.Palette);
                    Record(Pointer("tiles"), Pointer("map"), Pointer("palette"), $".dw {m.Tiles.Length}, {m.Palette.Length}");
                    Log($"{m.TileCount} tiles", 0x8000); // tiles and map are interleaved in the first half of the memory
                    break;
                }
                case "Font": {
                    var f = Font.BuildAll(a.File);
                    Data("tiles4", f.Tiles4); Data("tiles16", f.Tiles16); Data("palette", f.Palette);
                    Record(Pointer("tiles4"), Pointer("tiles16"), Pointer("palette"));
                    Log("96 characters");
                    break;
                }
                case "Binary": {
                    var data = File.ReadAllBytes(a.File);
                    if (data.Length is 0 or > 0x8000) throw new BuildError("raw data must be 1 byte to 32 KB", a.File);
                    total += data.Length;
                    asm.Append($".SECTION \".asset_{a.Name}\" SUPERFREE\nasset_{a.Name}:\n.INCBIN \"{a.Name}.data\"\n.ENDS\n\n");
                    File.WriteAllBytes(Path.Combine(work, a.Name + ".data"), data);
                    Log($"{data.Length} bytes");
                    break;
                }
                case "Music" or "Sound": break;
                default: throw new BuildError($"unknown asset kind '{a.Kind}'", a.File);
            }

            string Pointer(string part) => $".dw asset_{a.Name}_{part}\n.db :asset_{a.Name}_{part}, 0";
            void Record(params string[] lines) => asm.Append($".SECTION \".asset_{a.Name}\" SUPERFREE\nasset_{a.Name}:\n{string.Join('\n', lines)}\n.ENDS\n\n");
            void Data(string part, byte[] data) {
                total += data.Length;
                File.WriteAllBytes(Path.Combine(work, $"{a.Name}.{part}"), data);
                asm.Append($".SECTION \".asset_{a.Name}_{part}\" SUPERFREE\nasset_{a.Name}_{part}:\n.INCBIN \"{a.Name}.{part}\"\n.ENDS\n\n");
            }
            void Log(string text, int videoMemory = 0) =>
                Console.WriteLine($"  {a.Kind} {a.Name}: {text}" + (videoMemory > 0 ? $", {(videoMemory + 1023) / 1024} KB of VRAM" : ""));
        }
        // Both versions of the built-in font, and their palette: transparent, white, grey, black.
        foreach (var (label, colors) in ((string, int)[])[("asset_sdk_font2", 4), ("asset_sdk_font4", 16)]) {
            var font = Font.Build(Path.Combine(Paths.Native, "font.png"), colors);
            total += font.Length;
            File.WriteAllBytes(Path.Combine(work, label), font);
            asm.Append($".SECTION \".{label}\" SUPERFREE\n{label}:\n.INCBIN \"{label}\"\n.ENDS\n\n");
        }
        asm.Append(".SECTION \".asset_sdk_fontpal\" SUPERFREE\nasset_sdk_fontpal:\n.dw $0000, $7FFF, $5294, $0000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0\n.ENDS\n\n");
        asm.Append(".SECTION \".asset_sdk_font\" SUPERFREE\nasset_sdk_font:\n" + string.Concat(((string[])["font2", "font4", "fontpal"]).Select(p => $".dw asset_sdk_{p}\n.db :asset_sdk_{p}, 0\n")) + ".ENDS\n\n");
        return total;
    }

    private static int WriteSounds(List<Asset> assets, string work, StringBuilder asm, out bool hasBank) {
        var songs = assets.Where(a => a.Kind == "Music" && !AssetNames.IsSnapshot(a.File)).ToList();
        foreach (var song in songs.Where(s => !Path.GetExtension(s.File).Equals(".it", StringComparison.OrdinalIgnoreCase))) throw new BuildError("music must be an .it module or an .spc file", song.File);
        var sounds = assets.Where(a => a.Kind == "Sound").ToList();
        if (sounds.Count > 15) throw new BuildError("a game can have at most 15 sound effects", sounds[15].File);
        asm.Append($".SECTION \".asset_sound_count\" SUPERFREE\nasset_sound_count:\n.dw {sounds.Count}\n.ENDS\n\n");
        asm.Append($".SECTION \".asset_module_count\" SUPERFREE\nasset_module_count:\n.dw {songs.Count}\n.ENDS\n\n");
        // Numbered like in the generated Assets class: modules first, then snapshots.
        var snapshots = assets.Where(a => a.Kind == "Music" && AssetNames.IsSnapshot(a.File)).Select(a => new SpcFile(a.File)).ToList();
        string[] titles = [.. songs.Select(s => ItFile.ReadTitle(s.File)), .. snapshots.Select(s => s.Title)], artists = [.. songs.Select(_ => ""), .. snapshots.Select(s => s.Artist)];
        asm.Append($".SECTION \".asset_song_count\" SUPERFREE\nasset_song_count:\n.dw {titles.Length}\n.ENDS\n\n");
        StringTable("asset_song_titles", titles);
        StringTable("asset_song_artists", artists);
        hasBank = songs.Count + sounds.Count > 0;
        if (!hasBank) {
            asm.Append(".SECTION \".nosound\" SUPERFREE\nSOUNDBANK__:\n.db 0\n.ENDS\n");
            return 0;
        }
        // The converter reads modules only, so sound effects become the samples of a module that is never played.
        var samples = sounds.Select(s => new ItSample(s.Name, Wav.Load(s.File, SoundRate), SoundRate)).ToList();
        if (samples.Count == 0) samples.Add(new ItSample("silence", new short[32], SoundRate));
        var notes = samples.Select((_, i) => new ItNote(i, 0, 60, i + 1)).ToList();
        File.WriteAllBytes(Path.Combine(work, "effects.it"), ItFile.Create("effects", samples, [(32, notes)], [0], 6, 125));
        var files = new List<string> { "effects.it" };
        foreach (var song in songs) {
            File.Copy(song.File, Path.Combine(work, song.Name + ".it"), overwrite: true);
            files.Add(song.Name + ".it");
        }
        foreach (var old in (string[])["soundbank.asm", "soundbank.bnk"]) File.Delete(Path.Combine(work, old));
        var log = Tool.Run(Paths.Program("smconv"), work, ["-s", "-o", "soundbank", "-V", "-b", SoundBank.ToString(), "-f", .. files]);
        var bank = new FileInfo(Path.Combine(work, "soundbank.bnk"));
        if (!bank.Exists || log.Contains("error", StringComparison.OrdinalIgnoreCase)) throw new BuildError("the sound converter failed: " + log.Trim());
        Console.WriteLine($"  Sound bank: {songs.Count} songs, {sounds.Count} effects, {bank.Length / 1024} KB");
        return (int)bank.Length;

        void StringTable(string label, string[] values) {
            asm.Append($".SECTION \".{label}\" SUPERFREE\n{label}:\n");
            for (var i = 0; i < values.Length; i++) asm.Append($".dw {label}_{i}\n.db :{label}_{i}, 0\n");
            for (var i = 0; i < values.Length; i++) asm.Append($"{label}_{i}:\n.db {string.Join(", ", values[i].Select(c => (int)c).Append(0))}\n");
            asm.Append(values.Length == 0 ? ".dw 0\n.ENDS\n\n" : ".ENDS\n\n");
        }
    }

    /// <summary>
    /// Songs from .spc files. Their memory is cut into pages of 256 bytes. Songs of the same game share most of them (the
    /// player program and the instruments), so each different page is stored once.
    /// </summary>
    private static int WriteSnapshots(List<Asset> songs, string work, StringBuilder asm) {
        const int pagesPerBank = 0x8000 / SpcFile.PageSize;
        var pool = new List<byte[]>();
        var known = new Dictionary<string, int>();
        foreach (var song in songs) {
            var spc = new SpcFile(song.File);
            if (!spc.CanStop) Console.WriteLine($"{song.File} : warning SNES104: this song cannot be stopped. Its player has an unknown main loop, so the game cannot change to another song afterwards.");
            File.WriteAllBytes(Path.Combine(work, song.Name + ".loader"), spc.Loader);
            asm.Append($".SECTION \".asset_{song.Name}_loader\" SUPERFREE\nasset_{song.Name}_loader:\n.INCBIN \"{song.Name}.loader\"\n.ENDS\n\n");
            asm.Append($".SECTION \".asset_{song.Name}\" SUPERFREE\nasset_{song.Name}:\n.dw {spc.Address}, {spc.LoaderAddress}, asset_{song.Name}_loader\n.db :asset_{song.Name}_loader, 0\n");
            asm.Append($".db {string.Join(", ", spc.Ports)}, {(spc.CanStop ? 1 : 0)}, 0, 0, 0\n");
            for (var i = 0; i < 256; i++) {
                if (i == 0) { asm.Append(".db 0, 0, 0, 2\n"); continue; }
                var page = spc.Page(i);
                if (page.All(b => b == page[0])) { asm.Append($".db {page[0]}, 0, 0, 0\n"); continue; }
                var key = Convert.ToBase64String(page);
                if (!known.TryGetValue(key, out var index)) { known[key] = index = pool.Count; pool.Add(page); }
                asm.Append($".dw asset_spc_pages_{index / pagesPerBank} + {index % pagesPerBank * SpcFile.PageSize}\n.db :asset_spc_pages_{index / pagesPerBank}, 1\n");
            }
            asm.Append($".db {string.Join(", ", spc.PageZero)}\n.db {string.Join(", ", spc.ChipRegisters)}\n.ENDS\n\n");
        }
        foreach (var (pages, bank) in pool.Chunk(pagesPerBank).Select((p, i) => (p, i))) {
            File.WriteAllBytes(Path.Combine(work, $"spc{bank}.pages"), [.. pages.SelectMany(p => p)]);
            asm.Append($".SECTION \".asset_spc_pages_{bank}\" SUPERFREE\nasset_spc_pages_{bank}:\n.INCBIN \"spc{bank}.pages\"\n.ENDS\n\n");
        }
        asm.Append(".SECTION \".asset_snapshots\" SUPERFREE\nasset_snapshots:\n" + (songs.Count == 0 ? ".dw 0\n" : string.Concat(songs.Select(s => $".dw asset_{s.Name}\n.db :asset_{s.Name}, 0\n"))) + ".ENDS\n\n");
        // A song takes 1 KB for the page table, and the loader, page 0 and the chip registers.
        var bytes = pool.Count * SpcFile.PageSize + songs.Count * (1040 + 240 + 128 + SpcFile.UploadSize);
        if (songs.Count > 0) Console.WriteLine($"  Songs from .spc files: {songs.Count}, {bytes / 1024} KB");
        return bytes;
    }

    // ------------------------------------------------------------------ toolchain

    private static void WriteHeader(string work, string title, int banks, int sramKilobytes, string region) {
        title = new string([.. title.ToUpperInvariant().Select(c => c is >= ' ' and <= '~' and not '"' and not '\\' ? c : ' ')]);
        title = (title.Length > 21 ? title[..21] : title).PadRight(21);
        var sram = sramKilobytes switch { 0 => 0, 2 => 1, 4 => 2, 8 => 3, 16 => 4, 32 => 5, _ => throw new BuildError("SnesSramKilobytes must be 0, 2, 4, 8, 16 or 32") };
        var country = region.ToLowerInvariant() switch { "ntsc" => "01", "japan" => "00", "pal" => "02", _ => throw new BuildError("SnesRegion must be NTSC, Japan or PAL") };
        var size = 5 + (int)Math.Log2(banks); // 1 KB shifted left by this
        var values = new Dictionary<string, string> {
            ["HIROMDEF"] = "", ["FASTROMDEF"] = "", ["ROMTITLE"] = title, ["CARTRIDGETYPE"] = sram > 0 ? "02" : "00", ["ROMSIZE"] = size.ToString("X2"),
            ["SRAMSIZE"] = sram.ToString("X2"), ["COUNTRY"] = country, ["LICENSEECODE"] = "00", ["VERSION"] = "00", ["ROMBANKS"] = banks.ToString(),
            ["ROMBANKSIZE"] = "8000", ["ROMMODE"] = "LOROM", ["ROMSPEED"] = "SLOWROM",
        };
        var template = Path.Combine(Paths.Include, "hdr.asm.in");
        if (!File.Exists(template)) throw new BuildError("PVSnesLib is missing. Run ./setup.sh first.");
        var text = values.Aggregate(File.ReadAllText(template), (t, v) => t.Replace($"@{v.Key}@", v.Value));
        File.WriteAllText(Path.Combine(work, "hdr.asm"), text);
    }

    private static readonly List<string> ramSections = [];
    private static readonly RamPlacement ram = new();
    private static Dictionary<string, string> ramWishes = [];
    private static int otherVariables;

    /// <summary>Written by the translator for a field with [Ram].</summary>
    [GeneratedRegex(@"/\*@ram (\w+) (\w+)\*/")] private static partial Regex RamWish();

    private static string ClearRam() => ".RAMSECTION \".bss\" BANK $7e SLOT 2\nrt_unused dsb 2\n.ENDS\n\n"
        + ".SECTION \".rt_clear_ram\" SUPERFREE\nrt_clear_ram:\n    php\n    rep #$10\n    sep #$20\n    lda #0\n"
        + string.Concat(ramSections.Select(s => $"    ldx.w #(SECTIONEND_{s}-SECTIONSTART_{s})\n-   dex\n    sta.l SECTIONSTART_{s},x\n    bne -\n"))
        + "    plp\n    rtl\n.ENDS\n";


    private static DebugBuilder? debug;

    private static void CompileC(string work, string name) {
        var compiled = CompileToAssembly(work, name);
        if (name == "game" && debug != null) File.WriteAllText(compiled, debug.ReadAssembly(File.ReadAllText(compiled)));
        if (name == "game") File.WriteAllText(compiled, ram.MoveLarge(File.ReadAllText(compiled), ramWishes, otherVariables));
        else otherVariables += RamPlacement.SizeOfBlock(File.ReadAllText(compiled));
        File.WriteAllText(compiled, SeparateStackAddresses(File.ReadAllText(compiled)));
        Tool.Run(Paths.Program("816-opt"), work, "-i", name + ".ps", "-o", name + ".asp");
        Tool.Run(Paths.Program("constify"), work, name + ".c", name + ".asp", name + ".asm");
        // All objects call their zero-initialized variables ".bss", but the startup code clears only one section of that
        // name. Give each object its own, and clear them all in rt_clear_ram.
        var path = Path.Combine(work, name + ".asm");
        var text = File.ReadAllText(path);
        if (name == "game") {
            File.WriteAllText(path, text = ram.SplitFast(text));
            ramSections.AddRange(ram.Sections);
        }
        var start = text.IndexOf(".RAMSECTION \".bss\"", StringComparison.Ordinal);
        if (start >= 0 && text[start..text.IndexOf(".ENDS", start, StringComparison.Ordinal)].Contains(" dsb ")) {
            File.WriteAllText(path, text.Replace(".RAMSECTION \".bss\"", $".RAMSECTION \".bss_{name}\""));
            ramSections.Add(".bss_" + name);
        }
        Assemble(work, name);
    }

    /// <summary>
    /// Works around an error in 816-opt (PVSnesLib 4.8.0). It takes two stack addresses for the same if they have the same
    /// text. But while arguments are pushed, "-6 + __f_locals + 1,s" is another place than before, and it removes a store
    /// that is needed: a pointer loses its bank. So the distance of the push moves into the last number, which makes
    /// "-10 + __f_locals + 5,s". The compiler writes the place without the distance into a comment: [sp,-12].
    /// </summary>
    private static string SeparateStackAddresses(string assembly) {
        var lines = assembly.Split('\n');
        int place = 0, pushed = 0;
        var first = false;
        for (var i = 0; i < lines.Length; i++) {
            if (lines[i].StartsWith(';')) {
                if (StackPlace().Match(lines[i]) is { Success: true } comment) (place, first) = (int.Parse(comment.Groups[1].Value), true);
            } else if (StackAccess().Match(lines[i]) is { Success: true } access) {
                var offset = int.Parse(access.Groups[2].Value);
                if (first) (pushed, first) = (offset - place, false);
                lines[i] = $"{access.Groups[1].Value} {offset - pushed} + {access.Groups[3].Value} + {1 + pushed},s";
            }
        }
        return string.Join('\n', lines);
    }

    [GeneratedRegex(@"\[sp,(-?\d+)\]")] private static partial Regex StackPlace();
    [GeneratedRegex(@"^(\S+) (-?\d+) \+ (__\w+_locals) \+ 1,s$")] private static partial Regex StackAccess();

    private static string CompileToAssembly(string work, string name) {
        foreach (var old in (string[])[".ps", ".asp", ".asm", ".obj"]) File.Delete(Path.Combine(work, name + old));
        var log = Tool.Run(Paths.Program("816-tcc"), work, "-w", "-I" + Paths.Include, "-I" + work, "-c", name + ".c", "-o", name + ".ps");
        if (log.Contains("error", StringComparison.OrdinalIgnoreCase)) throw new BuildError("C compiler: " + log.Trim(), Path.Combine(work, name + ".c"));
        return Path.Combine(work, name + ".ps");
    }

    private static void Assemble(string work, string name) => Tool.Run(Paths.Program("wla-65816"), work, "-d", "-s", "-x", "-o", name + ".obj", name + ".asm");

    private static MemoryUse Link(string work, List<string> objects, string rom) {
        var library = Paths.Library;
        // Relative, because the linker stops at a space in a path.
        File.WriteAllText(Path.Combine(work, "linkfile"), "[objects]\n" + string.Join('\n', objects.Concat(Directory.GetFiles(library, "*.obj").Select(f => Path.GetRelativePath(work, f)))) + "\n");
        File.Delete(Path.Combine(work, "game.sfc"));
        Tool.Run(Paths.Program("wlalink"), work, "-d", "-s", "-A", "-c", "-L", library, "linkfile", "game.sfc");
        var all = File.ReadAllLines(Path.Combine(work, "game.sym"));
        var memory = new MemoryUse(all);
        memory.Check();
        File.Copy(Path.Combine(work, "game.sfc"), rom, overwrite: true);
        // Mesen loads "<rom>.sym" by itself, so its debugger shows the names of C# methods and fields.
        File.Delete(DebugInfo.PathFor(rom));
        debug?.Finish(all).Write(rom);
        var symbols = all.Where(l => !l.Contains(" dbg_line_") && !l.Contains(" SECTIONSTART_") && !l.Contains(" SECTIONEND_") && !l.Contains(" RAM_USAGE_SLOT_"));
        File.WriteAllLines(Path.ChangeExtension(rom, ".sym"), symbols.Select(l => l.Length > 2 && l[2] == ':' ? l.Remove(2, 1) : l));
        return memory;
    }
}
