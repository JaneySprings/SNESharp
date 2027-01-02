#nullable disable
using System;

namespace Snes;

/// <summary>What a <see cref="Body"/> touches.</summary>
[Flags]
public enum Contact : byte {
    /// <summary>Nothing.</summary>
    None = 0,
    /// <summary>It stands on something.</summary>
    Floor = 1,
    /// <summary>It bumped its head.</summary>
    Ceiling = 2,
    /// <summary>A wall on its left side.</summary>
    Left = 4,
    /// <summary>A wall on its right side.</summary>
    Right = 8,
    /// <summary>The floor is a slope. Always together with <see cref="Floor"/>.</summary>
    Slope = 16,
}

/// <summary>A box that can move: an actor, a bullet, a platform, or an area that waits for the player.</summary>
/// <remarks>
/// Positions are whole pixels, so a level can be 32767 pixels long. Speeds are in 1/16 pixels per frame, see
/// <see cref="Fixed"/>: 24 is 1.5 pixels. The body remembers the fraction that is left over.
/// </remarks>
public struct Body {
    /// <summary>Left edge.</summary>
    public short X;
    /// <summary>Top edge.</summary>
    public short Y;
    /// <summary>Horizontal speed in 1/16 pixels per frame.</summary>
    public short SpeedX;
    /// <summary>Vertical speed in 1/16 pixels per frame. Positive is down.</summary>
    public short SpeedY;
    /// <summary>Width in pixels, 1 to 255.</summary>
    public byte Width;
    /// <summary>Height in pixels, 1 to 255.</summary>
    public byte Height;
    /// <summary>What it touched in the last move. <see cref="TileCollision"/> sets it, and so can you, for example on a moving platform.</summary>
    public Contact Contacts;
    private byte restX, restY;

    /// <summary>True while standing on something.</summary>
    public bool OnGround => (Contacts & Contact.Floor) != 0;
    /// <summary>True if the last move ran into a wall.</summary>
    public bool HitWall => (Contacts & (Contact.Left | Contact.Right)) != 0;
    /// <summary>True if the last move ended at a ceiling.</summary>
    public bool HitCeiling => (Contacts & Contact.Ceiling) != 0;
    /// <summary>Horizontal middle.</summary>
    public short CenterX => (short)(X + (Width >> 1));
    /// <summary>Vertical middle.</summary>
    public short CenterY => (short)(Y + (Height >> 1));
    /// <summary>The first pixel to the right of the body.</summary>
    public short Right => (short)(X + Width);
    /// <summary>The first pixel below the body: the one that it stands on.</summary>
    public short Bottom => (short)(Y + Height);

    /// <summary>Puts a motionless body at a position in pixels.</summary>
    public void Place(int x, int y, byte width, byte height) {
        X = (short)x;
        Y = (short)y;
        Width = width;
        Height = height;
        Stop();
        Contacts = Contact.None;
    }

    /// <summary>Takes away all speed.</summary>
    public void Stop() {
        SpeedX = 0;
        SpeedY = 0;
        restX = 0;
        restY = 0;
    }

    /// <summary>How many whole pixels <see cref="SpeedX"/> makes in this frame. Call it once per frame, then move the body by the result.</summary>
    public short StepX() {
        short sum = (short)(SpeedX + restX);
        restX = (byte)(sum & 15);
        return (short)(sum >> 4);
    }

    /// <summary>How many whole pixels <see cref="SpeedY"/> makes in this frame.</summary>
    public short StepY() {
        short sum = (short)(SpeedY + restY);
        restY = (byte)(sum & 15);
        return (short)(sum >> 4);
    }

    /// <summary>Moves by the speed and through everything. To stop at tiles, use <see cref="TileCollision.Move"/>.</summary>
    public void Move() {
        X += StepX();
        Y += StepY();
    }

    /// <summary>True if the body touches another one.</summary>
    public bool Overlaps(in Body other) => Overlaps(other.X, other.Y, other.Width, other.Height);

    /// <summary>True if the body touches an area, for example the reach of a sword or the front of a door.</summary>
    public bool Overlaps(int x, int y, int width, int height) =>
        X < x + width && X + Width > x && Y < y + height && Y + Height > y;
}
