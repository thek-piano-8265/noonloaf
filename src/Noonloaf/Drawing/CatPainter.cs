using SkiaSharp;
using static Noonloaf.Drawing.Outline;

namespace Noonloaf.Drawing;

public enum CatPose { Curled, Loaf, Walking }

/// <summary>A ginger cat made of a dozen curves. Local units: the curled cat is about 100 wide, with its feet at y = 0.</summary>
public static class CatPainter
{
    private static readonly SKColor Coat = new(0xEE, 0x9A, 0x4D);
    private static readonly SKColor Stripe = new(0xC8, 0x6C, 0x2A);
    private static readonly SKColor Cream = new(0xFF, 0xEB, 0xD0);
    private static readonly SKColor Line = new(0x5A, 0x31, 0x1C);
    private static readonly SKColor Pink = new(0xE9, 0x8B, 0x86);

    /// <param name="shade">0 in full sun, 1 in the dark.</param>
    /// <param name="time">Seconds, for breathing and steps.</param>
    public static void Draw(SKCanvas canvas, SKPoint feet, float scale, CatPose pose, float shade, float time, bool facingLeft, float happiness)
    {
        canvas.Save();
        canvas.Translate(feet);
        canvas.Scale(facingLeft ? scale : -scale, scale);
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        SKColor C(SKColor c) => Palette.Mix(c, Palette.Shade, shade * 0.5f);

        paint.Color = Palette.Shade.WithAlpha(90);
        using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3))
        {
            paint.MaskFilter = blur;
            canvas.DrawOval(0, -4, pose == CatPose.Loaf ? 38 : 50, 13, paint);
            paint.MaskFilter = null;
        }

        switch (pose)
        {
            case CatPose.Curled: Curled(canvas, paint, C, time); break;
            case CatPose.Loaf: Loaf(canvas, paint, C, time); break;
            default: Walking(canvas, paint, C, time); break;
        }
        canvas.Restore();

        if (happiness > 0.02f)
        {
            // Hearts when petted. Drawn unmirrored.
            for (var i = 0; i < 3; i++)
            {
                var k = (happiness * 1.3f + i * 0.33f) % 1f;
                var p = new SKPoint(feet.X + (i - 1) * 17 * scale + MathF.Sin(k * 6 + i) * 4 * scale, feet.Y - (58 + (1 - k) * 46) * scale);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = new SKColor(0xE2, 0x4B, 0x4B, (byte)(230 * Math.Min(1, k * 2)));
                Heart(canvas, paint, p, 7 * scale);
            }
        }
    }

    public static void Zzz(SKCanvas canvas, SKPoint at, float scale, float time, SKColor color)
    {
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 3; i++)
        {
            var k = (time * 0.28f + i / 3f) % 1f;
            using var font = new SKFont(Fonts.Bold, (11 + 13 * k) * scale);
            paint.Color = color.WithAlpha((byte)(220 * MathF.Sin(k * MathF.PI)));
            canvas.DrawText("z", at.X + (26 * k + MathF.Sin(k * 5) * 5) * scale, at.Y - 62 * k * scale, SKTextAlign.Left, font, paint);
        }
    }

    private static void Curled(SKCanvas canvas, SKPaint paint, Func<SKColor, SKColor> c, float time)
    {
        var breath = 1 + 0.025f * MathF.Sin(time * 2.1f);
        // Body: a big round bun.
        canvas.Save();
        canvas.Scale(1, breath);
        using (var body = Shape(p =>
        {
            p.MoveTo(-46, -14);
            p.CubicTo(-52, -44, -16, -58, 12, -55);
            p.CubicTo(44, -52, 58, -28, 48, -11);
            p.CubicTo(40, 2, -36, 3, -46, -14);
            p.Close();
        }))
        {
            Fill(paint, c(Coat));
            canvas.DrawPath(body, paint);
            canvas.Save();
            canvas.ClipPath(body, antialias: true);
            Stroke(paint, c(Stripe), 5.5f);
            for (var i = 0; i < 5; i++)
            {
                var x = -8 + i * 13;
                using var s = Shape(p =>
                {
                    p.MoveTo(x, -62);
                    p.QuadTo(x + 7, -48, x + 3 - i, -37 + i * 1.5f);
                });
                canvas.DrawPath(s, paint);
            }
            Fill(paint, SKColors.White.WithAlpha(26));
            canvas.DrawOval(4, -52, 34, 12, paint);
            canvas.Restore();
            Stroke(paint, c(Line), 2);
            canvas.DrawPath(body, paint);
        }
        // Haunch line.
        using (var haunch = Shape(p =>
        {
            p.MoveTo(18, -33);
            p.CubicTo(36, -36, 46, -20, 34, -9);
        }))
        {
            canvas.DrawPath(haunch, paint);
        }
        canvas.Restore();

        // Tail wraps round the front, over the paws.
        using (var tail = Shape(p =>
        {
            p.MoveTo(45, -14);
            p.CubicTo(44, 6, 8, 7, -20, 1);
        }))
        {
            Stroke(paint, c(Line), 16);
            canvas.DrawPath(tail, paint);
            Stroke(paint, c(Coat), 12.4f);
            canvas.DrawPath(tail, paint);
            Stroke(paint, c(Stripe), 12.4f);
            paint.StrokeCap = SKStrokeCap.Butt;
            foreach (var (x, y, dx) in new[] { (30f, -1.2f, 3.6f), (14f, 2.6f, 3.6f), (-2f, 3.2f, 3.6f) }) canvas.DrawLine(x, y, x + dx, y - 0.4f, paint);
            paint.StrokeCap = SKStrokeCap.Round;
            using var tip = Shape(p =>
            {
                p.MoveTo(-12, 2.2f);
                p.LineTo(-20, 1);
            });
            Stroke(paint, c(Cream), 12.4f);
            canvas.DrawPath(tip, paint);
        }

        Head(canvas, paint, c, -30, -21, 1, tilt: -14, asleep: true, grumpy: false);
    }

    private static void Loaf(SKCanvas canvas, SKPaint paint, Func<SKColor, SKColor> c, float time)
    {
        var breath = 0.8f * MathF.Sin(time * 1.7f);
        var flick = MathF.Sin(time * 2.6f) * 7;
        using (var tail = Shape(p =>
        {
            p.MoveTo(26, -8);
            p.CubicTo(46, -6, 54, -18 - flick, 47, -30 - flick);
        }))
        {
            Stroke(paint, c(Line), 13);
            canvas.DrawPath(tail, paint);
            Stroke(paint, c(Coat), 9.4f);
            canvas.DrawPath(tail, paint);
        }
        using (var body = Shape(p =>
        {
            p.MoveTo(-32, -8);
            p.CubicTo(-37, -34 - breath, -24, -46 - breath, 0, -46 - breath);
            p.CubicTo(24, -46 - breath, 37, -34 - breath, 32, -8);
            p.CubicTo(30, 2, -30, 2, -32, -8);
            p.Close();
        }))
        {
            Fill(paint, c(Coat));
            canvas.DrawPath(body, paint);
            canvas.Save();
            canvas.ClipPath(body, antialias: true);
            Fill(paint, c(Cream));
            canvas.DrawOval(0, -6, 17, 20, paint);
            Stroke(paint, c(Stripe), 5);
            foreach (var side in new[] { -1, 1 })
                for (var i = 0; i < 3; i++) canvas.DrawLine(side * 37, -32 + i * 10, side * (25 + i), -29 + i * 10, paint);
            canvas.Restore();
            Stroke(paint, c(Line), 2);
            canvas.DrawPath(body, paint);
        }
        Fill(paint, c(Cream));
        canvas.DrawOval(-9, -2.5f, 8.5f, 5, paint);
        canvas.DrawOval(9, -2.5f, 8.5f, 5, paint);
        Stroke(paint, c(Line), 1.6f);
        canvas.DrawOval(-9, -2.5f, 8.5f, 5, paint);
        canvas.DrawOval(9, -2.5f, 8.5f, 5, paint);
        Head(canvas, paint, c, 0, -50 - breath, 1.08f, tilt: 0, asleep: false, grumpy: true);
    }

    private static void Walking(SKCanvas canvas, SKPaint paint, Func<SKColor, SKColor> c, float time)
    {
        var phase = time * 9;
        var bob = MathF.Abs(MathF.Sin(phase)) * 2;
        void Leg(float x, float offset, SKColor color)
        {
            var swing = MathF.Sin(phase + offset) * 9;
            Stroke(paint, c(Line), 11.5f);
            canvas.DrawLine(x, -22, x + swing, -3, paint);
            Stroke(paint, c(color), 8);
            canvas.DrawLine(x, -22, x + swing, -3, paint);
            Stroke(paint, c(Cream), 8);
            canvas.DrawLine(x + swing * 0.9f, -5, x + swing, -3, paint);
        }
        Leg(-18, 0.6f, Stripe);
        Leg(26, 3.6f, Stripe);
        using (var tail = Shape(p =>
        {
        }))
        {
            var sway = MathF.Sin(time * 4) * 6;
            Stroke(paint, c(Line), 11);
            canvas.DrawPath(tail, paint);
            Stroke(paint, c(Coat), 7.6f);
            canvas.DrawPath(tail, paint);
        }
        using (var body = Shape(p =>
        {
            p.MoveTo(-32, -34 - bob);
            p.CubicTo(-30, -50 - bob, 30, -52 - bob, 38, -36 - bob);
            p.CubicTo(44, -18 - bob, 26, -15 - bob, 4, -17 - bob);
            p.CubicTo(-22, -14 - bob, -36, -18 - bob, -32, -34 - bob);
            p.Close();
        }))
        {
            Fill(paint, c(Coat));
            canvas.DrawPath(body, paint);
            canvas.Save();
            canvas.ClipPath(body, antialias: true);
            Stroke(paint, c(Stripe), 5);
            for (var i = 0; i < 5; i++) canvas.DrawLine(-14 + i * 11, -54 - bob, -12 + i * 11, -34 - bob, paint);
            canvas.Restore();
            Stroke(paint, c(Line), 2);
            canvas.DrawPath(body, paint);
        }
        Leg(-24, 3.2f, Coat);
        Leg(20, 0, Coat);
        Head(canvas, paint, c, -38, -47 - bob, 0.95f, tilt: -4, asleep: false, grumpy: false);
    }

    private static void Head(SKCanvas canvas, SKPaint paint, Func<SKColor, SKColor> c, float x, float y, float size, float tilt, bool asleep, bool grumpy)
    {
        canvas.Save();
        canvas.Translate(x, y);
        canvas.RotateDegrees(tilt);
        canvas.Scale(size);
        foreach (var side in new[] { -1, 1 })
        {
            using var ear = Shape(p =>
            {
                p.MoveTo(side * 21, -5);
                p.LineTo(side * 18.5f, -27);
                p.LineTo(side * 4, -16);
                p.Close();
            });
            Fill(paint, c(Coat));
            canvas.DrawPath(ear, paint);
            Stroke(paint, c(Line), 2);
            canvas.DrawPath(ear, paint);
            using var inner = Shape(p =>
            {
                p.MoveTo(side * 17, -10);
                p.LineTo(side * 16.4f, -21);
                p.LineTo(side * 9, -15);
                p.Close();
            });
            Fill(paint, c(Pink));
            canvas.DrawPath(inner, paint);
        }
        var skull = new SKRect(-23.5f, -18.5f, 23.5f, 18);
        Fill(paint, c(Coat));
        canvas.DrawOval(skull, paint);
        canvas.Save();
        using (var clip = Shape(p =>
        {
            p.AddOval(skull);
        }))
        {
            canvas.ClipPath(clip, antialias: true);
        }
        Fill(paint, c(Cream));
        canvas.DrawOval(0, 11.5f, 13, 9.5f, paint);
        Stroke(paint, c(Stripe), 3.4f);
        canvas.DrawLine(0, -19, 0, -10, paint);
        canvas.DrawLine(-6.5f, -18, -5.4f, -11, paint);
        canvas.DrawLine(6.5f, -18, 5.4f, -11, paint);
        canvas.DrawLine(-25, 3, -17, 4, paint);
        canvas.DrawLine(25, 3, 17, 4, paint);
        canvas.Restore();
        Stroke(paint, c(Line), 2);
        canvas.DrawOval(skull, paint);

        foreach (var side in new[] { -1, 1 })
        {
            if (asleep)
            {
                using var lid = Shape(p =>
                {
                    p.MoveTo(side * 14, 0);
                    p.QuadTo(side * 9.5f, 4.6f, side * 5, 0.6f);
                });
                Stroke(paint, c(Line), 2.3f);
                canvas.DrawPath(lid, paint);
            }
            else
            {
                Fill(paint, c(new SKColor(0xD9, 0xE0, 0x6A)));
                canvas.DrawOval(side * 9.5f, 0, 5.4f, 5.4f, paint);
                Fill(paint, c(Line));
                canvas.DrawOval(side * 9.5f, 0.3f, 2.1f, 4.6f, paint);
                if (grumpy)
                {
                    // Flat upper lids: the sun is gone and somebody is to blame.
                    Fill(paint, c(Coat));
                    canvas.DrawRect(side * 9.5f - 6.4f, -7, 12.8f, 5.2f, paint);
                    Stroke(paint, c(Line), 2.2f);
                    canvas.DrawLine(side * 4.5f, -1.2f, side * 15, -2.6f, paint);
                }
            }
            Stroke(paint, c(Line).WithAlpha(150), 1);
            canvas.DrawLine(side * 13, 9, side * 27, 6.5f, paint);
            canvas.DrawLine(side * 13, 11.5f, side * 27, 12.5f, paint);
        }
        using (var nose = Shape(p =>
        {
            p.MoveTo(-3, 5.4f);
            p.LineTo(3, 5.4f);
            p.LineTo(0, 8.8f);
            p.Close();
        }))
        {
            Fill(paint, c(Pink));
            canvas.DrawPath(nose, paint);
        }
        using (var mouth = Shape(p =>
        {
            p.MoveTo(-5, grumpy ? 13.4f : 10.4f);
            p.QuadTo(-2.4f, grumpy ? 10.4f : 13.4f, 0, 9.2f);
            p.QuadTo(2.4f, grumpy ? 10.4f : 13.4f, 5, grumpy ? 13.4f : 10.4f);
        }))
        {
            Stroke(paint, c(Line), 1.6f);
            canvas.DrawPath(mouth, paint);
        }
        canvas.Restore();
    }

    private static void Heart(SKCanvas canvas, SKPaint paint, SKPoint at, float r)
    {
        using var heart = Shape(p =>
        {
            p.MoveTo(at.X, at.Y + r);
            p.CubicTo(at.X - r * 1.7f, at.Y - r * 0.1f, at.X - r * 0.8f, at.Y - r * 1.3f, at.X, at.Y - r * 0.35f);
            p.CubicTo(at.X + r * 0.8f, at.Y - r * 1.3f, at.X + r * 1.7f, at.Y - r * 0.1f, at.X, at.Y + r);
        });
        canvas.DrawPath(heart, paint);
    }

    private static void Fill(SKPaint paint, SKColor color) { paint.Style = SKPaintStyle.Fill; paint.Color = color; }
    private static void Stroke(SKPaint paint, SKColor color, float width) { paint.Style = SKPaintStyle.Stroke; paint.Color = color; paint.StrokeWidth = width; }
}
