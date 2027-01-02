#nullable disable
namespace Snes;

/// <summary>Extension methods for variables that change step by step: <c>speed.MoveTowards(0, 2);</c></summary>
public static class NumberExtensions {
    /// <summary>Changes the variable by at most <paramref name="step"/>, and stops exactly at the target.</summary>
    public static void MoveTowards(this ref short value, short target, short step) {
        if (value < target) {
            value += step;
            if (value > target) value = target;
        } else if (value > target) {
            value -= step;
            if (value < target) value = target;
        }
    }

    /// <summary>
    /// Keeps the variable between two limits. This is also how a camera leaves the player some space:
    /// <c>cameraX.Limit(playerX - 140, playerX - 100);</c>
    /// </summary>
    public static void Limit(this ref short value, int minimum, int maximum) {
        if (value < minimum) value = (short)minimum;
        if (value > maximum) value = (short)maximum;
    }

    /// <summary>
    /// Goes a part of the way to the target, so it is fast at first and then slower: half of the way with a
    /// <paramref name="shift"/> of 1, a quarter with 2, an eighth with 3. Always arrives.
    /// </summary>
    public static void Approach(this ref short value, short target, byte shift) {
        short way = (short)(target - value);
        short step = (short)(way >> shift);
        if (step == 0 && way != 0) step = 1; // way >> shift is never 0 for a negative way
        value += step;
    }

    /// <summary>Adds to the variable, but keeps it between two limits. Returns true if it changed.</summary>
    public static bool Change(this ref byte value, int by, byte minimum, byte maximum) {
        short next = (short)(value + by);
        if (next < minimum) next = minimum;
        if (next > maximum) next = maximum;
        if (next == value) return false;
        value = (byte)next;
        return true;
    }

    /// <summary>Adds to the variable, but keeps it between two limits. Returns true if it changed.</summary>
    public static bool Change(this ref short value, short by, short minimum, short maximum) {
        short next = (short)(value + by);
        if (next < minimum) next = minimum;
        if (next > maximum) next = maximum;
        if (next == value) return false;
        value = next;
        return true;
    }

    /// <summary>
    /// Adds to the variable and goes round at the ends, like the selection in a menu: after <paramref name="count"/> - 1
    /// comes 0. Returns true if it changed.
    /// </summary>
    public static bool Rotate(this ref byte value, int by, byte count) {
        if (by == 0) return false;
        short next = (short)(value + by);
        if (next < 0) next += count;
        if (next >= count) next -= count;
        value = (byte)next;
        return true;
    }
}

/// <summary>A timer that runs once. Call <see cref="Tick"/> in every frame.</summary>
public struct Countdown {
    /// <summary>Frames until the end.</summary>
    public ushort Frames;

    /// <summary>True until the time is over.</summary>
    public bool Running => Frames != 0;
    /// <summary>The remaining time in seconds, rounded up.</summary>
    public ushort Seconds => (ushort)((Frames + 59) / 60);

    /// <summary>Starts the timer. 60 frames are a second.</summary>
    public void Start(ushort frames) => Frames = frames;
    /// <summary>Stops the timer. <see cref="Tick"/> will not report an end.</summary>
    public void Stop() => Frames = 0;

    /// <summary>Counts down. Returns true in the one frame in which the time is over.</summary>
    public bool Tick() {
        if (Frames == 0) return false;
        Frames--;
        return Frames == 0;
    }
}
