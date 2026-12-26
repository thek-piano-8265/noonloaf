using System.Globalization;
using Noonloaf.Core;
using Xunit;
using Xunit.Abstractions;

namespace Noonloaf.Core.Tests;

public class CoreTests(ITestOutputHelper log)
{
    private static readonly DateOnly June = new(2027, 6, 21), December = new(2027, 12, 21);

    private static Room Bare(double facing = 0, double sill = 1, double height = 1) =>
        new("Test", 5, 5, 2.6, facing, Catalog.Find("Montréal")) { Windows = [new(Wall.Bottom, 2.5, 1, sill, height)] };

    [Fact]
    public void Sun_matches_JPL_Horizons()
    {
        double worstAlt = 0, worstAz = 0;
        var n = 0;
        foreach (var line in File.ReadLines("horizons.csv").Skip(1))
        {
            var c = line.Split(',');
            double D(int i) => double.Parse(c[i], CultureInfo.InvariantCulture);
            if (D(3) < 0.5) continue;
            var sun = Solar.At(DateTimeOffset.Parse(c[0], CultureInfo.InvariantCulture), D(1), D(2));
            worstAlt = Math.Max(worstAlt, Math.Abs(sun.AltitudeDeg - D(3)));
            var turn = Math.Abs(sun.AzimuthDeg - D(4));
            worstAz = Math.Max(worstAz, Math.Min(turn, 360 - turn) * Math.Cos(D(3) * Math.PI / 180));
            n++;
        }
        log.WriteLine($"{n} daytime positions, worst altitude error {worstAlt:0.0000}°, worst sideways error {worstAz:0.0000}°");
        Assert.True(n > 400);
        Assert.InRange(worstAlt, 0, 0.03);
        Assert.InRange(worstAz, 0, 0.03);
    }

    [Fact]
    public void Patch_lands_where_the_tangent_says()
    {
        var room = Bare();
        var sun = new SunPosition(45, 180);
        var open = Light.ClearOpening(room, room.Windows[0], sun)!.Value;
        // 45°: the wall is 0.22 m thick, so the opening loses 0.22 m off the top.
        Assert.Equal(1.78, open.Z1, 3);
        var quad = Light.OnPlane(room, Wall.Bottom, open, sun, 0)!;
        Assert.Equal(1.0, quad.Min(p => p.Y), 3);
        Assert.Equal(1.78, quad.Max(p => p.Y), 3);
        Assert.Equal(2.0, quad.Min(p => p.X), 3);
        Assert.Equal(3.0, quad.Max(p => p.X), 3);
    }

    [Fact]
    public void Ray_test_agrees_with_projected_polygon()
    {
        var room = Catalog.Studio() with { Things = [] };
        var random = new Random(7);
        var checkedPoints = 0;
        for (var i = 0; i < 4000; i++)
        {
            var sun = new SunPosition(random.NextDouble() * 65 + 3, random.NextDouble() * 360);
            var p = new Vec3(random.NextDouble() * room.Width, random.NextDouble() * room.Depth, 0);
            var inside = room.Windows.Any(w => Light.ClearOpening(room, w, sun) is { } o
                && Light.OnPlane(room, w.Wall, o, sun, 0) is { } q && Contains(q, p));
            Assert.Equal(inside, Light.IsLit(room, sun, p));
            if (inside) checkedPoints++;
        }
        Assert.True(checkedPoints > 50);

        static bool Contains(Vec3[] q, Vec3 p)
        {
            var signs = Enumerable.Range(0, q.Length).Select(i => (A: q[i], B: q[(i + 1) % q.Length]))
                .Select(e => Math.Sign((e.B.X - e.A.X) * (p.Y - e.A.Y) - (e.B.Y - e.A.Y) * (p.X - e.A.X))).ToArray();
            return signs.All(s => s >= 0) || signs.All(s => s <= 0);
        }
    }

    [Fact]
    public void Furniture_shadow_outline_agrees_with_ray_test()
    {
        var shelf = Catalog.Make(ThingKind.Bookshelf, 2.5, 1.6);
        var room = Bare(sill: 0.3, height: 2) with { Things = [shelf] };
        var sun = new SunPosition(30, 180);
        Assert.False(Light.IsLit(room, sun, new(2.5, 2.2, 0)));
        Assert.True(Light.IsLit(room with { Things = [] }, sun, new(2.5, 2.2, 0)));
        var shadow = Light.Shadow(room, shelf, sun, 0);
        Assert.Equal(shelf.MaxY + 1.8 / Math.Tan(30 * Math.PI / 180), shadow.Max(p => p.Y), 3);
    }

