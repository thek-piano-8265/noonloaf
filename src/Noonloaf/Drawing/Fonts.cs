using SkiaSharp;

namespace Noonloaf.Drawing;

/// <summary>Typefaces for text drawn straight onto a canvas. A browser has no system fonts to borrow.</summary>
public static class Fonts
{
    public static readonly SKTypeface Bold = Load("Gabarito-SemiBold.ttf");
    public static readonly SKTypeface Text = Load("Figtree-SemiBold.ttf");

    private static SKTypeface Load(string name)
    {
        using var stream = typeof(Fonts).Assembly.GetManifestResourceStream(name);
        return stream is null ? SKTypeface.Default : SKTypeface.FromStream(stream);
    }
}
