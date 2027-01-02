#nullable disable
using System;

namespace Snes;

/// <summary>Ready-made raster effects. Each one uses one <see cref="Hdma"/> channel.</summary>
public static class Effects {
    // Channels 0 and 7 belong to other transfers.
    private const byte LandscapeScaleXChannel = 1, LandscapeScaleYChannel = 2, LandscapeLayersChannel = 6;
    private const byte GradientChannel = 3;
    private const byte WaveChannel = 4;
    private const byte SpotlightChannel = 5;

    private static byte[] gradient = new byte[28 * 5 + 1];
    private static byte[] wave = new byte[56 * 3 + 1];
    // One table is shown while the other one is written. Layout: lines above, runs of lines with their own edges, nothing.
    private static byte[] spotlightA = new byte[2 * 3 + 2 + Video.Height * 2 + 4];
    private static byte[] spotlightB = new byte[2 * 3 + 2 + Video.Height * 2 + 4];
    private static byte[] halfWidths = new byte[256];
    private static byte halfWidthsRadius;
    private static bool useB;

    /// <summary>Blends the backdrop from one colour at the top to another at the bottom, see <see cref="Color.Rgb"/>.</summary>
    public static void Gradient(ushort top, ushort bottom) {
        ushort at = 0;
        for (byte band = 0; band < 28; band++) {
            ushort color = Color.Rgb(Blend(top, bottom, band), Blend(top >> 5, bottom >> 5, band), Blend(top >> 10, bottom >> 10, band));
            gradient[at] = 8;     // for 8 lines:
            gradient[at + 1] = 0; // palette index 0, written twice
            gradient[at + 2] = 0;
            gradient[at + 3] = (byte)color;
            gradient[at + 4] = (byte)(color >> 8);
            at += 5;
        }
        gradient[at] = 0;
        Hdma.Start(GradientChannel, HdmaMode.TwoTwice, 0x21, gradient);
    }

    /// <summary>Stops the gradient.</summary>
    public static void StopGradient() => Hdma.Stop(GradientChannel);

    /// <summary>Makes a layer wobble like water. Call it every frame with a changing phase.</summary>
    /// <param name="layer">The layer to distort.</param>
    /// <param name="scrollX">The layer's normal horizontal scroll position.</param>
    /// <param name="size">Strength in pixels.</param>
    /// <param name="phase">Moves the wave, for example <c>(byte)Game.Frame</c>.</param>
    public static void Wave(Layer layer, int scrollX, byte size, byte phase) {
        ushort at = 0;
        for (byte band = 0; band < 56; band++) {
            ushort scroll = (ushort)(scrollX + Fixed.CircleY(size, phase));
            wave[at] = 4;
            wave[at + 1] = (byte)scroll;
            wave[at + 2] = (byte)(scroll >> 8);
            at += 3;
            phase += 8;
        }
        wave[at] = 0;
        Hdma.Start(WaveChannel, HdmaMode.OneTwice, (byte)(0x0D + ((byte)layer << 1)), wave);
    }

    /// <summary>Stops the wave.</summary>
    public static void StopWave() => Hdma.Stop(WaveChannel);

    /// <summary>Moves window 1 to a circle. Choose what it hides with <see cref="Window.HideOutside"/> or <see cref="Window.BlackOutside"/>.</summary>
    /// <param name="centerX">Centre in pixels.</param>
    /// <param name="centerY">Centre in pixels.</param>
    /// <param name="radius">Radius in pixels, 1-255. A large circle, or another radius, takes more time.</param>
    public static void Spotlight(int centerX, int centerY, byte radius) {
        if (radius != halfWidthsRadius) MeasureCircle(radius);
        byte[] table = useB ? spotlightB : spotlightA;
        useB = !useB;

        // "first" is the number of lines above the circle, "line" is relative to the centre.
        short first = (short)(centerY - radius + 1), line = (short)(1 - radius);
        if (first < 1) { // partly above the screen
            line += (short)(1 - first);
            first = 1;
        }
        short count = (short)(radius - line);
        if (count > 225 - first) count = (short)(225 - first); // partly below
        if (count < 0) count = 0;

        // A left edge that is greater than the right edge means "nothing".
        ushort at = 0;
        while (first > 0) {
            byte lines = (byte)(first > 127 ? 127 : first);
            table[at] = lines; table[at + 1] = 255; table[at + 2] = 0;
            at += 3;
            first -= lines;
        }
        while (count > 0) {
            byte lines = (byte)(count > 127 ? 127 : count);
            count -= lines;
            table[at] = (byte)(0x80 | lines);
            at++;
            for (; lines != 0; lines--) {
                byte half = halfWidths[line < 0 ? -line : line];
                short left = (short)(centerX - half);
                short right = (short)(centerX + half);
                if (right < 0 || left > 255) { left = 255; right = 0; }
                if (left < 0) left = 0;
                if (right > 255) right = 255;
                table[at] = (byte)left;
                table[at + 1] = (byte)right;
                at += 2;
                line++;
            }
        }
        table[at] = 1; table[at + 1] = 255; table[at + 2] = 0; table[at + 3] = 0;
        Hdma.Start(SpotlightChannel, HdmaMode.TwoRegisters, 0x26, table);
    }

