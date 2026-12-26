using Noonloaf.Core;
using SkiaSharp;
using static Noonloaf.Drawing.Outline;

namespace Noonloaf.Drawing;

/// <summary>What to draw. The canvas and the small season previews share this.</summary>
public sealed record Scene(Room Room, SunPosition Sun, IReadOnlyList<SunPosition> DayPath)
{
    public Thing? Selected { get; init; }
    public RoomWindow? SelectedWindow { get; init; }
    public bool ShowSky { get; init; } = true;
    /// <summary>How happy each plant is, 0 to 1. Unhappy plants droop.</summary>
    public Func<Thing, float> Perk { get; init; } = _ => 1;
}

/// <summary>
/// Draws the cutaway room with SkiaSharp. The light is not a texture: every patch is a window opening
/// projected along the sun's direction, minus the shadows of the furniture.
/// </summary>
public sealed class RoomPainter
{
    private readonly Camera _cam;
    private readonly Scene _scene;
    private readonly Room _room;
    private readonly Beams _beams;
    private readonly float _px;
    private readonly List<(Wall Wall, (double U0, double Z0, double U1, double Z1) Pane)> _panes = [];
    private readonly byte _shade;

    public RoomPainter(Camera camera, Scene scene)
    {
        _cam = camera;
        _scene = scene;
        _room = scene.Room;
        _beams = new Beams(_room, scene.Sun);
        _px = camera.Scale / 100f;
        _shade = Palette.ShadeAlpha(scene.Sun.AltitudeDeg);
        foreach (var w in _room.Windows)
            if (Light.ClearOpening(_room, w, scene.Sun) is { } o)
                foreach (var pane in Panes(w))
                {
                    var clipped = (Math.Max(pane.U0, o.U0), Math.Max(pane.Z0, o.Z0), Math.Min(pane.U1, o.U1), Math.Min(pane.Z1, o.Z1));
                    if (clipped.Item3 - clipped.Item1 > 0.01 && clipped.Item4 - clipped.Item2 > 0.01) _panes.Add((w.Wall, clipped));
                }
    }

    private static IEnumerable<(double U0, double Z0, double U1, double Z1)> Panes(RoomWindow w)
    {
        const double bar = 0.035;
        var columns = Math.Max(1, (int)Math.Round(w.Width / 0.8));
        var rows = w.Height > 1.0 ? 2 : 1;
        for (var c = 0; c < columns; c++)
            for (var r = 0; r < rows; r++)
            {
                var u = w.Offset - w.Width / 2;
                yield return (u + w.Width * c / columns + bar, w.Sill + w.Height * r / rows + bar,
                              u + w.Width * (c + 1) / columns - bar, w.Sill + w.Height * (r + 1) / rows - bar);
            }
    }

    // ---- Layers, back to front ----

    public void Background(SKCanvas canvas, float width, float height)
    {
        var (top, bottom) = Palette.Sky(_scene.Sun.AltitudeDeg);
        using var paint = new SKPaint { IsAntialias = true };
        using (var shader = SKShader.CreateLinearGradient(new(0, 0), new(0, height), [top, bottom], SKShaderTileMode.Clamp))
        {
            paint.Shader = shader;
            canvas.DrawRect(0, 0, width, height, paint);
            paint.Shader = null;
        }
        if (_scene.Sun.AltitudeDeg < -4)
        {
            var random = new Random(11);
            var glow = (float)Math.Clamp((-4 - _scene.Sun.AltitudeDeg) / 10, 0, 1);
            for (var i = 0; i < 70; i++)
            {
                paint.Color = SKColors.White.WithAlpha((byte)(glow * random.Next(50, 190)));
                canvas.DrawCircle((float)random.NextDouble() * width, (float)random.NextDouble() * height * 0.7f, 0.6f + (float)random.NextDouble() * 1.1f, paint);
            }
        }
    }

