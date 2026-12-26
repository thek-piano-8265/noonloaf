namespace Noonloaf.Core;

/// <summary>Where the sun is, seen from the ground. Azimuth is clockwise from true north.</summary>
public readonly record struct SunPosition(double AltitudeDeg, double AzimuthDeg)
{
    public bool IsUp => AltitudeDeg > 0;
}

public readonly record struct SunDay(DateTimeOffset? Rise, DateTimeOffset Noon, DateTimeOffset? Set, double NoonAltitudeDeg);

/// <summary>
/// Solar position from the low-precision series in Meeus, "Astronomical Algorithms" (the one NOAA's calculator uses).
/// The tests compare it with JPL Horizons.
/// </summary>
public static class Solar
{
    private const double Rad = Math.PI / 180.0;

    public static SunPosition At(DateTimeOffset time, double latitude, double longitude)
    {
        var (declination, equationOfTime) = Orbit(time);
        var utc = time.UtcDateTime;
        var trueSolarMinutes = Mod(utc.TimeOfDay.TotalMinutes + equationOfTime + 4 * longitude, 1440);
        var hourAngle = (trueSolarMinutes / 4 - 180) * Rad;

        var lat = latitude * Rad;
        var sinAlt = Math.Sin(lat) * Math.Sin(declination) + Math.Cos(lat) * Math.Cos(declination) * Math.Cos(hourAngle);
        var alt = Math.Asin(Math.Clamp(sinAlt, -1, 1));

        // atan2 form: stable near the zenith and at the poles.
        var east = -Math.Cos(declination) * Math.Sin(hourAngle);
        var north = Math.Sin(declination) * Math.Cos(lat) - Math.Cos(declination) * Math.Cos(hourAngle) * Math.Sin(lat);
        var azimuth = Mod(Math.Atan2(east, north) / Rad, 360);

        var altDeg = alt / Rad;
        return new SunPosition(altDeg + Refraction(altDeg), azimuth);
    }

    /// <summary>Sunrise, solar noon and sunset for a local calendar day. Rise and set are null in polar day or night.</summary>
    public static SunDay Day(DateOnly date, double latitude, double longitude, TimeZoneInfo zone)
    {
        var start = LocalTime.At(date, 0, zone);
        DateTimeOffset? rise = null, set = null;
        var noon = start;
        var best = double.MinValue;
        const double horizon = -0.267; // upper limb on the horizon; refraction is already in At()
        const int step = 4;
        var previous = At(start, latitude, longitude).AltitudeDeg;
        var minutes = LocalTime.MinutesInDay(date, zone);
        for (var m = 0; m <= minutes; m += step)
        {
            var t = start.AddMinutes(m);
            var alt = At(t, latitude, longitude).AltitudeDeg;
            if (alt > best) { best = alt; noon = t; }
            if (m > 0)
            {
                if (previous < horizon && alt >= horizon) rise ??= Cross(t.AddMinutes(-step), t);
                if (previous >= horizon && alt < horizon) set = Cross(t.AddMinutes(-step), t);
            }
            previous = alt;
        }
        return new SunDay(rise, TimeZoneInfo.ConvertTime(noon, zone), set, best);

        DateTimeOffset Cross(DateTimeOffset a, DateTimeOffset b)
        {
            var rising = At(b, latitude, longitude).AltitudeDeg > horizon;
            for (var i = 0; i < 12; i++)
            {
                var mid = a + (b - a) / 2;
                if (At(mid, latitude, longitude).AltitudeDeg > horizon == rising) b = mid; else a = mid;
            }
            return TimeZoneInfo.ConvertTime(b, zone);
        }
    }

    private static (double Declination, double EquationOfTimeMinutes) Orbit(DateTimeOffset time)
    {
        // Julian centuries since J2000, with a fixed 69 s for TT - UT (good to a second for this decade).
        var days = (time.UtcDateTime - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays + 69.0 / 86400;
        var t = days / 36525;

        var meanLongitude = Mod(280.46646 + t * (36000.76983 + t * 0.0003032), 360);
        var meanAnomaly = 357.52911 + t * (35999.05029 - 0.0001537 * t);
        var eccentricity = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
        var m = meanAnomaly * Rad;
        var centre = Math.Sin(m) * (1.914602 - t * (0.004817 + 0.000014 * t))
                   + Math.Sin(2 * m) * (0.019993 - 0.000101 * t)
                   + Math.Sin(3 * m) * 0.000289;
        var omega = (125.04 - 1934.136 * t) * Rad;
        var apparentLongitude = (meanLongitude + centre - 0.00569 - 0.00478 * Math.Sin(omega)) * Rad;
        var obliquity = (23 + (26 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60) / 60
                       + 0.00256 * Math.Cos(omega)) * Rad;

        var declination = Math.Asin(Math.Sin(obliquity) * Math.Sin(apparentLongitude));
        var y = Math.Pow(Math.Tan(obliquity / 2), 2);
        var l = meanLongitude * Rad;
        var equation = 4 / Rad * (y * Math.Sin(2 * l) - 2 * eccentricity * Math.Sin(m)
                       + 4 * eccentricity * y * Math.Sin(m) * Math.Cos(2 * l)
                       - 0.5 * y * y * Math.Sin(4 * l) - 1.25 * eccentricity * eccentricity * Math.Sin(2 * m));
        return (declination, equation);
    }

    /// <summary>Bennett-style refraction in degrees, faded out below the horizon.</summary>
    private static double Refraction(double altitude)
    {
        if (altitude < -1) return 0;
        var minutes = 1.02 / Math.Tan((altitude + 10.3 / (altitude + 5.11)) * Rad);
        return minutes / 60;
    }

    private static double Mod(double value, double modulus) => (value % modulus + modulus) % modulus;
}

/// <summary>Local clock time to an instant, minding the hours that daylight saving skips or repeats.</summary>
public static class LocalTime
{
    public static DateTimeOffset At(DateOnly date, double minuteOfDay, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue).AddMinutes(minuteOfDay);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    public static int MinutesInDay(DateOnly date, TimeZoneInfo zone) =>
        (int)Math.Round((At(date.AddDays(1), 0, zone) - At(date, 0, zone)).TotalMinutes);
}
