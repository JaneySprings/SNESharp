#nullable disable
namespace Snes;

/// <summary>
/// What a tile is for a moving body. What it means for the game (a coin, spikes, a door) is not here: ask
/// <see cref="Tilemap.TileAt"/> and decide yourself.
/// </summary>
public enum TileShape : byte {
    /// <summary>Nothing to collide with.</summary>
    Empty,
    /// <summary>Blocks from all sides.</summary>
    Solid,
    /// <summary>Can be stood on, but is open from below and from the sides.</summary>
    Top,
    /// <summary>Goes up to the right by 45 degrees: /</summary>
    SlopeUp,
    /// <summary>Goes down to the right by 45 degrees: \</summary>
    SlopeDown,
    /// <summary>A gentle slope up needs two tiles. This is the left, lower one.</summary>
    GentleUp1,
    /// <summary>The right, higher half of a gentle slope up.</summary>
    GentleUp2,
    /// <summary>A gentle slope down needs two tiles. This is the left, higher one.</summary>
    GentleDown1,
    /// <summary>The right, lower half of a gentle slope down.</summary>
    GentleDown2,
    /// <summary>The first number for shapes of your own: <c>(TileShape)((int)TileShape.Custom + 1)</c>. Describe them in <see cref="Tilemap.Heights"/>.</summary>
    Custom,
}

/// <summary>
/// Collisions between bodies and the tiles of a <see cref="Tilemap"/> that has <see cref="Tilemap.Shapes"/>.
/// </summary>
/// <remarks>
/// <see cref="Move"/> is the usual order of the parts. Each part can also be called alone, for example to push a body or
/// to take it along on a platform. No method here changes the speed of a body: look at <see cref="Body.Contacts"/>
/// afterwards and decide whether it stops, bounces or slides. These are extension methods, and you can add your own in the
/// same way.
/// </remarks>
public static class TileCollision {
    /// <summary>The result of a probe that found nothing.</summary>
    public const short Nothing = 0x7FFF;

    /// <summary>Heights of the built-in slopes, for each of the 16 columns of a tile. Copy it to add more behind them.</summary>
    public static readonly byte[] DefaultHeights = {
        1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
        16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1,
        1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8,
        9, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 14, 15, 15, 16, 16,
        16, 16, 15, 15, 14, 14, 13, 13, 12, 12, 11, 11, 10, 10, 9, 9,
        8, 8, 7, 7, 6, 6, 5, 5, 4, 4, 3, 3, 2, 2, 1, 1,
    };

    /// <summary>The shape of the tile at a position in pixels.</summary>
    [Native("rt_shape_at")] public static extern TileShape ShapeAt(this ref Tilemap map, int x, int y);

    /// <summary>The ground of the slope at a position. <see cref="Nothing"/> if the tile is no slope, or empty in this column.</summary>
    public static short SlopeAt(this ref Tilemap map, int x, int y) {
        TileShape shape = map.ShapeAt(x, y);
        if (shape <= TileShape.Top) return Nothing;
        byte height = map.Heights[(((byte)shape - (byte)TileShape.SlopeUp) << 4) + (x & 15)];
        return height == 0 ? Nothing : (short)((y | 15) + 1 - height);
    }

    /// <summary>True if a single pixel is inside of something solid, also of a slope. Good for bullets and sight.</summary>
    public static bool IsSolid(this ref Tilemap map, int x, int y) =>
        map.ShapeAt(x, y) == TileShape.Solid || map.SlopeAt(x, y) <= y;

    /// <summary>
    /// Looks straight down for a floor: the position of the first one at or below <paramref name="y"/>, or
    /// <see cref="Nothing"/>. Good for shadows, and for enemies that turn around at an edge.
    /// </summary>
    /// <param name="map">The map.</param>
    /// <param name="x">Position in pixels.</param>
    /// <param name="y">Where to start. If this is inside of something solid, it is the result.</param>
    /// <param name="distance">How many pixels to look down.</param>
    public static short FloorBelow(this ref Tilemap map, int x, int y, int distance) {
        short last = (short)(y + distance);
        for (short at = (short)y; at <= last; at = (short)((at | 15) + 1)) {
            TileShape shape = map.ShapeAt(x, at);
            if (shape == TileShape.Empty) continue;
            short floor = (short)(at & ~15);
            if (shape == TileShape.Top && floor < y) continue;
            if (shape > TileShape.Top) floor = map.SlopeAt(x, at);
            if (floor > last) continue; // also if it is Nothing
            return floor < y ? (short)y : floor;
        }
        return Nothing;
    }

    /// <summary>Moves a body by its speed: first to the side, then up or down. It stops at walls, ceilings and floors.</summary>
    /// <param name="map">The map.</param>
    /// <param name="body">The body. Its <see cref="Body.Contacts"/> tell what it ran into.</param>
    public static void Move(this ref Tilemap map, ref Body body) {
        map.MoveX(ref body, body.StepX());
        map.MoveY(ref body, body.StepY());
    }