    public void SkyRing(SKCanvas canvas, bool behindRoom)
    {
        if (!_scene.ShowSky) return;
        using var paint = new SKPaint { IsAntialias = true };
        var night = _scene.Sun.AltitudeDeg < -3;
        var line = night ? new SKColor(255, 255, 255, 70) : Palette.Ink.WithAlpha(60);
        if (behindRoom)
        {
            var center = _cam.Origin;
            var rx = (float)_cam.Ring * _cam.Scale;
            var ry = rx * (float)Math.Sin(37 * Math.PI / 180);
            paint.Color = night ? new SKColor(255, 255, 255, 16) : new SKColor(255, 255, 255, 90);
            canvas.DrawOval(center, new SKSize(rx, ry), paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1.2f;
            paint.Color = line;
            canvas.DrawOval(center, new SKSize(rx, ry), paint);
            paint.Style = SKPaintStyle.Fill;
            using var bold = new SKFont(Fonts.Bold, Math.Clamp(17 * _px, 11, 19));
            foreach (var (name, azimuth) in new[] { ("N", 0.0), ("E", 90.0), ("S", 180.0), ("W", 270.0) })
            {
                var d = _room.ToSun(new SunPosition(0, azimuth));
                var p = _cam.Project(new Vec3(_room.Width / 2, _room.Depth / 2, 0) + d * (_cam.Ring * 1.0));
                paint.Color = night ? new SKColor(0x2A, 0x30, 0x5C) : new SKColor(0xFF, 0xF8, 0xEC);
                canvas.DrawCircle(p, bold.Size * 0.85f, paint);
                paint.Color = name == "N" ? Palette.Marigold : night ? SKColors.White : Palette.Ink;
                canvas.DrawText(name, p.X, p.Y + bold.Size * 0.36f, SKTextAlign.Center, bold, paint);
            }
        }

        // The sun's whole path for the day.
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeCap = SKStrokeCap.Round;
        paint.StrokeWidth = Math.Clamp(3 * _px, 2, 4);
        paint.Color = (night ? new SKColor(255, 224, 160) : Palette.Marigold).WithAlpha(behindRoom ? (byte)150 : (byte)120);
        using (var dash = SKPathEffect.CreateDash([1, paint.StrokeWidth * 2.6f], 0))
        {
            paint.PathEffect = dash;
            for (var i = 1; i < _scene.DayPath.Count; i++)
            {
                if (_scene.DayPath[i].AltitudeDeg < -0.5) continue;
                var a = _cam.Sky(_room.ToSun(_scene.DayPath[i - 1]), out var back);
                var b = _cam.Sky(_room.ToSun(_scene.DayPath[i]), out _);
                if (back == behindRoom) canvas.DrawLine(a, b, paint);
            }
            paint.PathEffect = null;
        }
        paint.Style = SKPaintStyle.Fill;

        if (_scene.Sun.AltitudeDeg < -1) return;
        var at = _cam.Sky(_beams.Sun.IsUp ? _beams.ToSun : _room.ToSun(_scene.Sun), out var sunBehind);
        var r = Math.Clamp(24 * _px, 14, 30);
        if (sunBehind != behindRoom)
        {
            // Behind a wall the sun is still there to hold: draw its outline on top of the room.
            if (behindRoom) return;
            paint.Color = Palette.Sun.WithAlpha(70);
            canvas.DrawCircle(at, r, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 2;
            paint.Color = Palette.Marigold;
            canvas.DrawCircle(at, r, paint);
            return;
        }
        using (var glow = SKShader.CreateRadialGradient(at, r * 3.4f, [new SKColor(255, 214, 120, 190), new SKColor(255, 200, 90, 0)], SKShaderTileMode.Clamp))
        {
            paint.Shader = glow;
            canvas.DrawCircle(at, r * 3.4f, paint);
            paint.Shader = null;
        }
        paint.Color = _scene.Sun.AltitudeDeg < 7 ? new SKColor(0xFF, 0x9E, 0x4A) : Palette.Sun;
        canvas.DrawCircle(at, r, paint);
        paint.Color = new SKColor(255, 246, 214);
        canvas.DrawCircle(at, r * 0.62f, paint);
    }

    public void Shell(SKCanvas canvas)
    {
        using var paint = new SKPaint { IsAntialias = true };
        var w = _room.Width;
        var d = _room.Depth;

        // Slab under the floor, so the room reads as a cut model.
        const double slab = -0.18;
        foreach (var (a, b, wall) in new[] { ((0.0, 0.0), (w, 0.0), Wall.Bottom), ((w, 0.0), (w, d), Wall.Right), ((w, d), (0.0, d), Wall.Top), ((0.0, d), (0.0, 0.0), Wall.Left) })
        {
            if (_cam.IsBack(wall)) continue;
            using var side = _cam.Quad(new(a.Item1, a.Item2, 0), new(b.Item1, b.Item2, 0), new(b.Item1, b.Item2, slab), new(a.Item1, a.Item2, slab));
            paint.Color = Palette.Dim(new SKColor(0xB7, 0x8F, 0x66), wall is Wall.Bottom or Wall.Top ? 0.85f : 0.72f);
            canvas.DrawPath(side, paint);
        }

        using var floor = _cam.Quad(new(0, 0, 0), new(w, 0, 0), new(w, d, 0), new(0, d, 0));
        paint.Color = Palette.Floor;
        canvas.DrawPath(floor, paint);
        canvas.Save();
        canvas.ClipPath(floor, antialias: true);
        Planks(canvas, paint);
        foreach (var rug in _room.Things.Where(t => t.Kind == ThingKind.Rug)) Rug(canvas, paint, rug);
        canvas.Restore();
        Shade(canvas, floor, 0, null);

        foreach (var wall in Enum.GetValues<Wall>().Where(_cam.IsBack)) BackWall(canvas, wall);
    }

    public void LightShafts(SKCanvas canvas)
    {
        if (_panes.Count == 0) return;
        var s = _beams.ToSun;
        using var paint = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus };
        var strength = (byte)Math.Clamp(30 + _scene.Sun.AltitudeDeg * 0.5, 26, 52);
        foreach (var (wall, p) in _panes)
        {
            var from = new[] { _room.OnWall(wall, p.U0, p.Z0), _room.OnWall(wall, p.U1, p.Z0), _room.OnWall(wall, p.U1, p.Z1), _room.OnWall(wall, p.U0, p.Z1) };
            var to = from.Select(c => c - s * Exit(c, s)).ToArray();
            using var path = HullPath([.. from.Concat(to).Select(_cam.Project)]);
            var a = Mid(from.Select(_cam.Project));
            var b = Mid(to.Select(_cam.Project));
            using var shader = SKShader.CreateLinearGradient(a, b, [new SKColor(255, 232, 178, strength), new SKColor(255, 214, 140, (byte)(strength / 4))], SKShaderTileMode.Clamp);
            paint.Shader = shader;
            canvas.DrawPath(path, paint);
            paint.Shader = null;
        }

        static SKPoint Mid(IEnumerable<SKPoint> pts)
        {
            var list = pts.ToArray();
            return new(list.Average(p => p.X), list.Average(p => p.Y));
        }
    }

    /// <summary>Distance the light travels from a window before it meets the floor or a wall.</summary>
    private double Exit(Vec3 p, Vec3 s)
    {
        var t = s.Z > 1e-4 ? p.Z / s.Z : 1e3;
        if (s.X > 1e-4 && p.X > 1e-6) t = Math.Min(t, p.X / s.X);
        if (s.X < -1e-4 && p.X < _room.Width - 1e-6) t = Math.Min(t, (p.X - _room.Width) / s.X);
        if (s.Y > 1e-4 && p.Y > 1e-6) t = Math.Min(t, p.Y / s.Y);
        if (s.Y < -1e-4 && p.Y < _room.Depth - 1e-6) t = Math.Min(t, (p.Y - _room.Depth) / s.Y);
        return t;
    }

    /// <summary>Near walls are cut away; a low edge and ghost window frames keep them readable and draggable.</summary>
    public void NearWalls(SKCanvas canvas)
    {
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var wall in Enum.GetValues<Wall>())
        {
            if (_cam.IsBack(wall)) continue;
            var length = _room.WallLength(wall);
            using var curb = _cam.Quad(_room.OnWall(wall, 0, 0), _room.OnWall(wall, length, 0), _room.OnWall(wall, length, 0.07), _room.OnWall(wall, 0, 0.07));
            paint.Style = SKPaintStyle.Fill;
            paint.Color = Palette.Mix(Palette.WallPaint, Palette.Shade, _shade / 400f);
            canvas.DrawPath(curb, paint);
            foreach (var w in _room.Windows.Where(w => w.Wall == wall))
            {
                using var frame = WindowQuad(w);
                paint.Color = new SKColor(255, 255, 255, 34);
                canvas.DrawPath(frame, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = Math.Clamp(3 * _px, 1.5f, 4);
                paint.Color = ReferenceEquals(w, _scene.SelectedWindow) ? Palette.Marigold : new SKColor(255, 255, 255, 170);
                canvas.DrawPath(frame, paint);
                paint.Style = SKPaintStyle.Fill;
            }
        }
    }

    public SKPath WindowQuad(RoomWindow w)
    {
        var u0 = w.Offset - w.Width / 2;
        var u1 = w.Offset + w.Width / 2;
        return _cam.Quad(_room.OnWall(w.Wall, u0, w.Sill), _room.OnWall(w.Wall, u1, w.Sill), _room.OnWall(w.Wall, u1, w.Top), _room.OnWall(w.Wall, u0, w.Top));
    }

    // ---- Light on surfaces ----

    /// <summary>Sunlit outline on the horizontal plane at height z, in screen space.</summary>
    private SKPath LitOnPlane(double z, Thing? self)
    {
        var lit = new SKPath();
        foreach (var (wall, pane) in _panes)
        {
            if (Light.OnPlane(_room, wall, pane, _scene.Sun, z) is not { } quad) continue;
            using var piece = _cam.Quad(quad);
            using var joined = lit.Op(piece, SKPathOp.Union);
            if (joined is not null) { lit.Dispose(); lit = new SKPath(joined); }
        }
        foreach (var t in _room.Things)
        {
            if (ReferenceEquals(t, self) || t.H <= z + 0.02 || t.Kind == ThingKind.Rug || lit.IsEmpty) continue;
            using var shadow = _cam.Quad(Light.Shadow(_room, t, _scene.Sun, z));
            using var rest = lit.Op(shadow, SKPathOp.Difference);
            if (rest is not null) { lit.Dispose(); lit = new SKPath(rest); }
        }
        return lit;
    }

    /// <summary>Dims a surface everywhere the sun does not reach, and warms it where it does.</summary>
    private void Shade(SKCanvas canvas, SKPath surface, double z, Thing? self)
    {
        using var lit = LitOnPlane(z, self);
        Shade(canvas, surface, lit);
    }

    private void Shade(SKCanvas canvas, SKPath surface, SKPath lit)
    {
        using var paint = new SKPaint { IsAntialias = true };
        using var dark = lit.IsEmpty ? null : surface.Op(lit, SKPathOp.Difference);
        canvas.Save();
        canvas.ClipPath(surface, antialias: true);
        paint.Color = Palette.Shade.WithAlpha(_shade);
        using (var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(0.6f, 1.6f * _px)))
        {
            if (dark is not null) paint.MaskFilter = soft;
            canvas.DrawPath(dark ?? surface, paint);
            if (!lit.IsEmpty)
            {
                var low = (float)Math.Clamp(1 - _scene.Sun.AltitudeDeg / 25, 0, 1);
                paint.Color = Palette.Mix(new SKColor(255, 236, 178, 84), new SKColor(255, 176, 92, 120), low);
                canvas.DrawPath(lit, paint);
            }
            paint.MaskFilter = null;
        }
        canvas.Restore();
    }

