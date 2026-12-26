using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Noonloaf.Core;

public static class Catalog
{
    public static readonly Place[] Places =
    [
        new("Amsterdam", 52.370, 4.900, "Europe/Amsterdam"),
        new("Auckland", -36.850, 174.760, "Pacific/Auckland"),
        new("Austin", 30.270, -97.740, "America/Chicago"),
        new("Berlin", 52.520, 13.400, "Europe/Berlin"),
        new("Bogotá", 4.710, -74.070, "America/Bogota"),
        new("Buenos Aires", -34.600, -58.380, "America/Argentina/Buenos_Aires"),
        new("Cairo", 30.040, 31.240, "Africa/Cairo"),
        new("Cape Town", -33.920, 18.420, "Africa/Johannesburg"),
        new("Chicago", 41.880, -87.630, "America/Chicago"),
        new("Istanbul", 41.010, 28.980, "Europe/Istanbul"),
        new("Lisbon", 38.720, -9.140, "Europe/Lisbon"),
        new("London", 51.510, -0.130, "Europe/London"),
        new("Los Angeles", 34.050, -118.240, "America/Los_Angeles"),
        new("Madrid", 40.420, -3.700, "Europe/Madrid"),
        new("Melbourne", -37.810, 144.960, "Australia/Melbourne"),
        new("Mexico City", 19.430, -99.130, "America/Mexico_City"),
        new("Montréal", 45.500, -73.570, "America/Toronto"),
        new("Mumbai", 19.080, 72.880, "Asia/Kolkata"),
        new("Nairobi", -1.290, 36.820, "Africa/Nairobi"),
        new("New York", 40.710, -74.010, "America/New_York"),
        new("Oslo", 59.910, 10.750, "Europe/Oslo"),
        new("Paris", 48.860, 2.350, "Europe/Paris"),
        new("Reykjavík", 64.150, -21.940, "Atlantic/Reykjavik"),
        new("Rome", 41.900, 12.500, "Europe/Rome"),
        new("São Paulo", -23.550, -46.630, "America/Sao_Paulo"),
        new("Seattle", 47.610, -122.330, "America/Los_Angeles"),
        new("Seoul", 37.570, 126.980, "Asia/Seoul"),
        new("Singapore", 1.350, 103.820, "Asia/Singapore"),
        new("Stockholm", 59.330, 18.070, "Europe/Stockholm"),
        new("Sydney", -33.870, 151.210, "Australia/Sydney"),
        new("Tokyo", 35.680, 139.690, "Asia/Tokyo"),
        new("Toronto", 43.650, -79.380, "America/Toronto"),
        new("Tromsø", 69.650, 18.960, "Europe/Oslo"),
        new("Vancouver", 49.280, -123.120, "America/Vancouver"),
    ];

    public static Place Find(string name) => Places.First(p => p.Name == name);

    /// <summary>Default size and wishes of each thing you can add.</summary>
    public static Thing Make(ThingKind kind, double x, double y) => kind switch
    {
        ThingKind.Bed => new(kind, x, y, 1.5, 2.0, 0.5),
        ThingKind.Sofa => new(kind, x, y, 1.9, 0.9, 0.45),
        ThingKind.Desk => new(kind, x, y, 1.3, 0.7, 0.74),
        ThingKind.Rug => new(kind, x, y, 2.0, 1.4, 0.0),
        ThingKind.Plant => new(kind, x, y, 0.45, 0.45, 0.8) { Name = "Basil", WantsSunHours = 5 },
        ThingKind.Bookshelf => new(kind, x, y, 1.0, 0.35, 1.8),
        _ => new(kind, x, y, 0.7, 0.6, 0.3),
    };

    public static Room Studio() => new("Studio", 5.2, 4.2, 2.6, 0, Find("Montréal"))
    {
        Windows =
        [
            new(Wall.Bottom, 1.55, 1.7, 0.75, 1.4) { SkylineDeg = 4 },
            new(Wall.Right, 2.75, 1.0, 0.95, 1.2) { SkylineDeg = 8 },
        ],
        Things =
        [
            Catalog.Make(ThingKind.Bed, 0.8, 3.15),
            Catalog.Make(ThingKind.Rug, 2.9, 1.75),
            Catalog.Make(ThingKind.Desk, 3.0, 3.8),
            Catalog.Make(ThingKind.Bookshelf, 1.35, 0.2) with { W = 1.2 },
            Catalog.Make(ThingKind.Plant, 4.85, 3.85),
            Catalog.Make(ThingKind.Box, 0.5, 1.45),
        ],
    };

    public static Room LivingRoom() => new("Living room", 6.0, 4.6, 2.7, 60, Find("New York"))
    {
        Windows =
        [
            new(Wall.Right, 1.4, 1.5, 0.5, 1.7) { SkylineDeg = 12 },
            new(Wall.Right, 3.3, 1.5, 0.5, 1.7) { SkylineDeg = 12 },
        ],
        Things =
        [
            Catalog.Make(ThingKind.Sofa, 1.0, 2.3) with { W = 0.9, D = 2.1 },
            Catalog.Make(ThingKind.Rug, 3.0, 2.3) with { W = 2.4, D = 1.8 },
            Catalog.Make(ThingKind.Bookshelf, 2.4, 4.4) with { W = 1.6 },
            Catalog.Make(ThingKind.Plant, 5.6, 0.45) with { Name = "Monstera", WantsSunHours = 2 },
            Catalog.Make(ThingKind.Box, 4.7, 3.9),
        ],
    };

