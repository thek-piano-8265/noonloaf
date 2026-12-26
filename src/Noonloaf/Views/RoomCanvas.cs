using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Noonloaf.Core;
using Noonloaf.Drawing;
using Noonloaf.ViewModels;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;
using Windows.System;

namespace Noonloaf.Views;

/// <summary>
/// The room you can touch. Drag the sun to change the hour, drag furniture and windows to change the light,
/// drag empty space to walk around, tap the cat to pet it.
/// </summary>
public sealed partial class RoomCanvas : SKCanvasElement
{
    private enum Grab { None, Sun, Thing, Window, Turn }

    private readonly Camera _camera = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private RoomViewModel? _vm;
    private Panel? _hands;
    private SKPicture? _behind, _front;
    private (int Split, Size Size, double Yaw, float Zoom) _drawnFor;
    private bool _stale = true;
    private double _yaw = double.NaN, _lastTick;
    private float _zoom = 1;
    private Vec3 _cat, _walkFrom, _walkTo;
    private double _walk = 1, _petted = -10;
    private bool _catLeft = true, _catPlaced;
    private Grab _grab;
    private Point _down, _last;
    private double _grabX, _grabY;
    private bool _moved;

    public RoomCanvas()
    {
        IsTabStop = true;
        KeyDown += OnKey;
        SizeChanged += (_, _) => Redraw();
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    /// <summary>
    /// A drawing has no background, so hit testing looks straight through it.
    /// The panel around the room takes the pointer on its behalf.
    /// </summary>
    public void ListenOn(Panel hands)
    {
        _hands = hands;
        hands.ManipulationMode = ManipulationModes.None;
        hands.PointerPressed += OnPressed;
        hands.PointerMoved += OnMoved;
        hands.PointerReleased += OnReleased;
        hands.PointerCanceled += OnReleased;
        hands.PointerCaptureLost += OnReleased;
        hands.PointerWheelChanged += OnWheel;
    }

    /// <summary>Space taken by overlays, so the room is framed in what is left.</summary>
    public Thickness Inset { get; set; } = new(0, 84, 0, 0);

    /// <summary>Which way the camera faces, so the small season pictures can face the same way.</summary>
    public double Yaw => double.IsNaN(_yaw) ? 0 : _yaw;

    public RoomViewModel? ViewModel
    {
        get => _vm;
        set
        {
            if (_vm is not null) _vm.SceneChanged -= Redraw;
            _vm = value;
            if (_vm is not null) _vm.SceneChanged += Redraw;
            LookAtLight();
        }
    }

    /// <summary>Turn the camera so the main window is on a far wall and a little to one side.</summary>
    public void LookAtLight()
    {
        if (_vm is null) return;
        var main = _vm.Room.Windows.GroupBy(w => w.Wall).OrderByDescending(g => g.Sum(w => w.Width * w.Height)).FirstOrDefault()?.Key ?? Wall.Top;
        var n = Room.Outward(main);
        // Prefer the side that also shows a second window wall.
        var others = _vm.Room.Windows.Where(w => w.Wall != main).Select(w => Room.Outward(w.Wall)).ToArray();
        var straight = Math.Atan2(n.X, n.Y);
        // ...and that puts tall furniture against a far wall, where it hides nothing.
        var tall = _vm.Room.Things.Where(t => t.H > 1).Select(t => new Vec3(t.X / _vm.Room.Width - 0.5, t.Y / _vm.Room.Depth - 0.5, 0)).ToArray();
        double Seen(double yaw) => others.Concat(tall).Sum(o => o.X * Math.Sin(yaw) + o.Y * Math.Cos(yaw));
        _yaw = Seen(straight + 0.55) >= Seen(straight - 0.55) ? straight + 0.55 : straight - 0.55;
        _catPlaced = false;
        Redraw();
    }

    private void Redraw() { _stale = true; Invalidate(); }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private void Tick()
    {
        if (_vm is null || ActualWidth < 1) return;
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Min(0.1, now - _lastTick);
        _lastTick = now;
        if (_vm.IsPlaying && _grab == Grab.None) _vm.Nudge(dt * 45);
        _vm.Settle();
        MoveCat(dt);
        Invalidate();
    }

    private void MoveCat(double dt)
    {
        var nap = _vm!.Nap;
        var goal = new Vec3(nap.X, nap.Y, nap.Where == "in the box" ? 0.1 : nap.Z);
        if (!_catPlaced) { _cat = _walkFrom = _walkTo = goal; _walk = 1; _catPlaced = true; return; }
        if (Distance(goal, _walkTo) > 0.01) { _walkFrom = _cat; _walkTo = goal; _walk = 0; }
        if (_walk >= 1) return;
        var length = Math.Max(0.15, Distance(_walkFrom, _walkTo));
        _walk = Math.Min(1, _walk + dt * Math.Max(1.1, 2.6 / length));
        var k = _walk * _walk * (3 - 2 * _walk);
        var hop = Math.Abs(_walkTo.Z - _walkFrom.Z) > 0.05 ? Math.Sin(k * Math.PI) * 0.25 : 0;
        _cat = _walkFrom + (_walkTo - _walkFrom) * k + new Vec3(0, 0, hop);
        _catLeft = _camera.Project(_walkTo).X <= _camera.Project(_walkFrom).X;
    }

    private static double Distance(Vec3 a, Vec3 b) => Math.Sqrt(Vec3.Dot(a - b, a - b));

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (_vm is null || area.Width < 10 || area.Height < 10) return;
        if (double.IsNaN(_yaw)) LookAtLight();
        var w = (float)area.Width;
        var h = (float)area.Height;
        Frame(w, h);
        var room = _vm.Room;
        var scene = new Scene(room, _vm.Sun, _vm.DayPath) { Selected = _vm.Selected, SelectedWindow = _vm.SelectedWindow, Perk = _vm.Perk };
        var painter = new RoomPainter(_camera, scene);
        var order = painter.FarToNear().ToList();
        var split = Split(order);

        var key = (split, area, _yaw, _zoom);
        if (_stale || _drawnFor != key || _behind is null || _front is null)
        {
            _behind?.Dispose();
            _front?.Dispose();
            _behind = Record(w, h, c =>
            {
                painter.Background(c, w, h);
                painter.SkyRing(c, true);
                painter.Shell(c);
                foreach (var t in order.Take(split)) painter.Furniture(c, t);
            });
            _front = Record(w, h, c =>
            {
                painter.LightShafts(c);
                foreach (var t in order.Skip(split)) painter.Furniture(c, t);
                painter.NearWalls(c);
                painter.SkyRing(c, false);
            });
            _drawnFor = key;
            _stale = false;
        }

        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, w, h));
        canvas.DrawPicture(_behind);
        DrawCat(canvas, painter);
        canvas.DrawPicture(_front);
        canvas.Restore();
    }

    private void Frame(float w, float h)
    {
        _camera.Frame(_vm!.Room, _yaw, w - (float)(Inset.Left + Inset.Right), h - (float)(Inset.Top + Inset.Bottom), _zoom);
        _camera.Shift((float)Inset.Left, (float)Inset.Top);
    }

    /// <summary>How many things (counted from the back) are painted before the cat.</summary>
    private int Split(List<Thing> order)
    {
        var away = _camera.Away(_cat.X, _cat.Y);
        var split = order.Count(t => _camera.Away(t.X, t.Y) > away);
        for (var i = 0; i < order.Count; i++)
            if (_cat.Z > 0.05 && order[i].Covers(_cat.X, _cat.Y)) split = Math.Max(split, i + 1);
        return split;
    }

    private void DrawCat(SKCanvas canvas, RoomPainter painter)
    {
        var nap = _vm!.Nap;
        var at = _camera.Project(_cat);
        var size = _camera.Scale * 0.0066f;
        var time = (float)_clock.Elapsed.TotalSeconds;
        var walking = _walk < 1;
        var pose = walking ? CatPose.Walking : nap.Mood == CatMood.Waiting ? CatPose.Loaf : CatPose.Curled;
        var lit = nap.Mood == CatMood.Basking && !walking;
        var shade = lit ? 0 : _vm.Sun.IsUp ? 0.35f : 0.75f;
        var love = (float)Math.Clamp(1 - (_clock.Elapsed.TotalSeconds - _petted) / 1.8, 0, 1);
        CatPainter.Draw(canvas, at, size, pose, shade, time, _catLeft, love);
        if (!walking && nap.Where == "in the box" && _vm.Room.Things.FirstOrDefault(t => t.Kind == ThingKind.Box && t.Covers(_cat.X, _cat.Y)) is { } box) painter.BoxFront(canvas, box);
        if (pose == CatPose.Curled) CatPainter.Zzz(canvas, new(at.X + (_catLeft ? -34 : 20) * size, at.Y - 58 * size), size * 1.15f, time, _vm.Sun.AltitudeDeg < -3 ? SKColors.White : Palette.Ink);
    }

    private static SKPicture Record(float w, float h, Action<SKCanvas> draw)
    {
        using var recorder = new SKPictureRecorder();
        draw(recorder.BeginRecording(new SKRect(0, 0, w, h)));
        return recorder.EndRecording();
    }

    // ---- Hands ----

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_vm is null) return;
        Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(this).Position;
        var p = new SKPoint((float)point.X, (float)point.Y);
        _down = _last = point;
        _moved = false;
        Frame((float)ActualWidth, (float)ActualHeight);
        _hands?.CapturePointer(e.Pointer);
        e.Handled = true;

        if (_vm.Sun.AltitudeDeg > -1)
        {
            var sun = _camera.Sky(_vm.Room.ToSun(_vm.Sun), out _);
            if (SKPoint.Distance(sun, p) < 34) { _grab = Grab.Sun; _vm.IsPlaying = false; return; }
        }
        var cat = _camera.Project(_cat);
        var reach = _camera.Scale * 0.33f;
        if (Math.Abs(p.X - cat.X) < reach && p.Y < cat.Y + reach * 0.2f && p.Y > cat.Y - reach * 1.15f)
        {
            _petted = _clock.Elapsed.TotalSeconds;
            _grab = Grab.None;
            return;
        }
        var painter = new RoomPainter(_camera, new Scene(_vm.Room, _vm.Sun, _vm.DayPath));
        var hit = painter.FarToNear().Reverse().FirstOrDefault(t => { using var s = painter.Silhouette(t); return s.Contains(p.X, p.Y); });
        if (hit is null)
        {
            foreach (var w in _vm.Room.Windows.OrderBy(w => _camera.IsBack(w.Wall) ? 0 : 1))
            {
                using var quad = painter.WindowQuad(w);
                if (!quad.Contains(p.X, p.Y)) continue;
                _vm.Select(null, w);
                _grab = Grab.Window;
                _grabX = AlongWall(w.Wall, point) - w.Offset;
                return;
            }
            var floor = _camera.Unproject(p);
            hit = _vm.Room.Things.LastOrDefault(t => t.Kind == ThingKind.Rug && t.Covers(floor.X, floor.Y));
        }
        if (hit is not null)
        {
            _vm.Select(hit, null);
            var at = _camera.Unproject(p, hit.H);
            (_grabX, _grabY) = (at.X - hit.X, at.Y - hit.Y);
            _grab = Grab.Thing;
            return;
        }
        _grab = Grab.Turn;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_vm is null || _grab == Grab.None) return;
        var point = e.GetCurrentPoint(this).Position;
        var step = point.X - _last.X;
        if (!_moved && Math.Abs(point.X - _down.X) + Math.Abs(point.Y - _down.Y) < 5) return;
        if (!_moved && _grab is Grab.Thing or Grab.Window && !_vm.IsDragging) { _vm.Remember(); _vm.IsDragging = true; }
        _moved = true;
        _last = point;
        var p = new SKPoint((float)point.X, (float)point.Y);
        switch (_grab)
        {
            case Grab.Sun: _vm.Minute = NearestMinute(p); break;
            case Grab.Turn: _yaw -= step * 0.009; Redraw(); break;
            case Grab.Thing when _vm.Selected is { } t:
                var at = _camera.Unproject(p, t.H);
                _vm.Replace(t, _vm.Clamped(t, Snap(at.X - _grabX), Snap(at.Y - _grabY)));
                break;
            case Grab.Window when _vm.SelectedWindow is { } w:
                _vm.Replace(w, w with { Offset = Snap(AlongWall(w.Wall, point) - _grabX) });
                break;
        }
        static double Snap(double v) => Math.Round(v / 0.05) * 0.05;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_vm is null) return;
        if (_grab == Grab.Turn && !_moved) _vm.Select(null, null);
        _grab = Grab.None;
        _vm.IsDragging = false;
        _hands?.ReleasePointerCapture(e.Pointer);
    }

    /// <summary>The time today when the sun's dot is closest to the pointer.</summary>
    private double NearestMinute(SKPoint p)
    {
        var best = _vm!.Minute;
        var distance = float.MaxValue;
        for (var i = 1; i < _vm.DayPath.Count; i++)
        {
            var a = _camera.Sky(_vm.Room.ToSun(_vm.DayPath[i - 1]), out _);
            var b = _camera.Sky(_vm.Room.ToSun(_vm.DayPath[i]), out _);
            var d = b - a;
            var k = Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / Math.Max(0.01f, d.X * d.X + d.Y * d.Y), 0, 1);
            var gap = SKPoint.Distance(p, new(a.X + d.X * k, a.Y + d.Y * k));
            // Stay on the branch of the path the hand is already on.
            gap += (float)Math.Abs((i - 1 + k) * 15 - _vm.Minute) * 0.12f;
            if (_vm.DayPath[i].AltitudeDeg < -1 || gap >= distance) continue;
            distance = gap;
            best = (i - 1 + k) * 15;
        }
        return best;
    }

    /// <summary>Metres along a wall under the pointer, measured at mid height.</summary>
    private double AlongWall(Wall wall, Point point)
    {
        var room = _vm!.Room;
        var a = _camera.Project(room.OnWall(wall, 0, 1.4));
        var b = _camera.Project(room.OnWall(wall, room.WallLength(wall), 1.4));
        var d = b - a;
        return ((point.X - a.X) * d.X + (point.Y - a.Y) * d.Y) / Math.Max(1, d.X * d.X + d.Y * d.Y) * room.WallLength(wall);
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        var delta = e.GetCurrentPoint(this).Properties.MouseWheelDelta;
        _zoom = (float)Math.Clamp(_zoom * Math.Pow(1.0012, delta), 0.7, 2.6);
        e.Handled = true;
        Redraw();
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (_vm is null) return;
        switch (e.Key)
        {
            case VirtualKey.Left: _vm.Nudge(-10); break;
            case VirtualKey.Right: _vm.Nudge(10); break;
            case VirtualKey.Up: _vm.GoTo(_vm.Date.AddDays(7), _vm.Minute); break;
            case VirtualKey.Down: _vm.GoTo(_vm.Date.AddDays(-7), _vm.Minute); break;
            case VirtualKey.Space: _vm.IsPlaying = !_vm.IsPlaying; break;
            case VirtualKey.Delete: _vm.RemoveCommand.Execute(null); break;
            case VirtualKey.Escape: _vm.Select(null, null); break;
            default: return;
        }
        e.Handled = true;
    }
}