    private void BackWall(SKCanvas canvas, Wall wall)
    {
        using var paint = new SKPaint { IsAntialias = true };
        var length = _room.WallLength(wall);
        var top = _room.Height;
        using var face = _cam.Quad(_room.OnWall(wall, 0, 0), _room.OnWall(wall, length, 0), _room.OnWall(wall, length, top), _room.OnWall(wall, 0, top));
        paint.Color = Palette.Dim(Palette.WallPaint, wall is Wall.Top or Wall.Bottom ? 1f : 0.95f);
        canvas.DrawPath(face, paint);
        using (var skirting = _cam.Quad(_room.OnWall(wall, 0, 0), _room.OnWall(wall, length, 0), _room.OnWall(wall, length, 0.09), _room.OnWall(wall, 0, 0.09)))
        {
            paint.Color = SKColors.White;
            canvas.DrawPath(skirting, paint);
        }

        using var lit = LitOnWall(wall);
        Shade(canvas, face, lit);

        // Thickness of the wall seen from above.
        var n = Room.Outward(wall) * Room.WallThickness;
        using (var rim = _cam.Quad(_room.OnWall(wall, 0, top), _room.OnWall(wall, length, top), _room.OnWall(wall, length, top) + n, _room.OnWall(wall, 0, top) + n))
        {
            paint.Color = Palette.Mix(new SKColor(0xFF, 0xFA, 0xF2), Palette.Shade, _shade / 520f);
            canvas.DrawPath(rim, paint);
        }

        foreach (var w in _room.Windows.Where(w => w.Wall == wall)) WindowOnBackWall(canvas, paint, w);
    }

