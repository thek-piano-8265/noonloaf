namespace Noonloaf.Core;

/// <summary>Direct sunlight inside a room. Everything here is straight-line geometry: no bounce light, no clouds.</summary>
public static class Light
{
    private const double Eps = 1e-9;

    /// <summary>
    /// The part of a window opening that the sun actually gets through, as a rectangle on the inner wall face
    /// (u0, z0, u1, z1). The thickness of the wall trims it: that is why high summer sun barely enters.
    /// </summary>
    public static (double U0, double Z0, double U1, double Z1)? ClearOpening(Room room, RoomWindow window, SunPosition sun)
    {
        if (sun.AltitudeDeg <= 0 || sun.AltitudeDeg < window.SkylineDeg) return null;
        var s = room.ToSun(sun);
        var facing = Vec3.Dot(s, Room.Outward(window.Wall));
        if (facing < 0.01) return null;

        // Walking from the outer face to the inner one, light drifts sideways by -s.along/facing and down by s.Z/facing.
        var along = AlongWall(window.Wall, s);
        var du = -along / facing * Room.WallThickness;
        var dz = -s.Z / facing * Room.WallThickness;
        var u0 = window.Offset - window.Width / 2;
        var u1 = window.Offset + window.Width / 2;
        var a = Math.Max(u0, u0 + du);
        var b = Math.Min(u1, u1 + du);
        var c = Math.Max(window.Sill, window.Sill + dz);
        var d = Math.Min(window.Top, window.Top + dz);
        return b - a > 0.005 && d - c > 0.005 ? (a, c, b, d) : null;
    }

    /// <summary>Corners of the light from one window (or one pane of it) on the horizontal plane at height z.</summary>
    public static Vec3[]? OnPlane(Room room, Wall wall, (double U0, double Z0, double U1, double Z1) opening, SunPosition sun, double z)
    {
        var s = room.ToSun(sun);
        if (s.Z < 0.005) return null;
        var bottom = Math.Max(opening.Z0, z);
        if (opening.Z1 - bottom < 0.005) return null;
        Vec3 Drop(double u, double h)
        {
            var p = room.OnWall(wall, u, h);
            return p - s * ((h - z) / s.Z);
        }
        return [Drop(opening.U0, bottom), Drop(opening.U1, bottom), Drop(opening.U1, opening.Z1), Drop(opening.U0, opening.Z1)];
    }

    /// <summary>Is this point in direct sun? For many points at one moment, build a <see cref="Beams"/> once instead.</summary>
    public static bool IsLit(Room room, SunPosition sun, Vec3 p, Thing? ignore = null) => new Beams(room, sun).Lit(p, ignore);

    /// <summary>Outline of the shadow a box throws on the plane at height z: the hull of its footprint and its displaced top.</summary>
    public static Vec3[] Shadow(Room room, Thing thing, SunPosition sun, double z)
    {
        var s = room.ToSun(sun);
        var k = Math.Max(0, thing.H - z) / Math.Max(s.Z, 0.005);
        var dx = -s.X * k;
        var dy = -s.Y * k;
        Span<(double X, double Y)> pts =
        [
            (thing.MinX, thing.MinY), (thing.MaxX, thing.MinY), (thing.MaxX, thing.MaxY), (thing.MinX, thing.MaxY),
            (thing.MinX + dx, thing.MinY + dy), (thing.MaxX + dx, thing.MinY + dy),
            (thing.MaxX + dx, thing.MaxY + dy), (thing.MinX + dx, thing.MaxY + dy),
        ];
        return Hull(pts.ToArray()).Select(q => new Vec3(q.X, q.Y, z)).ToArray();
    }

    public static double AlongWall(Wall wall, Vec3 v) => wall switch
    {
        Wall.Top => v.X,
        Wall.Right => -v.Y,
        Wall.Bottom => -v.X,
        _ => v.Y,
    };

    /// <summary>Distance from a point to a wall, straight across the room.</summary>
    public static double WallDistanceTo(Room room, Wall wall, Vec3 p) => WallDistance(room, wall, p);

    internal static double WallDistance(Room room, Wall wall, Vec3 p) => wall switch
    {
        Wall.Top => room.Depth - p.Y,
        Wall.Right => room.Width - p.X,
        Wall.Bottom => p.Y,
        _ => p.X,
    };

    internal static double UOf(Room room, Wall wall, Vec3 p) => wall switch
    {
        Wall.Top => p.X,
        Wall.Right => room.Depth - p.Y,
        Wall.Bottom => room.Width - p.X,
        _ => p.Y,
    };

    internal static bool HitsBox(Vec3 p, Vec3 d, Thing b)
    {
        double near = 1e-4, far = double.MaxValue;
        return Slab(p.X, d.X, b.MinX, b.MaxX) && Slab(p.Y, d.Y, b.MinY, b.MaxY) && Slab(p.Z, d.Z, 0, b.H) && far - near > 1e-6;

        bool Slab(double o, double v, double lo, double hi)
        {
            if (Math.Abs(v) < Eps) return o > lo && o < hi;
            var a = (lo - o) / v;
            var c = (hi - o) / v;
            if (a > c) (a, c) = (c, a);
            near = Math.Max(near, a);
            far = Math.Min(far, c);
            return far > near;
        }
    }

    private static List<(double X, double Y)> Hull((double X, double Y)[] pts)
    {
        Array.Sort(pts);
        var hull = new List<(double X, double Y)>();
        for (var pass = 0; pass < 2; pass++)
        {
            var start = hull.Count;
            foreach (var p in pass == 0 ? pts : pts.Reverse())
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;

        static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    }
}

/// <summary>The sun at one moment, already matched to the windows it comes through. Cheap to ask about many points.</summary>
public sealed class Beams
{
    private readonly Room _room;
    private readonly List<(Wall Wall, double Facing, (double U0, double Z0, double U1, double Z1) Opening)> _open = [];

    public Beams(Room room, SunPosition sun)
    {
        _room = room;
        Sun = sun;
        if (!sun.IsUp) return;
        ToSun = room.ToSun(sun);
        foreach (var w in room.Windows)
            if (Light.ClearOpening(room, w, sun) is { } o)
                _open.Add((w.Wall, Vec3.Dot(ToSun, Room.Outward(w.Wall)), o));
    }

    public SunPosition Sun { get; }
    public Vec3 ToSun { get; }

    /// <summary>False when no window lets the sun in at this moment.</summary>
    public bool Any => _open.Count > 0;

    /// <summary>Casts one ray from the point back to the sun: it has to leave through a window and miss the furniture.</summary>
    public bool Lit(Vec3 p, Thing? ignore = null)
    {
        var through = false;
        foreach (var (wall, facing, o) in _open)
        {
            var hit = p + ToSun * (Light.WallDistance(_room, wall, p) / facing);
            if (hit.Z < o.Z0 || hit.Z > o.Z1) continue;
            var u = Light.UOf(_room, wall, hit);
            if (u >= o.U0 && u <= o.U1) { through = true; break; }
        }
        if (!through) return false;
        foreach (var thing in _room.Things)
            if (thing.H >= 0.05 && !ReferenceEquals(thing, ignore) && Light.HitsBox(p, ToSun, thing)) return false;
        return true;
    }
}
