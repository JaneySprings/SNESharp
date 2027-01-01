#nullable disable
namespace Snes;

/// <summary>Random numbers.</summary>
public static class Random {
    /// <summary>A number from <paramref name="minimum"/> up to, but not including, <paramref name="limit"/>.</summary>
    /// <remarks>The sequence is the same after each start. Call <see cref="Shuffle"/> after the first button press.</remarks>
    public static short Range(int minimum, int limit) => (short)(minimum + (Rand.Next() & 0x7FFF) % (limit - minimum));
    /// <summary>True in one of <paramref name="count"/> cases, by chance.</summary>
    public static bool OneIn(int count) => Range(0, count) == 0;
    /// <summary>Makes the sequence depend on the time since power-on. Call it after the player pressed a button.</summary>
    public static void Shuffle() => Rand.Seed(Video.FrameCount);
}