    [Fact]
    public void Winter_sun_reaches_deeper_than_summer_sun()
    {
        var room = Bare();
        double Deepest(DateOnly d) => Advice.DayBeams(room, d).Max(b => Advice.DepthOnFloor(room, b.Sun));
        var noon = (DateOnly d) => Advice.DepthOnFloor(room, room.SunAt(Solar.Day(d, 45.5, -73.57, room.Place.Zone).Noon));
        Assert.True(noon(December) > 2.5 * noon(June));
        Assert.True(Deepest(December) > noon(December));
    }

    [Fact]
    public void Slanting_evening_light_in_a_north_room_stops_at_the_side_wall()
    {
        var north = Catalog.Presets().Single(r => r.Name == "North-facing flat");
        var day = Advice.DayBeams(north, June);
        Assert.NotEmpty(day);                                                  // the sun does come in...
        Assert.All(day, b => Assert.Equal(0, Advice.LitShare(north, b.Sun)));   // ...but never lands on the floor
        Assert.All(day, b => Assert.InRange(Advice.DepthOnFloor(north, b.Sun), 0, 0.3));
        Assert.Empty(Advice.DayBeams(north, December));
    }

    [Fact]
    public void Southern_hemisphere_gets_its_sun_from_the_north()
    {
        var sydney = Bare(180) with { Place = Catalog.Find("Sydney") };   // bottom wall now looks north
        var wrongWay = Bare(0) with { Place = Catalog.Find("Sydney") };
        Assert.True(Advice.DayBeams(sydney, June).Sum(b => Advice.LitShare(sydney, b.Sun)) > 1);
        Assert.Equal(0, Advice.DayBeams(wrongWay, June).Sum(b => Advice.LitShare(wrongWay, b.Sun)));
    }

    [Fact]
    public void Polar_night_and_midnight_sun()
    {
        var tromso = Catalog.Find("Tromsø");
        Assert.Null(Solar.Day(December, tromso.Latitude, tromso.Longitude, tromso.Zone).Rise);
        var summer = Solar.Day(June, tromso.Latitude, tromso.Longitude, tromso.Zone);
        Assert.Null(summer.Set);
        Assert.True(summer.NoonAltitudeDeg > 40);
        var naps = CatBrain.PlanDay(Catalog.Studio() with { Place = tromso }, December);
        Assert.DoesNotContain(naps, n => n.Mood == CatMood.Basking);
    }

    [Fact]
    public void Cat_plan_covers_the_day_and_basks_only_in_sun()
    {
        foreach (var room in Catalog.Presets())
            foreach (var date in new[] { June, December, new DateOnly(2027, 3, 14), new DateOnly(2027, 11, 7) }) // includes clock changes
            {
                var naps = CatBrain.PlanDay(room, date);
                Assert.Equal(0, naps[0].Start);
                Assert.Equal(LocalTime.MinutesInDay(date, room.Place.Zone), naps[^1].End);
                for (var i = 1; i < naps.Count; i++) Assert.Equal(naps[i - 1].End, naps[i].Start);
                foreach (var nap in naps.Where(n => n.Mood == CatMood.Basking))
                    Assert.True(room.SunAt(LocalTime.At(date, nap.Start, room.Place.Zone)).IsUp);
                log.WriteLine($"{room.Name} {date}: " + string.Join("; ", naps.Select(n => $"{n.Start / 60:00}:{n.Start % 60:00} {n.Mood} {n.Where}")));
            }
    }

    [Fact]
    public void Best_spot_is_free_and_no_worse()
    {
        foreach (var room in Catalog.Presets())
        {
            var plant = room.Things.First(t => t.Kind == ThingKind.Plant);
            var spot = Advice.FindSpot(room, plant, 2027);
            log.WriteLine($"{room.Name}: {plant.Name} {spot.HoursNow:0.0} h -> {spot.Hours:0.0} h at {spot.X:0.0},{spot.Y:0.0}");
            Assert.True(spot.Hours >= spot.HoursNow);
            Assert.True(Advice.IsFree(room, plant, spot.X, spot.Y));
        }
    }

    [Fact]
    public void Room_code_round_trips_and_rejects_junk()
    {
        foreach (var room in Catalog.Presets())
        {
            var code = RoomCode.Encode(room);
            var back = RoomCode.Decode("https://example.com/?room=" + code)!;
            Assert.Equal(code, RoomCode.Encode(back));
            Assert.Equal(room.Things.Count, back.Things.Count);
            for (var cut = 5; cut < code.Length; cut += 7) _ = RoomCode.Decode(code[..cut]); // must not throw
        }
        foreach (var junk in new[] { null, "", "NL1-", "NL1-!!!!", "NL1-AAAA", "hello", new string('x', 9000) }) Assert.Null(RoomCode.Decode(junk));
    }
}
