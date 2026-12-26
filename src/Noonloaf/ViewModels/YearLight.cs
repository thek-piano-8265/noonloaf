using Noonloaf.Core;

namespace Noonloaf.ViewModels;

/// <summary>How much of the floor is lit, for every week of the year and every 20 minutes of the day. Filled in small bites so the app never freezes.</summary>
public sealed class YearLight
{
    public const int Weeks = 53, Slots = 72;
    /// <summary>Marks an hour when the sun gets in but only lands on a wall or on furniture.</summary>
    public const float WallsOnly = 0.0005f;
    private int _run;

    public float[,] Lit { get; private set; } = new float[Weeks, Slots];
    public float[,] Altitude { get; private set; } = new float[Weeks, Slots];
    public float[] Hours { get; private set; } = new float[Weeks];
    public event Action? Updated;

    public static DateOnly DateOf(int week, int year) => new DateOnly(year, 1, 1).AddDays(Math.Min(week * 7 + 3, 364));

    public async void Fill(Room room, int year)
    {
        var run = ++_run;
        var lit = new float[Weeks, Slots];
        var altitude = new float[Weeks, Slots];
        var hours = new float[Weeks];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var week = 0; week < Weeks; week++)
        {
            var date = DateOf(week, year);
            for (var slot = 0; slot < Slots; slot++)
            {
                var sun = room.SunAt(LocalTime.At(date, slot * 20 + 10, room.Place.Zone));
                altitude[week, slot] = (float)sun.AltitudeDeg;
                if (!sun.IsUp) continue;
                var share = (float)Advice.LitShare(room, sun);
                lit[week, slot] = share > 0 ? share : new Beams(room, sun).Any ? WallsOnly : 0;
                if (share > 0) hours[week] += 1 / 3f;
            }
            if (watch.ElapsedMilliseconds < 12) continue;
            await Task.Delay(1);
            if (run != _run) return;
            watch.Restart();
        }
        (Lit, Altitude, Hours) = (lit, altitude, hours);
        Updated?.Invoke();
    }
}
