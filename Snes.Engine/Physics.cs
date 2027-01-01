#nullable disable
namespace Snes;

/// <summary>A moving box. Positions and speeds are in 1/16 pixels, see <see cref="Fixed"/>.</summary>
public struct Body {
    /// <summary>Left edge.</summary>
    public short X;
    /// <summary>Top edge.</summary>
    public short Y;
    /// <summary>Horizontal speed per frame.</summary>
    public short SpeedX;
    /// <summary>Vertical speed per frame. Positive is down.</summary>
    public short SpeedY;
    /// <summary>Width in pixels, up to 16.</summary>
    public byte Width;
    /// <summary>Height in pixels, up to 16.</summary>
    public byte Height;
    /// <summary>True while standing on something. Set by <see cref="Physics.Move"/>.</summary>
    public bool OnGround;
    /// <summary>True if the last move ran into a wall. Set by <see cref="Physics.Move"/>.</summary>
    public bool HitWall;

    /// <summary>Left edge in whole pixels.</summary>
    public short PixelX => (short)(X >> 4);
    /// <summary>Top edge in whole pixels.</summary>
    public short PixelY => (short)(Y >> 4);

    /// <summary>Puts a motionless body at a position in pixels.</summary>
    public void Place(int x, int y, byte width, byte height) {
        X = (short)(x << 4);
        Y = (short)(y << 4);
        SpeedX = 0;
        SpeedY = 0;
        Width = width;
        Height = height;
        OnGround = false;
        HitWall = false;
    }

    /// <summary>Applies gravity to the speed.</summary>
    /// <param name="gravity">Speed gained in each frame.</param>
    /// <param name="maximum">The fastest fall. Keep it below 256.</param>
    public void Fall(short gravity = 4, short maximum = 96) {
        SpeedY += gravity;
        if (SpeedY > maximum) SpeedY = maximum;
    }
}

/// <summary>Movement and collision.</summary>
public static class Physics {
    /// <summary>Moves a body by its speed and stops it at solid tiles of the <see cref="Tilemap"/>.</summary>
    /// <remarks>Speeds must stay below 16 pixels (256) per frame.</remarks>
    public static void Move(ref Body body) {
        body.HitWall = false;
        body.OnGround = false;

        if (body.SpeedX != 0) {
            body.X += body.SpeedX;
            short left = (short)(body.X >> 4);
            short top = (short)(body.Y >> 4);
            short bottom = (short)(top + body.Height - 1);
            short edge = body.SpeedX > 0 ? (short)(left + body.Width - 1) : left;
            if (Solid(edge, top) || Solid(edge, bottom)) {
                body.X = (short)(body.SpeedX > 0 ? ((edge & ~15) - body.Width) << 4 : ((edge & ~15) + 16) << 4);
                body.SpeedX = 0;
                body.HitWall = true;
            }
        }

        short oldBottom = (short)((body.Y >> 4) + body.Height - 1);
        body.Y += body.SpeedY;
        short x1 = (short)(body.X >> 4);
        short x2 = (short)(x1 + body.Width - 1);
        short y1 = (short)(body.Y >> 4);
        if (body.SpeedY < 0) {
            if (Solid(x1, y1) || Solid(x2, y1)) {
                body.Y = (short)(((y1 & ~15) + 16) << 4);
                body.SpeedY = 0;
            }
        } else {
            short feet = (short)(y1 + body.Height);
            TileFlags ground = Tilemap.FlagsAt(x1, feet) | Tilemap.FlagsAt(x2, feet);
            // A platform only counts when coming from above it.
            bool lands = (ground & TileFlags.Solid) != 0
                || ((ground & TileFlags.Platform) != 0 && oldBottom < (feet & ~15));
            if (lands) {
                body.Y = (short)(((feet & ~15) - body.Height) << 4);
                body.SpeedY = 0;
                body.OnGround = true;
            }
        }
    }

    /// <summary>True if two bodies touch.</summary>
    public static bool Overlap(in Body a, in Body b) {
        short ax = (short)(a.X >> 4), bx = (short)(b.X >> 4);
        if (ax + a.Width <= bx || bx + b.Width <= ax) return false;
        short ay = (short)(a.Y >> 4), by = (short)(b.Y >> 4);
        return ay + a.Height > by && by + b.Height > ay;
    }

    private static bool Solid(short x, short y) => (Tilemap.FlagsAt(x, y) & TileFlags.Solid) != 0;
}
