using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Noonloaf.Core;

namespace Noonloaf.ViewModels;

/// <summary>One line of the nap timetable.</summary>
public sealed record NapRow(int Start, int End, string Time, string What, string Length, bool InSun)
{
    public double DotOpacity => InSun ? 1 : 0;
    public double RingOpacity => InSun ? 0 : 1;
}

/// <summary>One line of the "who gets sun" list.</summary>
public sealed record SunRow(Thing Thing, string Name, string Verdict, string Detail, bool CanImprove, double Fill)
{
    public Visibility Improve => CanImprove ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Bar => Thing.Kind == ThingKind.Plant ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// The room, the moment, and everything worked out from them. The room is an immutable record, so undo is a stack of old rooms.
/// </summary>
public sealed partial class RoomViewModel : ObservableObject
{
    private static readonly CultureInfo Words = CultureInfo.InvariantCulture;
    private readonly Stack<Room> _undo = new();
    private readonly Dictionary<Thing, float> _perk = new(ReferenceEqualityComparer.Instance);
    private (Thing Thing, BetterSpot Spot)? _spot;
    private bool _planDirty = true, _roomDirty = true;

    public RoomViewModel(Room? shared, Room? saved)
    {
        _room = shared ?? saved ?? Catalog.Studio();
        _date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, _room.Place.Zone).DateTime);
        Naps = CatBrain.PlanDay(_room, _date);
        // Open on the best nap of the day rather than on a dark room.
        var best = Naps.Where(n => n.Mood == CatMood.Basking).OrderByDescending(n => n.Minutes).FirstOrDefault();
        _minute = best is null ? 12 * 60 : (best.Start + best.End) / 2;
        Refresh(true);
    }

    /// <summary>Anything the pictures depend on has changed.</summary>
    public event Action? SceneChanged;
    /// <summary>The room itself has changed (not just the time).</summary>
    public event Action? RoomChanged;

    private Room _room;
    private DateOnly _date;
    private double _minute;

    public Room Room => _room;
    public DateOnly Date => _date;
    public IReadOnlyList<Nap> Naps { get; private set; }
    public IReadOnlyList<SunPosition> DayPath { get; private set; } = [];
    public SunPosition Sun { get; private set; }
    public Nap Nap => CatBrain.At(Naps, _minute);
    public Thing? Selected { get; private set; }
    public RoomWindow? SelectedWindow { get; private set; }
    public bool IsDragging { get; set; }

    public ObservableCollection<NapRow> Rows { get; } = [];
    public ObservableCollection<SunRow> SunRows { get; } = [];

    // ---- Time ----

    public double Minute
    {
        get => _minute;
        set
        {
            var last = LocalTime.MinutesInDay(_date, _room.Place.Zone) - 1;
            value = Math.Clamp(value, 0, last);
            if (Math.Abs(value - _minute) < 0.01) return;
            _minute = value;
            Refresh(false);
        }
    }

    public double DayOfYear
    {
        get => _date.DayOfYear;
        set
        {
            var day = (int)Math.Clamp(Math.Round(value), 1, DateTime.IsLeapYear(_date.Year) ? 366 : 365);
            if (day != _date.DayOfYear) GoTo(new DateOnly(_date.Year, 1, 1).AddDays(day - 1), _minute);
        }
    }

    public double DaysInYear => DateTime.IsLeapYear(_date.Year) ? 366 : 365;

    public void GoTo(DateOnly date, double minute)
    {
        _date = date;
        _minute = Math.Clamp(minute, 0, 1439);
        _planDirty = true;
        Refresh(false);
        OnPropertyChanged(nameof(DayOfYear));
        OnPropertyChanged(nameof(DaysInYear));
    }

    public void Nudge(double minutes)
    {
        var m = _minute + minutes;
        if (m < 0) GoTo(_date.AddDays(-1), m + 1440);
        else if (m >= 1440) GoTo(_date.AddDays(1), m - 1440);
        else Minute = m;
    }

    [RelayCommand]
    private void Now()
    {
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, _room.Place.Zone);
        GoTo(DateOnly.FromDateTime(now.DateTime), now.TimeOfDay.TotalMinutes);
    }

    [RelayCommand] private void June() => GoTo(new(_date.Year, 6, 21), _minute);
    [RelayCommand] private void December() => GoTo(new(_date.Year, 12, 21), _minute);

    [ObservableProperty] public partial bool IsPlaying { get; set; }
    public string PlayGlyph => IsPlaying ? "\uE769" : "\uE768";
    public string PlayName => IsPlaying ? "Pause the day" : "Play the day";
    partial void OnIsPlayingChanged(bool value) { OnPropertyChanged(nameof(PlayGlyph)); OnPropertyChanged(nameof(PlayName)); }
    [RelayCommand] private void Play() => IsPlaying = !IsPlaying;

    // ---- Words ----

    public string Clock => At(_minute);
    public string DateText => _date.ToString("ddd, MMM d", Words);
    public string PlaceText => $"{_room.Name}, {_room.Place.Name}";
    public string CatLine { get; private set; } = "";
    public string SunLine { get; private set; } = "";
    public string ForecastTitle => $"{_date.ToString("dddd, MMMM d", Words)}";
    public string ForecastSummary { get; private set; } = "";
    public string SeasonTitle => $"The same room at {At(_minute)}";
    public string JuneText { get; private set; } = "";
    public string DecemberText { get; private set; } = "";

    public static string At(double minute)
    {
        var m = ((int)Math.Round(minute) % 1440 + 1440) % 1440;
        return new TimeOnly(m / 60, m % 60).ToString("h:mm tt", Words);
    }

    private static string Span(int minutes) => minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";

    private static string Hours(double h) => h < 0.05 ? "no sun" : h < 1 ? $"{h * 60:0} min" : $"{h.ToString("0.#", Words)} h";

    // ---- Selection and editing ----

    public void Select(Thing? thing, RoomWindow? window)
    {
        if (ReferenceEquals(thing, Selected) && ReferenceEquals(window, SelectedWindow)) return;
        Selected = thing;
        SelectedWindow = window;
        SelectionTexts();
        SceneChanged?.Invoke();
    }

    public bool HasSelection => Selected is not null || SelectedWindow is not null;
    public Visibility InspectorVisibility => HasSelection ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WindowTools => SelectedWindow is not null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ThingTools => Selected is not null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SpotTools => Selected?.Kind == ThingKind.Plant ? Visibility.Visible : Visibility.Collapsed;
    public string SelectionName => Selected?.Name ?? (SelectedWindow is { } w ? $"Window facing {Compass(_room.WallAzimuth(w.Wall))}" : "");
    public string SelectionText { get; private set; } = "";
    public double WindowWidth { get => SelectedWindow?.Width ?? 1; set => EditWindow(w => w with { Width = value }); }
    public double WindowHeight { get => SelectedWindow?.Height ?? 1; set => EditWindow(w => w with { Height = value }); }
    public double WindowSill { get => SelectedWindow?.Sill ?? 1; set => EditWindow(w => w with { Sill = value }); }
    public double WindowSkyline { get => SelectedWindow?.SkylineDeg ?? 0; set => EditWindow(w => w with { SkylineDeg = value }); }
    public string WindowSizeText => SelectedWindow is { } w ? $"{w.Width.ToString("0.0", Words)} m wide, {w.Height.ToString("0.0", Words)} m tall, sill at {w.Sill.ToString("0.0", Words)} m" : "";
    public string SkylineText => SelectedWindow is { } w ? w.SkylineDeg < 0.5 ? "Open sky outside" : $"Buildings hide the lowest {w.SkylineDeg:0}°" : "";

    public static string Compass(double azimuth)
    {
        string[] names = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        return names[(int)Math.Round(((azimuth % 360) + 360) % 360 / 45) % 8];
    }

    /// <summary>Remember the room so the next change can be undone.</summary>
    public void Remember()
    {
        if (_undo.TryPeek(out var top) && ReferenceEquals(top, _room)) return;
        _undo.Push(_room);
        OnPropertyChanged(nameof(CanUndo));
    }

    public bool CanUndo => _undo.Count > 0;

    [RelayCommand]
    private void Undo()
    {
        if (!_undo.TryPop(out var old)) return;
        Selected = null;
        SelectedWindow = null;
        SetRoom(old);
        OnPropertyChanged(nameof(CanUndo));
    }

    public void SetRoom(Room room)
    {
        _room = room;
        _planDirty = _roomDirty = true;
        _spot = null;
        Refresh(true);
    }

    /// <summary>Swap one thing for an edited copy and keep it selected.</summary>
    public void Replace(Thing old, Thing now)
    {
        if (ReferenceEquals(Selected, old)) Selected = now;
        if (_perk.TryGetValue(old, out var perk)) _perk[now] = perk;
        SetRoom(_room with { Things = [.. _room.Things.Select(t => ReferenceEquals(t, old) ? now : t)] });
    }

    public void Replace(RoomWindow old, RoomWindow now)
    {
        var length = _room.WallLength(now.Wall);
        var width = Math.Clamp(now.Width, 0.4, length - 0.2);
        var height = Math.Clamp(now.Height, 0.3, _room.Height - 0.1);
        now = now with
        {
            Width = width,
            Height = height,
            Sill = Math.Clamp(now.Sill, 0, _room.Height - height - 0.05),
            Offset = Math.Clamp(now.Offset, width / 2 + 0.1, length - width / 2 - 0.1),
        };
        if (ReferenceEquals(SelectedWindow, old)) SelectedWindow = now;
        SetRoom(_room with { Windows = [.. _room.Windows.Select(w => ReferenceEquals(w, old) ? now : w)] });
    }

    private void EditWindow(Func<RoomWindow, RoomWindow> edit)
    {
        if (SelectedWindow is not { } old || edit(old) == old) return;
        Remember();
        Replace(old, edit(old));
    }

    public Thing Clamped(Thing t, double x, double y) => t with
    {
        X = Math.Clamp(x, Math.Min(t.W / 2 + 0.03, _room.Width / 2), Math.Max(_room.Width - t.W / 2 - 0.03, _room.Width / 2)),
        Y = Math.Clamp(y, Math.Min(t.D / 2 + 0.03, _room.Depth / 2), Math.Max(_room.Depth - t.D / 2 - 0.03, _room.Depth / 2)),
    };

    [RelayCommand]
    private void Turn()
    {
        if (Selected is not { } t) return;
        Remember();
        Replace(t, Clamped(t with { W = t.D, D = t.W }, t.X, t.Y));
    }

    [RelayCommand]
    private void Remove()
    {
        if (!HasSelection) return;
        Remember();
        var (thing, window) = (Selected, SelectedWindow);
        Selected = null;
        SelectedWindow = null;
        SetRoom(_room with
        {
            Things = [.. _room.Things.Where(t => !ReferenceEquals(t, thing))],
            Windows = [.. _room.Windows.Where(w => !ReferenceEquals(w, window))],
        });
    }

    [RelayCommand] private void Deselect() => Select(null, null);

    [RelayCommand]
    private void Add(string what)
    {
        Remember();
        if (what == "Window")
        {
            var wall = Enum.GetValues<Wall>().OrderBy(w => _room.Windows.Count(x => x.Wall == w)).First();
            var window = new RoomWindow(wall, _room.WallLength(wall) / 2, 1.2, 0.9, 1.2);
            SelectedWindow = window;
            Selected = null;
            SetRoom(_room with { Windows = [.. _room.Windows, window] });
            return;
        }
        var plant = what switch { "Monstera" => 2.0, "Fern" => 1.0, "Basil" => 5.0, _ => 0 };
        var kind = plant > 0 ? ThingKind.Plant : Enum.Parse<ThingKind>(what);
        var thing = Catalog.Make(kind, 0, 0);
        if (plant > 0) thing = thing with { Name = what, WantsSunHours = plant };
        thing = FirstFree(thing);
        Selected = thing;
        SelectedWindow = null;
        SetRoom(_room with { Things = [.. _room.Things, thing] });
    }

    private Thing FirstFree(Thing t)
    {
        for (var y = t.D / 2 + 0.05; y < _room.Depth - t.D / 2; y += 0.2)
            for (var x = t.W / 2 + 0.05; x < _room.Width - t.W / 2; x += 0.2)
                if (Advice.IsFree(_room, t, x, y)) return t with { X = x, Y = y };
        return Clamped(t, _room.Width / 2, _room.Depth / 2);
    }

    [RelayCommand]
    private void Improve(Thing? thing)
    {
        thing ??= Selected;
        if (thing?.Kind != ThingKind.Plant) return;
        var spot = Advice.FindSpot(_room, thing, _date.Year);
        Remember();
        Selected = thing;
        SelectedWindow = null;
        Replace(thing, thing with { X = spot.X, Y = spot.Y });
    }

    // ---- The room itself ----

    public string PlaceName
    {
        get => _room.Place.Name;
        set
        {
            if (value is null || value == _room.Place.Name || Catalog.Places.All(p => p.Name != value)) return;
            Remember();
            SetRoom(_room with { Place = Catalog.Find(value) });
        }
    }

    public IReadOnlyList<string> PlaceNames => Catalog.Places.Any(p => p.Name == _room.Place.Name)
        ? [.. Catalog.Places.Select(p => p.Name)] : [_room.Place.Name, .. Catalog.Places.Select(p => p.Name)];

    public double Facing { get => _room.FacingDeg; set => Resize(_room with { FacingDeg = Math.Round(value) % 360 }); }
    public double RoomWidth { get => _room.Width; set => Resize(_room with { Width = Math.Round(value, 1) }); }
    public double RoomDepth { get => _room.Depth; set => Resize(_room with { Depth = Math.Round(value, 1) }); }
    public double RoomHeight { get => _room.Height; set => Resize(_room with { Height = Math.Round(value, 1) }); }
    public string FacingText => _room.Windows.Count == 0 ? "No windows yet" : "Windows face " + string.Join(" and ", _room.Windows.Select(w => Compass(_room.WallAzimuth(w.Wall))).Distinct());
    public string SizeText => $"{_room.Width.ToString("0.0", Words)} × {_room.Depth.ToString("0.0", Words)} m, ceiling {_room.Height.ToString("0.0", Words)} m";

    private void Resize(Room room)
    {
        if (room == _room) return;
        Remember();
        _room = room;
        SetRoom(room with
        {
            Things = [.. room.Things.Select(t => Clamped(t, t.X, t.Y))],
            Windows = [.. room.Windows.Select(w =>
            {
                var length = room.WallLength(w.Wall);
                var width = Math.Min(w.Width, length - 0.2);
                var height = Math.Min(w.Height, room.Height - 0.2);
                return w with { Width = width, Height = height, Sill = Math.Min(w.Sill, room.Height - height - 0.05), Offset = Math.Clamp(w.Offset, width / 2 + 0.1, length - width / 2 - 0.1) };
            })],
        });
    }

    [RelayCommand]
    private void Preset(string name)
    {
        Remember();
        Selected = null;
        SelectedWindow = null;
        SetRoom(Catalog.Presets().First(r => r.Name == name));
        RoomSwapped?.Invoke();
    }

    /// <summary>A whole different room arrived, so the camera should find its window again.</summary>
    public event Action? RoomSwapped;

    public string Code => RoomCode.Encode(_room);

    [ObservableProperty] public partial string ShareStatus { get; set; } = "";

    public bool Load(string? text)
    {
        if (RoomCode.Decode(text) is not { } room) { ShareStatus = "That is not a Noonloaf room code."; return false; }
        Remember();
        Selected = null;
        SelectedWindow = null;
        SetRoom(room);
        RoomSwapped?.Invoke();
        ShareStatus = $"Loaded {room.Name}, {room.Place.Name}.";
        return true;
    }

    // ---- Working it out ----

    /// <summary>Called every frame. Heavy work waits until the hand lets go.</summary>
    public void Settle()
    {
        if (IsDragging || !(_planDirty || _roomDirty)) return;
        if (_planDirty) { Naps = CatBrain.PlanDay(_room, _date); _planDirty = false; FillRows(); SeasonTexts(); }
        if (_roomDirty) { _roomDirty = false; FillSunRows(); RoomChanged?.Invoke(); }
        CatTexts();
        SelectionTexts();
        SceneChanged?.Invoke();
    }

    private void Refresh(bool roomChanged)
    {
        var zone = _room.Place.Zone;
        Sun = _room.SunAt(LocalTime.At(_date, _minute, zone));
        if (_planDirty || roomChanged)
        {
            var path = new SunPosition[97];
            for (var i = 0; i < path.Length; i++) path[i] = _room.SunAt(LocalTime.At(_date, Math.Min(1439, i * 15), zone));
            DayPath = path;
        }
        CatTexts();
        OnPropertyChanged(nameof(Minute));
        OnPropertyChanged(nameof(Clock));
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(ForecastTitle));
        OnPropertyChanged(nameof(SeasonTitle));
        if (roomChanged)
        {
            foreach (var name in (string[])[nameof(PlaceText), nameof(PlaceNames), nameof(PlaceName), nameof(Facing), nameof(FacingText), nameof(RoomWidth), nameof(RoomDepth), nameof(RoomHeight), nameof(SizeText), nameof(Code)])
                OnPropertyChanged(name);
            SelectionTexts();
        }
        SceneChanged?.Invoke();
    }

    private void CatTexts()
    {
        var nap = Nap;
        var until = At(nap.End);
        var next = Naps.FirstOrDefault(n => n.Start >= nap.End && n.Mood == CatMood.Basking);
        CatLine = nap.Mood switch
        {
            CatMood.Basking => $"Asleep {nap.Where}. The sun holds until {until}.",
            CatMood.Waiting when next is null => $"No {(Naps.Any(n => n.Mood == CatMood.Basking) ? "more " : "")}sun to lie in today. Waiting {nap.Where}, blaming you.",
            CatMood.Waiting => $"No sun to lie in yet. Waiting {nap.Where} until {At(next.Start)}.",
            _ when next is not null => $"Asleep {nap.Where}. First sun at {At(next.Start)}.",
            _ when Naps.All(n => n.Mood != CatMood.Basking) => $"Asleep {nap.Where}. No sun to lie in today.",
            _ => $"Asleep {nap.Where} for the night.",
        };
        var reach = Sun.IsUp ? Advice.DepthOnFloor(_room, Sun) : 0;
        SunLine = !Sun.IsUp ? "The sun is down."
            : reach > 0.02 ? $"Sun {Sun.AltitudeDeg:0}° up in the {Compass(Sun.AzimuthDeg)}, reaching {reach.ToString("0.0", Words)} m across the floor."
            : $"Sun {Sun.AltitudeDeg:0}° up in the {Compass(Sun.AzimuthDeg)}, missing the floor.";
        OnPropertyChanged(nameof(CatLine));
        OnPropertyChanged(nameof(SunLine));
    }

    private void FillRows()
    {
        Rows.Clear();
        var total = 0;
        for (var i = 0; i < Naps.Count;)
        {
            var first = Naps[i];
            var j = i;
            while (j + 1 < Naps.Count && Naps[j + 1].Where == first.Where && Naps[j + 1].Mood == first.Mood) j++;
            var end = Naps[j].End;
            var sun = first.Mood == CatMood.Basking;
            if (sun) total += end - first.Start;
            var moves = j - i;
            var what = char.ToUpperInvariant(first.Where[0]) + first.Where[1..]
                + (first.Mood == CatMood.Waiting ? ", waiting" : moves == 0 ? "" : moves == 1 ? ", shifts once with the sun" : $", shifts {moves} times with the sun");
            Rows.Add(new(first.Start, end, At(first.Start), what, Span(end - first.Start), sun));
            i = j + 1;
        }
        ForecastSummary = total == 0 ? "No sun to lie in today." : $"{Span(total)} of sun, {Naps.Count(n => n.Mood == CatMood.Basking)} spots.";
        OnPropertyChanged(nameof(ForecastSummary));
    }

    private void SeasonTexts()
    {
        JuneText = Season(6);
        DecemberText = Season(12);
        OnPropertyChanged(nameof(JuneText));
        OnPropertyChanged(nameof(DecemberText));

        string Season(int month)
        {
            var day = Advice.DayBeams(_room, new(_date.Year, month, 21));
            if (day.Length == 0) return "No sun gets in";
            var floor = day.Select(b => Advice.DepthOnFloor(_room, b.Sun)).Where(d => d > 0.02).ToArray();
            return floor.Length == 0
                ? $"{Hours(day.Length * 0.25)} of sun, on the walls only"
                : $"{Hours(floor.Length * 0.25)} of sun on the floor, up to {floor.Max().ToString("0.0", Words)} m in";
        }
    }

    public float Perk(Thing t) => _perk.TryGetValue(t, out var p) ? p : 1;

    private void FillSunRows()
    {
        SunRows.Clear();
        _perk.Clear();
        var months = Enumerable.Range(1, 12).Select(m => Advice.DayBeams(_room, new(_date.Year, m, 21), 30)).ToArray();
        foreach (var t in _room.Things.OrderBy(t => t.Kind != ThingKind.Plant))
        {
            var p = new Vec3(t.X, t.Y, t.H + 0.01);
            var hours = months.Select(d => Advice.Hours(d, p, t, 30)).ToArray();
            var average = hours.Average();
            var range = $"{Hours(hours[5])} in June, {Hours(hours[11])} in December";
            if (t.Kind == ThingKind.Plant)
            {
                var fill = Math.Clamp(average / t.WantsSunHours, 0, 1);
                _perk[t] = (float)fill;
                var verdict = fill >= 0.8 ? "Happy here" : fill >= 0.4 ? "Getting by" : "Too dark here";
                SunRows.Add(new(t, t.Name, verdict, $"Wants {t.WantsSunHours:0} h a day. " + (average < 0.05 ? "Gets no sun all year." : $"Averages {Hours(average)} over the year: {range}."), fill < 0.8, fill));
            }
            else if (t.Kind is ThingKind.Bed or ThingKind.Sofa or ThingKind.Desk)
            {
                var runs = Advice.SunRuns(_room, t, _date);
                var when = runs.Count == 0 ? "No sun on it today" : string.Join(", ", runs.Take(2).Select(r => $"{At(r.Start)} to {At(r.End)}"));
                var verdict = runs.Count == 0 ? when : t.Kind switch
                {
                    ThingKind.Desk => "Glare " + when,
                    ThingKind.Bed => "Sun on the pillow side " + when,
                    _ => "Sunny " + when,
                };
                SunRows.Add(new(t, t.Name, t.Kind == ThingKind.Bed && runs.Count > 0 ? "Sun " + when : verdict, char.ToUpperInvariant(range[0]) + range[1..] + ".", false, 0));
            }
        }
    }

    private void SelectionTexts()
    {
        if (Selected is { } t)
        {
            var runs = Advice.SunRuns(_room, t, _date);
            var hours = runs.Sum(r => r.End - r.Start);
            SelectionText = hours == 0 ? "No direct sun today." : $"{Span(hours)} of sun today, from {At(runs[0].Start)}.";
        }
        else SelectionText = "";
        foreach (var name in (string[])[nameof(InspectorVisibility), nameof(WindowTools), nameof(ThingTools), nameof(SpotTools), nameof(SelectionName), nameof(SelectionText),
                     nameof(WindowWidth), nameof(WindowHeight), nameof(WindowSill), nameof(WindowSkyline), nameof(WindowSizeText), nameof(SkylineText)])
            OnPropertyChanged(name);
    }
}
