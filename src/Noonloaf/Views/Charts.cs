using Microsoft.UI.Xaml.Input;
using Noonloaf.Core;
using Noonloaf.Drawing;
using Noonloaf.ViewModels;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace Noonloaf.Views;

/// <summary>Base for the drawn charts: redraws when the room or the time changes.</summary>
public abstract partial class Chart : SKCanvasElement
{
    protected static readonly SKColor Paper = new(0xFF, 0xFB, 0xF4);
    protected static readonly SKColor Gold = new(0xF5, 0xA6, 0x23);
    protected static readonly SKColor Pale = new(0xDC, 0xE8, 0xEE);
    protected static readonly SKColor Night = new(0x2E, 0x34, 0x5F);
    protected RoomViewModel? Vm { get; private set; }
    protected YearLight? Year { get; private set; }

    public void Attach(RoomViewModel vm, YearLight year)
    {
        (Vm, Year) = (vm, year);
        vm.SceneChanged += Invalidate;
        year.Updated += Invalidate;
    }

    protected static SKColor SkyBand(double altitude) =>
        altitude < -6 ? Night : altitude < 0 ? Palette.Mix(Night, Pale, (float)((altitude + 6) / 6)) : Pale;

    protected static readonly string[] Months = ["J", "F", "M", "A", "M", "J", "J", "A", "S", "O", "N", "D"];

    protected static void Label(SKCanvas canvas, string text, float x, float y, float size, SKColor color, SKTextAlign align = SKTextAlign.Center)
    {
        using var font = new SKFont(Fonts.Text, size);
        using var paint = new SKPaint { IsAntialias = true, Color = color };
        canvas.DrawText(text, x, y, align, font, paint);
    }
}

/// <summary>The day behind the time slider: night, daylight, and gold wherever the cat has found sun.</summary>
public sealed partial class DayStrip : Chart
{
    public const float Edge = 9; // half a slider thumb, so both line up

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (Vm is null || area.Width < 40) return;
        float w = (float)area.Width - Edge * 2, h = (float)area.Height - 16;
        float X(double minute) => Edge + (float)(minute / 1440) * w;
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Save();
        using (var round = new SKRoundRect(new SKRect(0, 0, (float)area.Width, h), 8)) canvas.ClipRoundRect(round, antialias: true);
        for (var i = 0; i < Vm.DayPath.Count - 1; i++)
        {
            paint.Color = SkyBand(Vm.DayPath[i].AltitudeDeg);
            canvas.DrawRect(new SKRect(i == 0 ? 0 : X(i * 15) - 0.5f, 0, i == Vm.DayPath.Count - 2 ? (float)area.Width : X(i * 15 + 15) + 0.5f, h), paint);
        }
        paint.Color = Gold;
        foreach (var nap in Vm.Naps.Where(n => n.Mood == CatMood.Basking)) canvas.DrawRect(new SKRect(X(nap.Start), 0, X(nap.End) + 0.5f, h), paint);
        paint.Color = Paper.WithAlpha(200);
        paint.StrokeWidth = 1.5f;
        foreach (var nap in Vm.Naps.Where(n => n.Mood == CatMood.Basking).Skip(1)) canvas.DrawLine(X(nap.Start), h * 0.3f, X(nap.Start), h * 0.7f, paint);
        canvas.Restore();
        var every = w < 420 ? 6 : 3;
        for (var hour = 0; hour <= 24; hour += every)
            Label(canvas, hour % 24 == 0 ? "12 AM" : hour == 12 ? "noon" : hour < 12 ? $"{hour} AM" : $"{hour - 12} PM", X(hour * 60), (float)area.Height - 2, 11, Palette.Ink.WithAlpha(190),
                hour == 0 ? SKTextAlign.Left : hour == 24 ? SKTextAlign.Right : SKTextAlign.Center);
    }
}

/// <summary>The year behind the date slider: one bar a week, as tall as the hours of sun the room gets.</summary>
public sealed partial class YearStrip : Chart
{
    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (Vm is null || Year is null || area.Width < 40) return;
        float w = (float)area.Width - DayStrip.Edge * 2, h = (float)area.Height - 16;
        using var paint = new SKPaint { IsAntialias = true, Color = Pale };
        using (var round = new SKRoundRect(new SKRect(0, 0, (float)area.Width, h), 8))
        {
            canvas.Save();
            canvas.ClipRoundRect(round, antialias: true);
            canvas.DrawRect(0, 0, (float)area.Width, h, paint);
            paint.Color = Gold;
            for (var i = 0; i < YearLight.Weeks; i++)
            {
                var tall = Math.Min(1, Year.Hours[i] / 12) * (h - 2);
                var x = DayStrip.Edge + i * w / YearLight.Weeks;
                canvas.DrawRect(new SKRect(x, h - tall, x + w / YearLight.Weeks - 1.2f, h), paint);
            }
            canvas.Restore();
        }
        for (var m = 0; m < 12; m++) Label(canvas, Months[m], DayStrip.Edge + (m + 0.5f) * w / 12, (float)area.Height - 2, 11, Palette.Ink.WithAlpha(190));
    }
}

