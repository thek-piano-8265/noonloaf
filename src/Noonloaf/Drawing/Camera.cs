using Noonloaf.Core;
using SkiaSharp;

namespace Noonloaf.Drawing;

public static class Outline
{
    /// <summary>Build a path in one go.</summary>
    public static SKPath Shape(Action<SKPathBuilder> pen)
    {
        using var builder = new SKPathBuilder();
        pen(builder);
        return builder.Detach();
    }
}

/// <summary>An orthographic camera that circles the room at a fixed tilt.</summary>
public sealed class Camera
{
    private const double Tilt = 37 * Math.PI / 180;
    private static readonly double SinTilt = Math.Sin(Tilt), CosTilt = Math.Cos(Tilt);
    private double _cx, _cy, _sin, _cos;

    public double Yaw { get; private set; }
    public float Scale { get; private set; }
    public SKPoint Origin { get; private set; }
    /// <summary>Radius of the ring that carries the compass and the sun's path.</summary>
    public double Ring { get; private set; }

    public void Frame(Room room, double yaw, float width, float height, float zoom)
    {
        Yaw = yaw;
        _sin = Math.Sin(yaw);
        _cos = Math.Cos(yaw);
        _cx = room.Width / 2;
        _cy = room.Depth / 2;
        Ring = Math.Sqrt(_cx * _cx + _cy * _cy) * 1.32;
        var fitX = width / (Ring * 2.16);
        var fitY = height / (Ring * SinTilt * 2.05 + room.Height * CosTilt * 1.1);
        Scale = (float)Math.Min(fitX, fitY) * zoom;
        Origin = new(width / 2, (float)(height * 0.5 + (room.Height * CosTilt * 0.42) * Scale));
    }

    public void Shift(float x, float y) => Origin = new(Origin.X + x, Origin.Y + y);

    /// <summary>Distance away from the viewer. Bigger is further back.</summary>
    public double Away(double x, double y) => (x - _cx) * _sin + (y - _cy) * _cos;

    public SKPoint Project(Vec3 p)
    {
        var dx = p.X - _cx;
        var dy = p.Y - _cy;
        var right = dx * _cos - dy * _sin;
        var away = dx * _sin + dy * _cos;
        return new((float)(Origin.X + right * Scale), (float)(Origin.Y - (away * SinTilt + p.Z * CosTilt) * Scale));
    }

    public SKPoint Project(double x, double y, double z) => Project(new Vec3(x, y, z));

    /// <summary>Where a screen point touches the horizontal plane at height z.</summary>
    public (double X, double Y) Unproject(SKPoint p, double z = 0)
    {
        var right = (p.X - Origin.X) / Scale;
        var away = (-(p.Y - Origin.Y) / Scale - z * CosTilt) / SinTilt;
        return (_cx + right * _cos + away * _sin, _cy - right * _sin + away * _cos);
    }

    public bool IsBack(Wall wall)
    {
        var n = Room.Outward(wall);
        return n.X * _sin + n.Y * _cos > 0;
    }

    /// <summary>Centre of the ring plus a direction, for the sun and its path.</summary>
    public SKPoint Sky(Vec3 direction, out bool behind)
    {
        behind = direction.X * _sin + direction.Y * _cos > -0.12;
        return Project(new Vec3(_cx, _cy, 0) + direction * Ring);
    }

    public SKPath Quad(params ReadOnlySpan<Vec3> corners)
    {
        using var path = new SKPathBuilder();
        for (var i = 0; i < corners.Length; i++)
        {
            var p = Project(corners[i]);
            if (i == 0) path.MoveTo(p); else path.LineTo(p);
        }
        path.Close();
        return path.Detach();
    }
}
