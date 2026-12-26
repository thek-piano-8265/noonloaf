namespace Noonloaf.Core;

public enum CatMood { Asleep, Basking, Waiting }

/// <summary>Where the cat is from Start to End (minutes after local midnight).</summary>
public sealed record Nap(int Start, int End, double X, double Y, double Z, string Where, CatMood Mood)
{
    public int Minutes => End - Start;
}

/// <summary>
/// A cat is a light meter with opinions. The rules:
/// 1. If the spot under you is in the sun, stay.
/// 2. If it goes dark, give it a few minutes, then walk to the best sunny spot.
/// 3. Best means sun on all of you, somewhere soft, not too far away.
/// 4. No sun anywhere: go back to bed and wait.
/// </summary>
public static class CatBrain
{
    public const int StepMinutes = 5;
    private const int Patience = 10;
    private const double Reach = 0.22;
    private const double Grid = 0.25;

    private readonly record struct Spot(double X, double Y, double Z, string Where, double Comfort);

    public static IReadOnlyList<Nap> PlanDay(Room room, DateOnly date)
    {
        var zone = room.Place.Zone;
        var spots = Spots(room);
        var home = Home(room, spots);
        var naps = new List<Nap>();
        var here = home;
        var dark = 0;
        var basking = false;
        var start = 0;
        var day = false;
        var end = LocalTime.MinutesInDay(date, zone);

        for (var m = 0; m < end; m += StepMinutes)
        {
            var beams = new Beams(room, room.SunAt(LocalTime.At(date, m, zone)));
            if (beams.Sun.IsUp != day)
            {
                // Waiting by day, plain sleep by night.
                if (!basking) Close(m);
                day = beams.Sun.IsUp;
            }
            var warmHere = beams.Any ? Warmth(beams, here) : 0;
            if (warmHere >= 0.4)
            {
                dark = 0;
                if (!basking) { Close(m); basking = true; }
                continue;
            }
            dark += StepMinutes;
            if (basking && dark <= Patience) continue;

            var best = here;
            var bestScore = 0.0;
            if (beams.Any)
            {
                foreach (var spot in spots)
                {
                    if (!beams.Lit(new(spot.X, spot.Y, spot.Z + 0.01))) continue;
                    var warmth = Warmth(beams, spot);
                    if (warmth < 0.75) continue;
                    var walk = Math.Sqrt(Math.Pow(spot.X - here.X, 2) + Math.Pow(spot.Y - here.Y, 2));
                    var score = warmth * spot.Comfort - 0.06 * walk;
                    if (score > bestScore) { bestScore = score; best = spot; }
                }
            }
            if (bestScore > 0)
            {
                Close(m); here = best; basking = true; dark = 0;
            }
            else if (basking || here != home)
            {
                Close(m); here = home; basking = false;
            }
        }
        Close(end);
        return naps;

        void Close(int m)
        {
            if (m > start)
            {
                var mid = room.SunAt(LocalTime.At(date, start, zone));
                var mood = basking ? CatMood.Basking : mid.IsUp ? CatMood.Waiting : CatMood.Asleep;
                naps.Add(new Nap(start, m, here.X, here.Y, here.Z, here.Where, mood));
            }
            start = m;
        }
    }

    public static Nap At(IReadOnlyList<Nap> naps, double minute)
    {
        foreach (var nap in naps) if (minute < nap.End) return nap;
        return naps[^1];
    }

    private static double Warmth(Beams beams, Spot s)
    {
        var lit = 0;
        for (var i = 0; i < 8; i++)
        {
            var a = i * Math.PI / 4;
            if (beams.Lit(new(s.X + Reach * Math.Cos(a), s.Y + Reach * Math.Sin(a), s.Z + 0.01))) lit++;
        }
        return lit / 8.0;
    }

    private static Spot Home(Room room, List<Spot> spots)
    {
        foreach (var kind in (ThingKind[])[ThingKind.Bed, ThingKind.Sofa, ThingKind.Box, ThingKind.Rug])
        {
            var t = room.Things.FirstOrDefault(t => t.Kind == kind);
            if (t is not null) return new(t.X, t.Y, Seat(t), Phrase(t), 1);
        }
        return spots.Count > 0 ? spots[spots.Count / 2] : new(room.Width / 2, room.Depth / 2, 0, "on the floor", 1);
    }

    private static List<Spot> Spots(Room room)
    {
        var list = new List<Spot>();
        for (var x = Grid; x <= room.Width - Grid + 0.01; x += Grid)
            for (var y = Grid; y <= room.Depth - Grid + 0.01; y += Grid)
                if (SurfaceAt(room, x, y) is { } s) list.Add(s);
        return list;
    }

    private static Spot? SurfaceAt(Room room, double x, double y)
    {
        Thing? rug = null;
        foreach (var t in room.Things)
        {
            if (t.Kind == ThingKind.Rug) { if (t.Covers(x, y)) rug = t; continue; }
            var inside = x > t.MinX - Reach && x < t.MaxX + Reach && y > t.MinY - Reach && y < t.MaxY + Reach;
            if (!inside) continue;
            var onTop = x > t.MinX + Reach * 0.8 && x < t.MaxX - Reach * 0.8 && y > t.MinY + Reach * 0.8 && y < t.MaxY - Reach * 0.8;
            return onTop && ComfortOf(t.Kind) is > 0 and var c ? new Spot(x, y, Seat(t), Phrase(t), c) : null;
        }
        return rug is null ? new Spot(x, y, 0, "on the floor", 1.0) : new Spot(x, y, 0, Phrase(rug), 1.2);
    }

    /// <summary>Height the cat lies at. A sofa is as tall as its back, but the cat uses the seat.</summary>
    public static double Seat(Thing t) => t.Kind switch
    {
        ThingKind.Rug => 0,
        _ => t.H,
    };

    private static double ComfortOf(ThingKind kind) => kind switch
    {
        ThingKind.Bed => 1.35,
        ThingKind.Sofa => 1.3,
        ThingKind.Box => 1.4,
        ThingKind.Desk => 1.15,
        _ => 0,
    };

    private static string Phrase(Thing t) => t.Kind == ThingKind.Box ? "in the box" : "on the " + t.Name.ToLowerInvariant();
}