    /// <summary>Sun that crosses the room and climbs the far wall, minus furniture shadows.</summary>
    private SKPath LitOnWall(Wall wall)
    {
        var lit = new SKPath();
        if (_panes.Count == 0) return lit;
        var s = _beams.ToSun;
        var facing = -Vec3.Dot(s, Room.Outward(wall));
        if (facing < 0.02) return lit;
        Vec3 Land(Vec3 p) => p - s * (Light.WallDistanceTo(_room, wall, p) / facing);
        foreach (var (from, p) in _panes)
        {
            if (from == wall) continue;
            using var piece = _cam.Quad(Land(_room.OnWall(from, p.U0, p.Z0)), Land(_room.OnWall(from, p.U1, p.Z0)), Land(_room.OnWall(from, p.U1, p.Z1)), Land(_room.OnWall(from, p.U0, p.Z1)));
            using var joined = lit.Op(piece, SKPathOp.Union);
            if (joined is not null) { lit.Dispose(); lit = new SKPath(joined); }
        }
        foreach (var t in _room.Things)
        {
            if (t.Kind == ThingKind.Rug || lit.IsEmpty) continue;
            var corners = Corners(t).Select(c => _cam.Project(Land(c))).ToArray();
            using var shadow = HullPath(corners);
            using var rest = lit.Op(shadow, SKPathOp.Difference);
            if (rest is not null) { lit.Dispose(); lit = new SKPath(rest); }
        }
        return lit;
    }

    private void WindowOnBackWall(SKCanvas canvas, SKPaint paint, RoomWindow w)
    {
        using var hole = WindowQuad(w);
        var (skyTop, skyBottom) = Palette.Sky(_scene.Sun.AltitudeDeg);
        var bounds = hole.Bounds;
        canvas.Save();
        canvas.ClipPath(hole, antialias: true);
        using (var sky = SKShader.CreateLinearGradient(new(0, bounds.Top), new(0, bounds.Bottom), [Palette.Mix(skyTop, SKColors.White, 0.25f), Palette.Mix(skyBottom, SKColors.White, 0.35f)], SKShaderTileMode.Clamp))
        {
            paint.Shader = sky;
            canvas.DrawPath(hole, paint);
            paint.Shader = null;
        }
        // The building across the street, as tall as the skyline angle says when you stand two metres back.
        if (w.SkylineDeg > 0)
        {
            var h = Math.Min(w.Top, 1.5 + 2 * Math.Tan(w.SkylineDeg * Math.PI / 180));
            var u0 = w.Offset - w.Width / 2;
            var u1 = w.Offset + w.Width / 2;
            var step = w.Width / 3;
            paint.Color = Palette.Mix(new SKColor(0x9A, 0xA9, 0xB8), new SKColor(0x22, 0x27, 0x47), _shade / 190f);
            for (var i = 0; i < 3; i++)
            {
                var z = h - (i == 1 ? 0 : 0.12 + 0.05 * i);
                if (z <= w.Sill) continue;
                using var block = _cam.Quad(_room.OnWall(w.Wall, u0 + step * i, w.Sill), _room.OnWall(w.Wall, u0 + step * (i + 1), w.Sill), _room.OnWall(w.Wall, u0 + step * (i + 1), z), _room.OnWall(w.Wall, u0 + step * i, z));
                canvas.DrawPath(block, paint);
            }
        }
        // Reveal: the thickness of the wall on the far side and at the sill.
        var n = Room.Outward(w.Wall) * Room.WallThickness;
        var a = w.Offset - w.Width / 2;
        var b = w.Offset + w.Width / 2;
        paint.Color = Palette.Mix(new SKColor(0xFF, 0xF7, 0xE8), Palette.Shade, _shade / 460f);
        using (var sill = _cam.Quad(_room.OnWall(w.Wall, a, w.Sill), _room.OnWall(w.Wall, b, w.Sill), _room.OnWall(w.Wall, b, w.Sill) + n, _room.OnWall(w.Wall, a, w.Sill) + n))
            canvas.DrawPath(sill, paint);
        paint.Color = Palette.Dim(paint.Color, 0.9f);
        foreach (var u in new[] { a, b })
            using (var jamb = _cam.Quad(_room.OnWall(w.Wall, u, w.Sill), _room.OnWall(w.Wall, u, w.Top), _room.OnWall(w.Wall, u, w.Top) + n, _room.OnWall(w.Wall, u, w.Sill) + n))
            {
                var away = Room.Outward(w.Wall);
                var visible = _cam.Project(_room.OnWall(w.Wall, u, w.Sill) + away * 0.2).X - _cam.Project(_room.OnWall(w.Wall, u, w.Sill)).X;
                if (Math.Abs(visible) > 0.5) canvas.DrawPath(jamb, paint);
            }
        canvas.Restore();

        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeJoin = SKStrokeJoin.Round;
        paint.Color = ReferenceEquals(w, _scene.SelectedWindow) ? Palette.Marigold : Palette.Mix(SKColors.White, Palette.Shade, _shade / 620f);
        paint.StrokeWidth = Math.Max(1.2f, 4.5f * _px);
        foreach (var pane in Panes(w))
        {
            using var glass = _cam.Quad(_room.OnWall(w.Wall, pane.U0, pane.Z0), _room.OnWall(w.Wall, pane.U1, pane.Z0), _room.OnWall(w.Wall, pane.U1, pane.Z1), _room.OnWall(w.Wall, pane.U0, pane.Z1));
            canvas.DrawPath(glass, paint);
        }
        paint.StrokeWidth = Math.Max(1.6f, 6.5f * _px);
        canvas.DrawPath(hole, paint);
        paint.Style = SKPaintStyle.Fill;
    }

