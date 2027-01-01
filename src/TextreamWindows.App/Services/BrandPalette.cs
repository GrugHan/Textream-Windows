using System.Windows.Media;

namespace TextreamWindows.App.Services;

/// <summary>主視窗一種外觀用的顏色。</summary>
public sealed record AppPalette(Color Background, Color TextPrimary, Color TextSecondary, Color Accent, Color AccentDeep, Color AccentDeeper);

/// <summary>Blue-violet sampled from the T. Text uses higher contrast shades.</summary>
public static class BrandPalette
{
    public static readonly Color Logo = Color.FromRgb(0x66, 0x7A, 0xFF);
    public static readonly Color Highlight = Color.FromRgb(0xA3, 0xAD, 0xFF);
    public static readonly AppPalette Light = new(
        Gray(246), Gray(32), Gray(96), Color.FromRgb(80, 79, 196),
        Color.FromRgb(74, 73, 184), Color.FromRgb(64, 63, 163));
    public static readonly AppPalette Dark = new(
        Gray(30), Gray(249), Gray(184), Highlight,
        Color.FromRgb(140, 153, 255), Logo);

    public static readonly Color OverlayBackground = Colors.Black;
    public static readonly Color OverlayText = Colors.White;
    private static Color Gray(byte n) => Color.FromRgb(n, n, n);
}