    private static void MeasureCircle(byte radius) {
        halfWidthsRadius = radius;
        ushort half = radius;
        short error = 0; // half * half + line * line - radius * radius, without multiplying
        // Outwards from the middle line, the width only shrinks.
        for (ushort line = 0; line < radius; line++) {
            while (error > 0) {
                error -= (short)(half + half - 1);
                half--;
            }
            halfWidths[line] = (byte)half;
            error += (short)(line + line + 1);
        }
    }

    /// <summary>Stops the spotlight.</summary>
    public static void StopSpotlight() {
        Hdma.Stop(SpotlightChannel);
        Window.Disable();
    }

    private static byte[] landscapeScale = new byte[4 + 2 + Video.Height * 2 + 1];
    private static byte[] landscapeLayers = new byte[5];

    /// <summary>
    /// Mode 7 only: tilts the picture, so that it looks like the ground seen from above. Only sprites are visible above
    /// the horizon. Move with <see cref="Mode7.LookAt"/>.
    /// </summary>
    /// <param name="horizon">First line of the ground, 1-127.</param>
    public static void Landscape(byte horizon) {
        // Perspective: a line that is twice as far below the horizon shows the ground at half the scale.
        int at = 0;
        landscapeScale[at++] = horizon; // for this many lines: one value
        landscapeScale[at++] = 0;
        landscapeScale[at++] = 1;
        int lines = Video.Height - horizon;
        for (int line = 1; line <= lines; line++) {
            // 0x80 + n: a new value on each of the next n lines, at most 127
            if (line == 1) landscapeScale[at++] = (byte)(0x80 | Math.Min(lines, 127));
            if (line == 128) landscapeScale[at++] = (byte)(0x80 | (lines - 127));
            ushort scale = (ushort)(0x4000 / line);
            landscapeScale[at++] = (byte)scale;
            landscapeScale[at++] = (byte)(scale >> 8);
        }
        landscapeScale[at] = 0;

        landscapeLayers[0] = horizon;
        landscapeLayers[1] = (byte)Layers.Sprites;
        landscapeLayers[2] = 1;
        landscapeLayers[3] = (byte)(Layers.Bg1 | Layers.Sprites);
        landscapeLayers[4] = 0;

        Mode7.Transform(0, 0x100);
        Hdma.Start(LandscapeScaleXChannel, HdmaMode.OneTwice, 0x1B, landscapeScale); // register M7A, horizontal scale
        Hdma.Start(LandscapeScaleYChannel, HdmaMode.OneTwice, 0x1E, landscapeScale); // register M7D, vertical scale
        Hdma.Start(LandscapeLayersChannel, HdmaMode.One, 0x2C, landscapeLayers);     // register TM, visible layers
    }

    /// <summary>Ends the landscape and shows the flat picture again.</summary>
    public static void StopLandscape() {
        Hdma.Stop(LandscapeScaleXChannel);
        Hdma.Stop(LandscapeScaleYChannel);
        Hdma.Stop(LandscapeLayersChannel);
        Video.Show(Layers.Bg1 | Layers.Sprites);
    }

    // One component of a colour: the lowest 5 bits.
    private static int Blend(int from, int to, int step) => (from & 31) + ((to & 31) - (from & 31)) * step / 27;
}
