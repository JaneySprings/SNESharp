#nullable disable
namespace Snes;

/// <summary>
/// Uploads that wait for the next vertical blank. Use it to change video memory while a scene runs: animated tiles, the
/// pictures of a large sprite, colours that glow. <see cref="Game.NextFrame"/> does the uploads.
/// </summary>
/// <remarks>
/// The copies are like those of <see cref="Vram"/>, which are for the time while the screen is off. The blank is short:
/// about 2 KB fit into it, or 1 KB if text changes in the same frame, and less if there are many small copies. What does
/// not fit waits for the next frame, in the same order. A method returns false if the queue is full: 16 copies and 32
/// single words.
/// </remarks>
public static class VramQueue {
    private const byte MaxJobs = 16, MaxWrites = 32;
    private const ushort MaxWords = 256;

    // The value for the register that decides whether the next word goes to the right or below. 0: colours
    private enum Kind : ushort { Palette = 0, Row = 0x80, Column = 0x81 }

    private struct Job { // snes_upload.asm knows this layout
        public RomData Source;
        public ushort Address, Bytes;
        public Kind Kind;
    }

    private static Job[] jobs = new Job[MaxJobs];
    private static byte jobCount, jobsDone;
    private static ushort[] writeAddress = new ushort[MaxWrites], writeValue = new ushort[MaxWrites];
    private static byte writes;

    // Tilemap builds its columns and rows here, because they only exist until the upload.
    internal static ushort[] Words = new ushort[MaxWords];
    internal static ushort Used;

    /// <summary>Copies bytes into video memory. The source must not change until then.</summary>
    /// <param name="source">An array, or a field of an asset, for example <c>Assets.Water.Tiles + 128</c>.</param>
    /// <param name="address">Destination word address.</param>
    /// <param name="count">Number of bytes, at most 2048.</param>
    public static bool Copy(RomData source, ushort address, ushort count) => Add(Kind.Row, source, address, count);

    /// <summary>Copies words into a vertical strip of a tile map.</summary>
    public static bool CopyColumn(RomData source, ushort address, ushort count) => Add(Kind.Column, source, address, count);

    /// <summary>Copies colours into the palette.</summary>
    /// <param name="source">Colours, 2 bytes each.</param>
    /// <param name="firstColor">First colour to replace, 0-255.</param>
    /// <param name="count">Number of bytes.</param>
    public static bool CopyPalette(RomData source, ushort firstColor, ushort count) => Add(Kind.Palette, source, firstColor, count);

    /// <summary>Writes one word after all copies, for example an entry of a tile map.</summary>
    public static bool Write(ushort address, ushort value) {
        if (writes == MaxWrites) return false;
        writeAddress[writes] = address;
        writeValue[writes] = value;
        writes++;
        return true;
    }

    /// <summary>
    /// Does as many uploads as fit into the vertical blank. Only needed with a main loop of your own that does not use
    /// <see cref="Game.NextFrame"/>: call it right after <see cref="Video.WaitVBlank"/>.
    /// </summary>
    public static void Flush() => Upload(false);

    /// <summary>Does all uploads now. The screen must be off.</summary>
    public static void FlushAll() => Upload(true);

    /// <summary>Forgets everything that waits.</summary>
    public static void Clear() {
        jobCount = 0;
        jobsDone = 0;
        writes = 0;
        Used = 0;
    }

    private static void Upload(bool all) {
        if (jobCount == 0 && writes == 0) return;
        if (jobsDone != jobCount) {
            jobsDone = (byte)(jobCount - UploadJobs(ref jobs[jobsDone], (ushort)(jobCount - jobsDone), all));
            if (jobsDone != jobCount) return;
        }
        if (UploadWords(writeAddress, writeValue, writes, all) == 0) Clear();
    }

    [Native("rt_upload_jobs")] private static extern ushort UploadJobs(ref Job first, ushort count, bool all);
    [Native("rt_upload_words")] private static extern ushort UploadWords(ushort[] addresses, ushort[] values, ushort count, bool all);

    internal static bool HasSpace(byte moreJobs, ushort moreWords) => jobCount + moreJobs <= MaxJobs && Used + moreWords <= MaxWords;

    /// <summary>Adds the next of the <see cref="Words"/>.</summary>
    internal static void AddWords(bool column, ushort address, byte count) {
        Add(column ? Kind.Column : Kind.Row, (RomData)Words + (ushort)(Used << 1), address, (ushort)(count << 1));
        Used += count;
    }

    private static bool Add(Kind kind, RomData source, ushort address, ushort count) {
        if (jobCount == MaxJobs) return false;
        ref Job job = ref jobs[jobCount];
        job.Source = source;
        job.Address = address;
        job.Bytes = count;
        job.Kind = kind;
        jobCount++;
        return true;
    }
}