    public static Room NorthRoom() => new("North-facing flat", 4.4, 3.8, 2.6, 0, Find("London"))
    {
        Windows = [new(Wall.Top, 2.2, 1.8, 0.8, 1.4) { SkylineDeg = 6 }],
        Things =
        [
            Catalog.Make(ThingKind.Bed, 0.85, 1.1),
            Catalog.Make(ThingKind.Desk, 3.6, 3.3),
            Catalog.Make(ThingKind.Plant, 0.4, 3.45) with { Name = "Fern", WantsSunHours = 1 },
            Catalog.Make(ThingKind.Rug, 2.9, 1.6) with { W = 1.6, D = 1.2 },
        ],
    };

    /// <summary>Faces south and is bright all summer. In December the sun never clears the building across the street.</summary>
    public static Room NarrowStreet() => new("Narrow street", 4.6, 3.8, 2.6, 0, Find("London"))
    {
        Windows = [new(Wall.Bottom, 2.0, 2.2, 0.5, 1.8) { SkylineDeg = 17 }],
        Things =
        [
            Catalog.Make(ThingKind.Bed, 0.85, 2.7),
            Catalog.Make(ThingKind.Rug, 2.6, 1.3) with { W = 1.8, D = 1.3 },
            Catalog.Make(ThingKind.Desk, 3.7, 3.4),
            Catalog.Make(ThingKind.Plant, 3.5, 0.4) with { Name = "Basil", WantsSunHours = 5 },
        ],
    };

    public static Room[] Presets() => [Studio(), LivingRoom(), NarrowStreet(), NorthRoom()];
}

/// <summary>
/// A room as a short piece of text, so it can travel in a link or a chat message.
/// Plain fields joined with separators, deflated, then base64url. No reflection, so it survives trimming.
/// </summary>
public static class RoomCode
{
    private const string Prefix = "NL1-";

    public static string Encode(Room r)
    {
        var sb = new StringBuilder();
        sb.Append(Clean(r.Name)).Append('|').Append(string.Join(',', N(r.Width), N(r.Depth), N(r.Height), N(r.FacingDeg)));
        sb.Append('|').Append(string.Join(',', Clean(r.Place.Name), N(r.Place.Latitude), N(r.Place.Longitude), r.Place.ZoneId));
        sb.Append('|').AppendJoin(';', r.Windows.Select(w => string.Join(',', (int)w.Wall, N(w.Offset), N(w.Width), N(w.Sill), N(w.Height), N(w.SkylineDeg))));
        sb.Append('|').AppendJoin(';', r.Things.Select(t => string.Join(',', (int)t.Kind, N(t.X), N(t.Y), N(t.W), N(t.D), N(t.H), N(t.WantsSunHours), Clean(t.Name))));
        using var buffer = new MemoryStream();
        using (var deflate = new DeflateStream(buffer, CompressionLevel.SmallestSize, true)) deflate.Write(Encoding.UTF8.GetBytes(sb.ToString()));
        return Prefix + Convert.ToBase64String(buffer.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        static string N(double v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);
        static string Clean(string s) => new([.. s.Where(c => c is not ('|' or ',' or ';') && !char.IsControl(c)).Take(40)]);
    }

    /// <summary>Returns null for anything that is not a sane room. Codes come from strangers.</summary>
    public static Room? Decode(string? code)
    {
        try
        {
            code = code?.Trim() ?? "";
            var at = code.IndexOf(Prefix, StringComparison.Ordinal);
            if (at < 0 || code.Length > 4000) return null;
            var body = code[(at + Prefix.Length)..].Split('&', '#', ' ')[0].Replace('-', '+').Replace('_', '/');
            body += new string('=', (4 - body.Length % 4) % 4);
            using var inflate = new DeflateStream(new MemoryStream(Convert.FromBase64String(body)), CompressionMode.Decompress);
            var bytes = new byte[8192];
            var length = inflate.ReadAtLeast(bytes, bytes.Length, false);
            if (length == bytes.Length) return null;
            var parts = Encoding.UTF8.GetString(bytes, 0, length).Split('|');
            if (parts.Length != 5) return null;

            var size = parts[1].Split(',').Select(D).ToArray();
            var p = parts[2].Split(',');
            var place = new Place(p[0], In(D(p[1]), -89.9, 89.9), In(D(p[2]), -180, 180), p[3]);
            _ = place.Zone; // throws when the zone does not exist
            var windows = Rows(parts[3]).Take(12).Select(w => new RoomWindow(Known((Wall)int.Parse(w[0], CultureInfo.InvariantCulture)),
                In(D(w[1]), 0, 20), In(D(w[2]), 0.2, 12), In(D(w[3]), 0, 5), In(D(w[4]), 0.2, 5)) { SkylineDeg = In(D(w[5]), 0, 89) });
            var things = Rows(parts[4]).Take(40).Select(t => new Thing(Known((ThingKind)int.Parse(t[0], CultureInfo.InvariantCulture)),
                In(D(t[1]), 0, 20), In(D(t[2]), 0, 20), In(D(t[3]), 0.1, 8), In(D(t[4]), 0.1, 8), In(D(t[5]), 0, 4)) { WantsSunHours = In(D(t[6]), 0, 16), Name = t[7] });
            return new Room(parts[0], In(size[0], 1.5, 15), In(size[1], 1.5, 15), In(size[2], 1.8, 5), In(size[3], 0, 360), place)
            {
                Windows = [.. windows],
                Things = [.. things],
            };
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or IndexOutOfRangeException or ArgumentException
                                      or OverflowException or TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }

        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        static double In(double v, double lo, double hi) => v >= lo && v <= hi ? v : throw new FormatException();
        static T Known<T>(T v) where T : struct, Enum => Enum.IsDefined(v) ? v : throw new FormatException();
        static IEnumerable<string[]> Rows(string s) => s.Length == 0 ? [] : s.Split(';').Select(r => r.Split(','));
    }
}