    /// <summary>Moves a body to the side and stops it at walls. Sets <see cref="Contact.Left"/> or <see cref="Contact.Right"/>.</summary>
    /// <param name="map">The map.</param>
    /// <param name="body">The body.</param>
    /// <param name="pixels">Up to 16 pixels. Negative is left.</param>
    public static void MoveX(this ref Tilemap map, ref Body body, int pixels) {
        body.Contacts &= ~(Contact.Left | Contact.Right);
        if (pixels == 0) return;
        short edge = (short)(body.X + pixels);
        if (pixels > 0) edge += (short)(body.Width - 1);

        // On a slope only the middle of the body is on the ground. Its front is already in the next, higher tile, so the
        // lowest part of the body is looked at separately.
        short feet = (short)(body.Y + body.Height - 1);
        short last = (short)(feet - (body.Width >> 1) - 1);
        if (last < body.Y) last = body.Y;
        bool wall = false;
        for (short y = body.Y; ; y += 16) {
            if (y > last) y = last;
            if (map.ShapeAt(edge, y) == TileShape.Solid) { wall = true; break; }
            if (y == last) break;
        }
        if (!wall && map.ShapeAt(edge, feet) == TileShape.Solid) wall = map.ShapeAt(body.X + (body.Width >> 1), feet) <= TileShape.Top;

        if (!wall) body.X += (short)pixels;
        else if (pixels > 0) {
            body.X = (short)((edge & ~15) - body.Width);
            body.Contacts |= Contact.Right;
        } else {
            body.X = (short)((edge | 15) + 1);
            body.Contacts |= Contact.Left;
        }
    }

    /// <summary>
    /// Moves a body up or down and stops it at ceilings and floors. Call it in every frame, also with 0 pixels: it finds
    /// the floor, and keeps the body on slopes.
    /// </summary>
    /// <param name="map">The map.</param>
    /// <param name="body">The body. Gets the contacts <see cref="Contact.Floor"/>, <see cref="Contact.Slope"/> and <see cref="Contact.Ceiling"/>.</param>
    /// <param name="pixels">Up to 16 pixels. Negative is up.</param>
    /// <param name="stick">
    /// How far down a body that stands on the ground follows it, so that it walks down a slope instead of flying off. Use at
    /// least its horizontal speed in pixels, or 0 to let it fly.
    /// </param>
    public static void MoveY(this ref Tilemap map, ref Body body, int pixels, int stick = 4) {
        bool grounded = (body.Contacts & Contact.Floor) != 0;
        body.Contacts &= ~(Contact.Floor | Contact.Ceiling | Contact.Slope);
        short middle = (short)(body.X + (body.Width >> 1));
        short right = (short)(body.X + body.Width - 1);

        if (pixels < 0) {
            short y = (short)(body.Y + pixels);
            for (short x = body.X; ; x += 16) {
                if (x > right) x = right;
                if (map.ShapeAt(x, y) == TileShape.Solid) {
                    body.Y = (short)((y | 15) + 1);
                    body.Contacts |= Contact.Ceiling;
                    return;
                }
                if (x == right) break;
            }
            body.Y = y;
            // A jump against a slope slides up along it.
            short ground = map.SlopeAt(middle, y + body.Height - 1);
            if (ground < y + body.Height) body.Y = (short)(ground - body.Height);
            return;
        }

        // Slopes: only the middle counts. The ground can be in this tile, in the one above, or a bit further down.
        short feet = (short)(body.Y + body.Height);
        short bottom = (short)(feet + pixels);
        short reach = grounded ? (short)(bottom + stick) : bottom;
        TileShape below = map.ShapeAt(middle, bottom);
        short slope = Nothing;
        if (below > TileShape.Top) slope = map.SlopeAt(middle, bottom);
        else if (below == TileShape.Solid) slope = map.SlopeAt(middle, bottom - 16);
        else if (grounded && ((reach ^ bottom) & 16) != 0) slope = map.SlopeAt(middle, reach);
        if (slope <= reach) {
            body.Y = (short)(slope - body.Height);
            body.Contacts |= Contact.Floor | Contact.Slope;
            return;
        }

        // Flat ground: any part of the body counts.
        short floor = (short)(bottom & ~15);
        for (short x = body.X; ; x += 16) {
            if (x > right) x = right;
            TileShape shape = map.ShapeAt(x, bottom);
            // Coming from above is necessary for Top. Next to a slope it is for Solid, too, because the front may be inside.
            if ((shape == TileShape.Solid && below <= TileShape.Top) || ((shape == TileShape.Solid || shape == TileShape.Top) && floor >= feet)) {
                body.Y = (short)(floor - body.Height);
                body.Contacts |= Contact.Floor;
                return;
            }
            if (x == right) break;
        }
        body.Y += (short)pixels;
    }
}
