namespace Noonloaf.Core;

/// <summary>Hours of direct sun a point gets, by month, on the 21st.</summary>
public sealed record SunYear(double[] HoursByMonth)
{
    public double Least => HoursByMonth.Min();
    public double Most => HoursByMonth.Max();
    public double Average => HoursByMonth.Average();
}

public sealed record BetterSpot(double X, double Y, double Hours, double HoursNow);

public static class Advice
{
    private const int Step = 15;

    /// <summary>The moments of one day when sun comes through a window. Work them out once, then test many points.</summary>
    public static Beams[] DayBeams(Room room, DateOnly date, int step = Step)
    {
        var zone = room.Place.Zone;
        var minutes = LocalTime.MinutesInDay(date, zone);
        var beams = new List<Beams>();
        for (var m = step / 2; m < minutes; m += step)
        {
            var now = new Beams(room, room.SunAt(LocalTime.At(date, m, zone)));
            if (now.Any) beams.Add(now);
        }
        return [.. beams];
    }

    public static double Hours(Beams[] day, Vec3 p, Thing? self = null, int step = Step) =>
        day.Count(b => b.Lit(p, self)) * step / 60.0;

    public static SunYear Year(Room room, Thing thing, int year)
    {
        var p = new Vec3(thing.X, thing.Y, thing.H + 0.01);
        var hours = new double[12];
        for (var month = 1; month <= 12; month++)
            hours[month - 1] = Hours(DayBeams(room, new(year, month, 21)), p, thing);
        return new(hours);
    }

    /// <summary>Minutes of the day when the sun lands on this thing, as runs of local clock time.</summary>
    public static IReadOnlyList<(int Start, int End)> SunRuns(Room room, Thing thing, DateOnly date)
    {
        var zone = room.Place.Zone;
        var minutes = LocalTime.MinutesInDay(date, zone);
        var p = new Vec3(thing.X, thing.Y, thing.H + 0.01);
        var runs = new List<(int, int)>();
        var start = -1;
        for (var m = 0; m <= minutes; m += 5)
        {
            var lit = m < minutes && Light.IsLit(room, room.SunAt(LocalTime.At(date, m, zone)), p, thing);
            if (lit && start < 0) start = m;
            if (!lit && start >= 0) { runs.Add((start, m)); start = -1; }
        }
        return runs;
    }

    /// <summary>Free floor position with the most sun for this plant, averaged over the year and capped at what it wants.</summary>
    public static BetterSpot FindSpot(Room room, Thing plant, int year)
    {
        var days = new[] { 1, 3, 5, 6, 7, 9, 11, 12 }.Select(m => DayBeams(room, new(year, m, 21), 30)).ToArray();
        double Score(double x, double y)
        {
            var p = new Vec3(x, y, plant.H + 0.01);
            return days.Average(d => Math.Min(plant.WantsSunHours + 1, Hours(d, p, plant, 30)));
        }

        var now = Score(plant.X, plant.Y);
        var best = new BetterSpot(plant.X, plant.Y, now, now);
        for (var x = plant.W / 2 + 0.05; x <= room.Width - plant.W / 2 - 0.04; x += 0.25)
            for (var y = plant.D / 2 + 0.05; y <= room.Depth - plant.D / 2 - 0.04; y += 0.25)
            {
                if (!IsFree(room, plant, x, y)) continue;
                var score = Score(x, y);
                if (score > best.Hours + 0.01) best = new(x, y, score, now);
            }
        return best;
    }

    public static bool IsFree(Room room, Thing thing, double x, double y) => !room.Things.Any(o =>
        !ReferenceEquals(o, thing) && o.Kind != ThingKind.Rug && thing.Kind != ThingKind.Rug
        && Math.Abs(o.X - x) < (o.W + thing.W) / 2 - 0.01 && Math.Abs(o.Y - y) < (o.D + thing.D) / 2 - 0.01);

    /// <summary>How far into the room the light reaches on the floor, measured from the window wall, at this moment.</summary>
    public static double DepthOnFloor(Room room, SunPosition sun)
    {
        var deepest = 0.0;
        foreach (var w in room.Windows)
        {
            if (Light.ClearOpening(room, w, sun) is not { } o) continue;
            if (Light.OnPlane(room, w.Wall, o, sun, 0) is not { } quad) continue;
            // Low light coming in at a slant can meet a side wall before it meets the floor.
            foreach (var p in OnlyInside(room, quad))
                deepest = Math.Max(deepest, w.Wall switch { Wall.Top => room.Depth - p.Y, Wall.Right => room.Width - p.X, Wall.Bottom => p.Y, _ => p.X });
        }
        return deepest;
    }

    /// <summary>Cuts a patch on the floor plane down to the part that is inside the room.</summary>
    private static List<Vec3> OnlyInside(Room room, IEnumerable<Vec3> patch)
    {
        var shape = patch.ToList();
        foreach (var inside in new Func<Vec3, double>[] { p => p.X, p => room.Width - p.X, p => p.Y, p => room.Depth - p.Y })
        {
            var kept = new List<Vec3>();
            for (var i = 0; i < shape.Count; i++)
            {
                var (a, b) = (shape[i], shape[(i + 1) % shape.Count]);
                var (da, db) = (inside(a), inside(b));
                if (da >= 0) kept.Add(a);
                if (da < 0 != db < 0) kept.Add(a + (b - a) * (da / (da - db)));
            }
            shape = kept;
        }
        return shape;
    }

    /// <summary>
    /// For the year chart: how much of the floor is lit at this moment?
    /// </summary>
    public static double LitShare(Room room, SunPosition sun)
    {
        var beams = new Beams(room, sun);
        if (!beams.Any) return 0;
        int lit = 0, all = 0;
        for (var x = 0.25; x < room.Width; x += 0.5)
            for (var y = 0.25; y < room.Depth; y += 0.5)
            {
                all++;
                if (beams.Lit(new(x, y, 0.01))) lit++;
            }
        return all == 0 ? 0 : (double)lit / all;
    }
}
