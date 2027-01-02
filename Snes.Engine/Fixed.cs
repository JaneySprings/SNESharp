#nullable disable
namespace Snes;

/// <summary>
/// Fixed point helpers: numbers that count 1/16 pixels. A speed of 24 is 1.5 pixels per frame. A position in this format
/// reaches 2047 pixels; <see cref="Body"/> has a larger range.
/// </summary>
public static class Fixed {
    /// <summary>One pixel.</summary>
    public const short One = 16;

    /// <summary>Pixels to fixed point.</summary>
    public static short FromPixels(int pixels) => (short)(pixels << 4);
    /// <summary>Fixed point to whole pixels, rounding down.</summary>
    public static short ToPixels(this short value) => (short)(value >> 4);

    /// <summary>Sine, -127 to 127. An angle of 256 is a full turn.</summary>
    public static sbyte Sin(byte angle) => SineTable[angle];
    /// <summary>Cosine, -127 to 127.</summary>
    public static sbyte Cos(byte angle) => SineTable[(byte)(angle + 64)];
    /// <summary>Horizontal offset of a point on a circle. The radius can be up to 255.</summary>
    public static short CircleX(byte radius, byte angle) => (short)((Cos(angle) * radius) >> 7);
    /// <summary>Vertical offset of a point on a circle. The radius can be up to 255.</summary>
    public static short CircleY(byte radius, byte angle) => (short)((Sin(angle) * radius) >> 7);

    private static readonly sbyte[] SineTable = {
        0, 3, 6, 9, 12, 16, 19, 22, 25, 28, 31, 34, 37, 40, 43, 46,
        49, 51, 54, 57, 60, 63, 65, 68, 71, 73, 76, 78, 81, 83, 85, 88,
        90, 92, 94, 96, 98, 100, 102, 104, 106, 107, 109, 111, 112, 113, 115, 116,
        117, 118, 120, 121, 122, 122, 123, 124, 125, 125, 126, 126, 126, 127, 127, 127,
        127, 127, 127, 127, 126, 126, 126, 125, 125, 124, 123, 122, 122, 121, 120, 118,
        117, 116, 115, 113, 112, 111, 109, 107, 106, 104, 102, 100, 98, 96, 94, 92,
        90, 88, 85, 83, 81, 78, 76, 73, 71, 68, 65, 63, 60, 57, 54, 51,
        49, 46, 43, 40, 37, 34, 31, 28, 25, 22, 19, 16, 12, 9, 6, 3,
        0, -3, -6, -9, -12, -16, -19, -22, -25, -28, -31, -34, -37, -40, -43, -46,
        -49, -51, -54, -57, -60, -63, -65, -68, -71, -73, -76, -78, -81, -83, -85, -88,
        -90, -92, -94, -96, -98, -100, -102, -104, -106, -107, -109, -111, -112, -113, -115, -116,
        -117, -118, -120, -121, -122, -122, -123, -124, -125, -125, -126, -126, -126, -127, -127, -127,
        -127, -127, -127, -127, -126, -126, -126, -125, -125, -124, -123, -122, -122, -121, -120, -118,
        -117, -116, -115, -113, -112, -111, -109, -107, -106, -104, -102, -100, -98, -96, -94, -92,
        -90, -88, -85, -83, -81, -78, -76, -73, -71, -68, -65, -63, -60, -57, -54, -51,
        -49, -46, -43, -40, -37, -34, -31, -28, -25, -22, -19, -16, -12, -9, -6, -3,
    };
}
