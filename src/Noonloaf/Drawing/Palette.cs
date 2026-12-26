using SkiaSharp;

namespace Noonloaf.Drawing;

public static class Palette
{
    public static readonly SKColor Ink = new(0x2B, 0x23, 0x20);
    public static readonly SKColor Sun = new(0xFF, 0xC2, 0x4B);
    public static readonly SKColor Marigold = new(0xE8, 0x8A, 0x1E);
    public static readonly SKColor Floor = new(0xE3, 0xBE, 0x8C);
    public static readonly SKColor WallPaint = new(0xF6, 0xEC, 0xDD);
    public static readonly SKColor Shade = new(0x3A, 0x34, 0x5E);

    private static readonly (double Altitude, SKColor Top, SKColor Bottom)[] Skies =
    [
        (-18, new(0x12, 0x16, 0x33), new(0x25, 0x2C, 0x55)),
        (-8, new(0x26, 0x2C, 0x5C), new(0x6B, 0x5B, 0x8E)),
        (-1, new(0x5C, 0x62, 0xA0), new(0xF0, 0xA0, 0x7C)),
        (6, new(0x8F, 0xB4, 0xD9), new(0xFB, 0xD7, 0xA8)),
        (18, new(0x9F, 0xCB, 0xE6), new(0xF7, 0xEC, 0xD6)),
        (60, new(0x8C, 0xC4, 0xE8), new(0xEE, 0xF3, 0xEC)),
    ];

    public static (SKColor Top, SKColor Bottom) Sky(double altitude)
    {
        if (altitude <= Skies[0].Altitude) return (Skies[0].Top, Skies[0].Bottom);
        for (var i = 1; i < Skies.Length; i++)
        {
            if (altitude > Skies[i].Altitude) continue;
            var k = (float)((altitude - Skies[i - 1].Altitude) / (Skies[i].Altitude - Skies[i - 1].Altitude));
            return (Mix(Skies[i - 1].Top, Skies[i].Top, k), Mix(Skies[i - 1].Bottom, Skies[i].Bottom, k));
        }
        return (Skies[^1].Top, Skies[^1].Bottom);
    }

    /// <summary>How strongly rooms are dimmed where no sun lands: a little by day, a lot by night.</summary>
    public static byte ShadeAlpha(double altitude) => (byte)Math.Clamp(168 - 6.2 * (altitude + 8), 58, 176);

    public static SKColor Mix(SKColor a, SKColor b, float k) => new(
        (byte)(a.Red + (b.Red - a.Red) * k), (byte)(a.Green + (b.Green - a.Green) * k),
        (byte)(a.Blue + (b.Blue - a.Blue) * k), (byte)(a.Alpha + (b.Alpha - a.Alpha) * k));

    public static SKColor Dim(SKColor c, float k) => new((byte)(c.Red * k), (byte)(c.Green * k), (byte)(c.Blue * k), c.Alpha);
}
