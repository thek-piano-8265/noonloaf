namespace Noonloaf.Core;

/// <summary>The four walls, named by where they sit on the plan, not by compass direction.</summary>
public enum Wall { Top, Right, Bottom, Left }

public enum ThingKind { Bed, Sofa, Desk, Rug, Plant, Bookshelf, Box }

/// <summary>A window. Offset is the distance in metres from the wall's left end (seen from inside) to the window's centre.</summary>
public sealed record RoomWindow(Wall Wall, double Offset, double Width, double Sill, double Height)
{
    /// <summary>Angle above the horizon hidden by whatever stands across the street.</summary>
    public double SkylineDeg { get; init; }
    public double Top => Sill + Height;
}

/// <summary>A piece of furniture as an upright box: centre on the plan, footprint and height in metres.</summary>
public sealed record Thing(ThingKind Kind, double X, double Y, double W, double D, double H)
{
    public string Name { get; init; } = Kind.ToString();
    /// <summary>Direct sun this thing wants, in hours a day. Only plants use it.</summary>
    public double WantsSunHours { get; init; }
    public double MinX => X - W / 2;
    public double MaxX => X + W / 2;
    public double MinY => Y - D / 2;
    public double MaxY => Y + D / 2;
    public bool Covers(double x, double y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
}

public sealed record Place(string Name, double Latitude, double Longitude, string ZoneId)
{
    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(ZoneId);
}

/// <summary>
/// A rectangular room. X runs along the bottom wall, Y from the bottom wall to the top wall.
/// FacingDeg is the compass azimuth you look at when facing the top wall from inside.
/// </summary>
public sealed record Room(string Name, double Width, double Depth, double Height, double FacingDeg, Place Place)
{
    public const double WallThickness = 0.22;
    public IReadOnlyList<RoomWindow> Windows { get; init; } = [];
    public IReadOnlyList<Thing> Things { get; init; } = [];

    public double WallLength(Wall wall) => wall is Wall.Top or Wall.Bottom ? Width : Depth;

    public double WallAzimuth(Wall wall) => ((FacingDeg + 90 * (int)wall) % 360 + 360) % 360;

    /// <summary>Point on the inner face of a wall, u metres from its left end as seen from inside, z metres up.</summary>
    public Vec3 OnWall(Wall wall, double u, double z) => wall switch
    {
        Wall.Top => new(u, Depth, z),
        Wall.Right => new(Width, Depth - u, z),
        Wall.Bottom => new(Width - u, 0, z),
        _ => new(0, u, z),
    };

    public static Vec3 Outward(Wall wall) => wall switch
    {
        Wall.Top => new(0, 1, 0),
        Wall.Right => new(1, 0, 0),
        Wall.Bottom => new(0, -1, 0),
        _ => new(-1, 0, 0),
    };

    /// <summary>Unit vector pointing from the room to the sun, in room coordinates.</summary>
    public Vec3 ToSun(SunPosition sun)
    {
        var a = (sun.AzimuthDeg - FacingDeg) * Math.PI / 180;
        var h = sun.AltitudeDeg * Math.PI / 180;
        return new(Math.Sin(a) * Math.Cos(h), Math.Cos(a) * Math.Cos(h), Math.Sin(h));
    }

    public SunPosition SunAt(DateTimeOffset time) => Solar.At(time, Place.Latitude, Place.Longitude);
}

public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