    // ---- Floor and furniture ----

    private void Planks(SKCanvas canvas, SKPaint paint)
    {
        var random = new Random(3);
        var row = 0;
        for (var y = 0.0; y < _room.Depth; y += 0.19, row++)
        {
            var x = -random.NextDouble() * 1.4;
            while (x < _room.Width)
            {
                var length = 1.1 + random.NextDouble() * 0.8;
                using var plank = _cam.Quad(new(x, y, 0), new(x + length, y, 0), new(x + length, y + 0.19, 0), new(x, y + 0.19, 0));
                paint.Color = Palette.Dim(Palette.Floor, 0.93f + (float)random.NextDouble() * 0.1f);
                canvas.DrawPath(plank, paint);
                x += length;
            }
            paint.Color = new SKColor(0x9A, 0x70, 0x45, 60);
            paint.StrokeWidth = Math.Max(0.6f, _px);
            canvas.DrawLine(_cam.Project(0, y, 0), _cam.Project(_room.Width, y, 0), paint);
        }
    }

    private void Rug(SKCanvas canvas, SKPaint paint, Thing t)
    {
        void Layer(double inset, SKColor color)
        {
            using var q = _cam.Quad(new(t.MinX + inset, t.MinY + inset, 0), new(t.MaxX - inset, t.MinY + inset, 0), new(t.MaxX - inset, t.MaxY - inset, 0), new(t.MinX + inset, t.MaxY - inset, 0));
            paint.Color = color;
            canvas.DrawPath(q, paint);
        }
        Layer(0, new(0xB8, 0x4A, 0x3E));
        Layer(0.07, new(0xF3, 0xE3, 0xC8));
        Layer(0.12, new(0xC9, 0x5B, 0x48));
        Layer(0.32, new(0xD9, 0x7A, 0x5C));
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = Math.Max(1, 2.2f * _px);
        paint.Color = new(0xF3, 0xE3, 0xC8, 200);
        var steps = (int)Math.Max(2, t.W / 0.35);
        for (var i = 0; i < steps; i++)
        {
            var x = t.MinX + 0.4 + (t.W - 0.8) * i / Math.Max(1, steps - 1);
            using var diamond = _cam.Quad(new(x, t.Y - 0.13, 0), new(x + 0.1, t.Y, 0), new(x, t.Y + 0.13, 0), new(x - 0.1, t.Y, 0));
            canvas.DrawPath(diamond, paint);
        }
        paint.Style = SKPaintStyle.Fill;
        if (ReferenceEquals(t, _scene.Selected)) Highlight(canvas, t);
    }

    private static Vec3[] Corners(Thing t) =>
    [
        new(t.MinX, t.MinY, 0), new(t.MaxX, t.MinY, 0), new(t.MaxX, t.MaxY, 0), new(t.MinX, t.MaxY, 0),
        new(t.MinX, t.MinY, t.H), new(t.MaxX, t.MinY, t.H), new(t.MaxX, t.MaxY, t.H), new(t.MinX, t.MaxY, t.H),
    ];

    public SKPath Silhouette(Thing t) => HullPath([.. Corners(t).Select(_cam.Project)]);

    /// <summary>Things sorted so that nearer ones are painted later.</summary>
    public IEnumerable<Thing> FarToNear() => _room.Things.Where(t => t.Kind != ThingKind.Rug).OrderByDescending(t => _cam.Away(t.X, t.Y));

    public void Furniture(SKCanvas canvas, Thing t)
    {
        ContactShadow(canvas, t);
        switch (t.Kind)
        {
            case ThingKind.Bed: Bed(canvas, t); break;
            case ThingKind.Sofa: Sofa(canvas, t); break;
            case ThingKind.Desk: Desk(canvas, t); break;
            case ThingKind.Bookshelf: Bookshelf(canvas, t); break;
            case ThingKind.Box: Cardboard(canvas, t); break;
            case ThingKind.Plant: Plant(canvas, t); break;
        }
        if (ReferenceEquals(t, _scene.Selected)) Highlight(canvas, t);
    }