/// <summary>Every hour of the year on one page. Gold is sun on the floor. Tap to go there.</summary>
public sealed partial class YearChart : Chart
{
    private static readonly SKColor WallLight = new(0xFB, 0xEB, 0xC4);
    private const float Left = 40, Bottom = 20;
    private const int FirstSlot = 9, LastSlot = 69; // 3 AM to 11 PM
    private bool _held;

    /// <summary>As with the room: the panel around the drawing takes the pointer.</summary>
    public void ListenOn(Panel hands)
    {
        hands.PointerPressed += (_, e) => { _held = true; hands.CapturePointer(e.Pointer); Pick(e); e.Handled = true; };
        hands.PointerMoved += (_, e) => { if (_held) Pick(e); };
        hands.PointerReleased += (_, e) => { _held = false; hands.ReleasePointerCapture(e.Pointer); };
        hands.PointerCaptureLost += (_, _) => _held = false;
    }

    private void Pick(PointerRoutedEventArgs e)
    {
        if (Vm is null) return;
        var p = e.GetCurrentPoint(this).Position;
        var day = Math.Clamp((p.X - Left) / (ActualWidth - Left), 0, 1) * (Vm.DaysInYear - 1);
        var slot = LastSlot - Math.Clamp(p.Y / (ActualHeight - Bottom), 0, 1) * (LastSlot - FirstSlot);
        Vm.GoTo(new DateOnly(Vm.Date.Year, 1, 1).AddDays((int)day), slot * 20);
    }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (Vm is null || Year is null || area.Width < 80) return;
        float w = (float)area.Width - Left, h = (float)area.Height - Bottom;
        float X(double week) => Left + (float)(week / YearLight.Weeks) * w;
        float Y(double slot) => (float)((LastSlot - slot) / (LastSlot - FirstSlot)) * h;
        using var paint = new SKPaint();
        canvas.Save();
        using (var round = new SKRoundRect(new SKRect(Left, 0, Left + w, h), 8)) canvas.ClipRoundRect(round, antialias: true);
        for (var i = 0; i < YearLight.Weeks; i++)
            for (var s = FirstSlot; s < LastSlot; s++)
            {
                var lit = Year.Lit[i, s];
                paint.Color = lit > 0.001f ? Palette.Mix(new(0xFB, 0xDD, 0x9A), new(0xEE, 0x86, 0x12), Math.Min(1, lit * 3.2f)) : lit > 0 ? WallLight : SkyBand(Year.Altitude[i, s]);
                canvas.DrawRect(new SKRect(X(i), Y(s + 1), X(i + 1) + 0.6f, Y(s) + 0.6f), paint);
            }
        paint.IsAntialias = true;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 1.5f;
        paint.Color = Palette.Ink;
        var x = Left + (float)((Vm.DayOfYear - 0.5) / Vm.DaysInYear) * w;
        var y = Y(Vm.Minute / 20);
        canvas.DrawLine(x, 0, x, h, paint);
        canvas.DrawLine(Left, y, Left + w, y, paint);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = Paper;
        canvas.DrawCircle(x, y, 7, paint);
        paint.Color = Palette.Marigold;
        canvas.DrawCircle(x, y, 4.6f, paint);
        canvas.Restore();
        foreach (var hour in new[] { 6, 9, 12, 15, 18, 21 })
            Label(canvas, hour == 12 ? "noon" : hour < 12 ? $"{hour} AM" : $"{hour - 12} PM", Left - 6, Y(hour * 3) + 4, 11, Palette.Ink.WithAlpha(190), SKTextAlign.Right);
        for (var m = 0; m < 12; m++) Label(canvas, Months[m], Left + (m + 0.5f) * w / 12, h + 15, 11, Palette.Ink.WithAlpha(190));
    }
}

/// <summary>A small still picture of the same room at the same hour on another date.</summary>
public sealed partial class SeasonView : Chart
{
    private readonly Camera _camera = new();
    public int Month { get; set; } = 6;
    public Func<double> Yaw { get; set; } = () => 0;

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (Vm is null || area.Width < 20) return;
        float w = (float)area.Width, h = (float)area.Height;
        var room = Vm.Room;
        var date = new DateOnly(Vm.Date.Year, Month, 21);
        var sun = room.SunAt(LocalTime.At(date, Math.Min(1439, Vm.Minute), room.Place.Zone));
        _camera.Frame(room, Yaw(), w, h, 1.12f);
        var painter = new RoomPainter(_camera, new Scene(room, sun, []) { ShowSky = false, Perk = Vm.Perk });
        canvas.Save();
        using (var round = new SKRoundRect(new SKRect(0, 0, w, h), 10)) canvas.ClipRoundRect(round, antialias: true);
        painter.Background(canvas, w, h);
        painter.Shell(canvas);
        painter.LightShafts(canvas);
        foreach (var t in painter.FarToNear()) painter.Furniture(canvas, t);
        painter.NearWalls(canvas);
        canvas.Restore();
    }
}