    private void Highlight(SKCanvas canvas, Thing t)
    {
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(2, 3 * _px), Color = Palette.Marigold, StrokeJoin = SKStrokeJoin.Round };
        using var hull = Silhouette(t);
        canvas.DrawPath(hull, paint);
    }

    private void ContactShadow(SKCanvas canvas, Thing t)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = Palette.Shade.WithAlpha(70) };
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(1.5f, 6 * _px));
        paint.MaskFilter = blur;
        const double g = 0.05;
        using var q = _cam.Quad(new(t.MinX - g, t.MinY - g, 0), new(t.MaxX + g, t.MinY - g, 0), new(t.MaxX + g, t.MaxY + g, 0), new(t.MinX - g, t.MaxY + g, 0));
        canvas.DrawPath(q, paint);
    }

    /// <summary>A shaded box. The top takes the real light; the sides take a flat tone.</summary>
    private void Block(SKCanvas canvas, double x0, double y0, double z0, double x1, double y1, double z1, SKColor color, Thing self, bool lightTop = true)
    {
        using var paint = new SKPaint { IsAntialias = true };
        var dim = _shade / 255f * 0.75f;
        foreach (var wall in Enum.GetValues<Wall>())
        {
            if (_cam.IsBack(wall)) continue; // only faces that look at us
            var q = wall switch
            {
                Wall.Top => _cam.Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1)),
                Wall.Bottom => _cam.Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1)),
                Wall.Left => _cam.Quad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1)),
                _ => _cam.Quad(new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1)),
            };
            using (q)
            {
                paint.Color = Palette.Mix(Palette.Dim(color, wall is Wall.Top or Wall.Bottom ? 0.86f : 0.74f), Palette.Shade, dim);
                canvas.DrawPath(q, paint);
            }
        }
        using var top = _cam.Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1));
        paint.Color = color;
        canvas.DrawPath(top, paint);
        if (lightTop) Shade(canvas, top, z1, self);
        else { paint.Color = Palette.Shade.WithAlpha(_shade); canvas.DrawPath(top, paint); }
    }

    /// <summary>The side of the thing that stands closest to a wall: headboards and sofa backs go there.</summary>
    private Wall BackSide(Thing t, bool longSideOnly)
    {
        var gaps = new List<(double Gap, Wall Wall)>();
        if (!longSideOnly || t.W >= t.D) { gaps.Add((_room.Depth - t.MaxY, Wall.Top)); gaps.Add((t.MinY, Wall.Bottom)); }
        if (!longSideOnly || t.D > t.W) { gaps.Add((_room.Width - t.MaxX, Wall.Right)); gaps.Add((t.MinX, Wall.Left)); }
        return gaps.Min().Wall;
    }

    private void Bed(SKCanvas canvas, Thing t)
    {
        var alongY = t.D >= t.W;
        var head = alongY ? (_room.Depth - t.MaxY <= t.MinY ? Wall.Top : Wall.Bottom) : (_room.Width - t.MaxX <= t.MinX ? Wall.Right : Wall.Left);
        Block(canvas, t.MinX, t.MinY, 0.06, t.MaxX, t.MaxY, 0.28, new(0xA8, 0x74, 0x4F), t, false);
        Block(canvas, t.MinX + 0.02, t.MinY + 0.02, 0.28, t.MaxX - 0.02, t.MaxY - 0.02, t.H, new(0xFB, 0xF6, 0xEE), t);
        // Blanket over the foot two thirds.
        var (x0, y0, x1, y1) = head switch
        {
            Wall.Top => (t.MinX, t.MinY, t.MaxX, t.MaxY - t.D * 0.34),
            Wall.Bottom => (t.MinX, t.MinY + t.D * 0.34, t.MaxX, t.MaxY),
            Wall.Right => (t.MinX, t.MinY, t.MaxX - t.W * 0.34, t.MaxY),
            _ => (t.MinX + t.W * 0.34, t.MinY, t.MaxX, t.MaxY),
        };
        Block(canvas, x0, y0, t.H - 0.2, x1, y1, t.H + 0.015, new(0x4F, 0x8A, 0x8B), t);
        var cx = t.X;
        var cy = t.Y;
        for (var i = -1; i <= 1; i += 2)
        {
            var across = (alongY ? t.W : t.D) * 0.24 * i;
            var up = (alongY ? t.D : t.W) * 0.36 * (head is Wall.Top or Wall.Right ? 1 : -1);
            var (px, py, hx, hy) = alongY ? (cx + across, cy + up, 0.28, 0.17) : (cx + up, cy + across, 0.17, 0.28);
            Block(canvas, px - hx, py - hy, t.H, px + hx, py + hy, t.H + 0.09, new(0xFF, 0xFD, 0xF8), t);
        }
    }

    private void Sofa(SKCanvas canvas, Thing t)
    {
        var color = new SKColor(0x5B, 0x7F, 0x95);
        var back = BackSide(t, true);
        const double b = 0.2;
        void Back() => Block(canvas, back == Wall.Right ? t.MaxX - b : t.MinX, back == Wall.Top ? t.MaxY - b : t.MinY, 0.05,
            back == Wall.Left ? t.MinX + b : t.MaxX, back == Wall.Bottom ? t.MinY + b : t.MaxY, 0.85, color, t);
        void Seat() => Block(canvas, t.MinX, t.MinY, 0.08, t.MaxX, t.MaxY, t.H, Palette.Mix(color, SKColors.White, 0.12f), t);
        void Arm(bool first)
        {
            if (back is Wall.Top or Wall.Bottom)
                Block(canvas, first ? t.MinX : t.MaxX - 0.16, t.MinY, 0.05, first ? t.MinX + 0.16 : t.MaxX, t.MaxY, 0.62, color, t);
            else
                Block(canvas, t.MinX, first ? t.MinY : t.MaxY - 0.16, 0.05, t.MaxX, first ? t.MinY + 0.16 : t.MaxY, 0.62, color, t);
        }
        var firstArmFar = back is Wall.Top or Wall.Bottom ? _cam.Away(t.MinX, t.Y) > _cam.Away(t.MaxX, t.Y) : _cam.Away(t.X, t.MinY) > _cam.Away(t.X, t.MaxY);
        if (_cam.IsBack(back)) { Seat(); Back(); Arm(firstArmFar); Arm(!firstArmFar); }
        else { Seat(); Arm(firstArmFar); Arm(!firstArmFar); Back(); }
    }

    private void Desk(SKCanvas canvas, Thing t)
    {
        var wood = new SKColor(0xC4, 0x8E, 0x5C);
        const double leg = 0.06;
        foreach (var (x, y) in new[] { (t.MinX, t.MinY), (t.MaxX - leg, t.MinY), (t.MinX, t.MaxY - leg), (t.MaxX - leg, t.MaxY - leg) }.OrderByDescending(p => _cam.Away(p.Item1, p.Item2)))
            Block(canvas, x, y, 0, x + leg, y + leg, t.H - 0.05, wood, t, false);
        Block(canvas, t.MinX, t.MinY, t.H - 0.05, t.MaxX, t.MaxY, t.H, wood, t);
        var back = BackSide(t, true);
        var n = Room.Outward(back);
        var (hx, hy) = back is Wall.Top or Wall.Bottom ? (0.2, 0.13) : (0.13, 0.2);
        Block(canvas, t.X - hx, t.Y - hy, t.H, t.X + hx, t.Y + hy, t.H + 0.015, new(0xD5, 0xD8, 0xDC), t);
        var sx = t.X + n.X * hx;
        var sy = t.Y + n.Y * hy;
        using var screen = back is Wall.Top or Wall.Bottom
            ? _cam.Quad(new(sx - hx, sy, t.H), new(sx + hx, sy, t.H), new(sx + hx, sy + n.Y * 0.08, t.H + 0.27), new(sx - hx, sy + n.Y * 0.08, t.H + 0.27))
            : _cam.Quad(new(sx, sy - hy, t.H), new(sx, sy + hy, t.H), new(sx + n.X * 0.08, sy + hy, t.H + 0.27), new(sx + n.X * 0.08, sy - hy, t.H + 0.27));
        using var paint = new SKPaint { IsAntialias = true, Color = _cam.IsBack(back) ? new SKColor(0x35, 0x4A, 0x63) : new SKColor(0xB9, 0xBE, 0xC6) };
        canvas.DrawPath(screen, paint);
    }

    private void Bookshelf(SKCanvas canvas, Thing t)
    {
        var wood = new SKColor(0x9C, 0x6B, 0x47);
        Block(canvas, t.MinX, t.MinY, 0, t.MaxX, t.MaxY, t.H, wood, t);
        var front = BackSide(t, true) switch { Wall.Top => Wall.Bottom, Wall.Bottom => Wall.Top, Wall.Left => Wall.Right, _ => Wall.Left };
        if (_cam.IsBack(front)) return;
        var random = new Random(5);
        var length = front is Wall.Top or Wall.Bottom ? t.W : t.D;
        Vec3 P(double u, double z) => front switch
        {
            Wall.Bottom => new(t.MinX + u, t.MinY, z),
            Wall.Top => new(t.MinX + u, t.MaxY, z),
            Wall.Left => new(t.MinX, t.MinY + u, z),
            _ => new(t.MaxX, t.MinY + u, z),
        };
        using var paint = new SKPaint { IsAntialias = true };
        SKColor[] spines = [new(0xD9, 0x6C, 0x4F), new(0x4F, 0x8A, 0x8B), new(0xE9, 0xB4, 0x4C), new(0xF1, 0xE4, 0xCF), new(0x6A, 0x5A, 0x8C), new(0x86, 0xA6, 0x6B)];
        const int rows = 4;
        var h = (t.H - 0.1) / rows;
        for (var r = 0; r < rows; r++)
        {
            var z = 0.06 + r * h;
            using (var hole = _cam.Quad(P(0.05, z), P(length - 0.05, z), P(length - 0.05, z + h - 0.05), P(0.05, z + h - 0.05)))
            {
                paint.Color = Palette.Mix(new(0x5B, 0x3B, 0x28), Palette.Shade, _shade / 500f);
                canvas.DrawPath(hole, paint);
            }
            for (var u = 0.07; u < length - 0.12;)
            {
                var w = 0.035 + random.NextDouble() * 0.04;
                if (random.NextDouble() < 0.12) { u += 0.1; continue; }
                using var book = _cam.Quad(P(u, z), P(u + w, z), P(u + w, z + h * (0.6 + random.NextDouble() * 0.22)), P(u, z + h * (0.6 + random.NextDouble() * 0.22)));
                paint.Color = Palette.Mix(spines[random.Next(spines.Length)], Palette.Shade, _shade / 480f);
                canvas.DrawPath(book, paint);
                u += w + 0.006;
            }
        }
    }

    private void Cardboard(SKCanvas canvas, Thing t)
    {
        var card = new SKColor(0xCF, 0xA0, 0x6B);
        Block(canvas, t.MinX, t.MinY, 0, t.MaxX, t.MaxY, t.H, card, t);
        using var paint = new SKPaint { IsAntialias = true, Color = Palette.Mix(new(0x8E, 0x67, 0x40), Palette.Shade, _shade / 520f) };
        const double g = 0.045;
        using var inside = _cam.Quad(new(t.MinX + g, t.MinY + g, t.H), new(t.MaxX - g, t.MinY + g, t.H), new(t.MaxX - g, t.MaxY - g, t.H), new(t.MinX + g, t.MaxY - g, t.H));
        canvas.DrawPath(inside, paint);
        using var bottom = LitOnPlane(t.H, t);
        canvas.Save();
        canvas.ClipPath(inside, antialias: true);
        paint.Color = new SKColor(255, 220, 150, 90);
        canvas.DrawPath(bottom, paint);
        canvas.Restore();
    }

    /// <summary>The near sides of a box, painted again over a cat that sits in it.</summary>
    public void BoxFront(SKCanvas canvas, Thing t)
    {
        canvas.Save();
        using var top = _cam.Quad(new(t.MinX, t.MinY, t.H), new(t.MaxX, t.MinY, t.H), new(t.MaxX, t.MaxY, t.H), new(t.MinX, t.MaxY, t.H));
        canvas.ClipPath(top, SKClipOperation.Difference, true);
        Block(canvas, t.MinX, t.MinY, 0, t.MaxX, t.MaxY, t.H, new(0xCF, 0xA0, 0x6B), t, false);
        canvas.Restore();
    }

    private void Plant(SKCanvas canvas, Thing t)
    {
        var perk = Math.Clamp(_scene.Perk(t), 0, 1);
        var potTop = 0.3;
        var baseAt = _cam.Project(t.X, t.Y, 0);
        var topAt = _cam.Project(t.X, t.Y, potTop);
        var r = (float)(t.W * 0.42 * _cam.Scale);
        var dim = _shade / 255f * 0.6f;
        var lit = _beams.Lit(new(t.X, t.Y, t.H + 0.01), t);
        if (lit) dim *= 0.25f;
        using var paint = new SKPaint { IsAntialias = true };
        using (var pot = Shape(p =>
        {
            p.MoveTo(topAt.X - r, topAt.Y);
            p.LineTo(baseAt.X - r * 0.72f, baseAt.Y);
            p.QuadTo(baseAt.X, baseAt.Y + r * 0.55f, baseAt.X + r * 0.72f, baseAt.Y);
            p.LineTo(topAt.X + r, topAt.Y);
            p.Close();
        }))
        {
            paint.Color = Palette.Mix(new(0xC9, 0x6F, 0x4A), Palette.Shade, dim);
            canvas.DrawPath(pot, paint);
        }
        paint.Color = Palette.Mix(new(0xDD, 0x86, 0x5E), Palette.Shade, dim);
        canvas.DrawOval(topAt, new SKSize(r, r * 0.6f), paint);
        paint.Color = Palette.Mix(new(0x5A, 0x40, 0x30), Palette.Shade, dim);
        canvas.DrawOval(topAt, new SKSize(r * 0.82f, r * 0.46f), paint);

        var healthy = t.Name switch { "Monstera" => new SKColor(0x2F, 0x7D, 0x56), "Fern" => new SKColor(0x5E, 0x9E, 0x4E), _ => new SKColor(0x4F, 0xA3, 0x4A) };
        var green = Palette.Mix(new SKColor(0xB5, 0x9E, 0x4B), healthy, 0.25f + 0.75f * perk);
        var leaves = t.Name switch { "Monstera" => 9, "Fern" => 17, _ => 13 };
        var reach = (float)((t.H - potTop) * _cam.Scale * 0.95) * (0.7f + 0.3f * perk);
        var random = new Random(t.Name.Length * 7 + 1);
        for (var i = 0; i < leaves; i++)
        {
            var k = (i % 2 == 0 ? 1 : -1) * ((leaves - i) / (float)leaves); // outer leaves first
            var angle = k * (t.Name == "Fern" ? 1.45f : 1.15f) * (1.55f - 0.55f * perk);
            var length = reach * (0.75f + (float)random.NextDouble() * 0.35f);
            var width = length * (t.Name switch { "Monstera" => 0.42f, "Fern" => 0.13f, _ => 0.3f });
            var tip = new SKPoint(topAt.X + MathF.Sin(angle) * length, topAt.Y - MathF.Cos(angle) * length + (1 - perk) * length * 0.35f);
            var mid = new SKPoint(topAt.X + MathF.Sin(angle * 0.5f) * length * 0.62f, topAt.Y - MathF.Cos(angle * 0.5f) * length * 0.62f);
            var nx = -(tip.Y - topAt.Y) / length * width / 2;
            var ny = (tip.X - topAt.X) / length * width / 2;
            using var leaf = Shape(p =>
            {
                p.MoveTo(topAt);
                p.QuadTo(mid.X + nx, mid.Y + ny, tip.X, tip.Y);
                p.QuadTo(mid.X - nx, mid.Y - ny, topAt.X, topAt.Y);
            });
            paint.Style = SKPaintStyle.Fill;
            paint.Color = Palette.Mix(Palette.Dim(green, 0.8f + (float)random.NextDouble() * 0.28f), Palette.Shade, dim);
            canvas.DrawPath(leaf, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = Math.Max(0.5f, _px);
            paint.Color = SKColors.White.WithAlpha(50);
            canvas.DrawLine(topAt, tip, paint);
        }
        paint.Style = SKPaintStyle.Fill;
    }

    private static SKPath HullPath(SKPoint[] pts)
    {
        Array.Sort(pts, (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        var hull = new List<SKPoint>();
        for (var pass = 0; pass < 2; pass++)
        {
            var start = hull.Count;
            for (var i = 0; i < pts.Length; i++)
            {
                var p = pass == 0 ? pts[i] : pts[^(i + 1)];
                while (hull.Count >= start + 2 && (hull[^1].X - hull[^2].X) * (p.Y - hull[^2].Y) - (hull[^1].Y - hull[^2].Y) * (p.X - hull[^2].X) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return Shape(p => { if (hull.Count > 2) p.AddPoly(hull.ToArray(), true); });
    }
}
