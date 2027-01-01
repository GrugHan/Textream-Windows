using System.Windows;
using System.Windows.Media;
using TextreamWindows.App.Services;

namespace TextreamWindows.Desktop.Tests.Overlay;

public class BrandThemeTests
{
    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return error is null ? result : throw new InvalidOperationException("STA 執行緒裡出錯", error);
    }

    [Fact]
    public void NeutralBaseAndLogoAccent()
    {
        Assert.Equal(Hex("#f6f6f6"), BrandPalette.Light.Background);
        Assert.Equal(Hex("#202020"), BrandPalette.Light.TextPrimary);
        Assert.Equal(Hex("#606060"), BrandPalette.Light.TextSecondary);
        Assert.Equal(Hex("#667aff"), BrandPalette.Logo);
        Assert.Equal(Hex("#a3adff"), BrandPalette.Highlight);
        Assert.Equal(Hex("#504fc4"), BrandPalette.Light.Accent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOverridesRecolorBackgroundTextAccentAndThePrimaryButton(bool dark)
    {
        var palette = dark ? BrandPalette.Dark : BrandPalette.Light;
        var colors = OnSta(() =>
        {
            var d = ThemeService.BrandResources(dark);
            Color Brush(string key) => ((SolidColorBrush)d[key]).Color;
            return (Brush("ApplicationBackgroundBrush"), (Color)d["ApplicationBackgroundColor"], Brush("TextFillColorPrimaryBrush"),
                (Color)d["SystemAccentColor"], (Color)d["SystemAccentColorLight2"], (Color)d["SystemAccentColorDark1"],
                Brush("AccentButtonBackground"), Brush("AccentButtonBackgroundPointerOver"), Brush("AccentButtonForeground"));
        });

        Assert.Equal(palette.Background, colors.Item1);
        Assert.Equal(palette.Background, colors.Item2);
        Assert.Equal(palette.TextPrimary, colors.Item3);
        Assert.Equal(palette.Accent, colors.Item4);
        Assert.Equal(palette.Accent, dark ? colors.Item5 : colors.Item6); // 淺色主題的填色用 Dark1、深色主題用 Light2
        Assert.Equal(BrandPalette.Logo, colors.Item7);
        Assert.Equal(BrandPalette.Highlight, colors.Item8);
        Assert.Equal(Colors.Black, colors.Item9);
        Assert.True(Contrast(colors.Item7, colors.Item9) >= 4.5);
    }

    [Fact]
    public void TextIsReadableOnBothBackgrounds()
    {
        // WCAG AA：內文 4.5:1
        Assert.True(Contrast(BrandPalette.Light.TextSecondary, BrandPalette.Light.Background) >= 4.5);
        Assert.True(Contrast(BrandPalette.Dark.TextPrimary, BrandPalette.Dark.Background) >= 7);
        Assert.True(Contrast(BrandPalette.Dark.TextSecondary, BrandPalette.Dark.Background) >= 4.5);
        Assert.True(Contrast(BrandPalette.Light.Accent, BrandPalette.Light.Background) >= 4.5);
        Assert.True(Contrast(BrandPalette.Dark.Accent, BrandPalette.Dark.Background) >= 4.5);
        Assert.True(Contrast(BrandPalette.OverlayText, BrandPalette.OverlayBackground) >= 7);
        Assert.True(Contrast(BrandPalette.Highlight, BrandPalette.OverlayBackground) >= 7);
    }

    private static double Contrast(Color a, Color b)
    {
        static double Lum(Color c)
        {
            static double Ch(byte v)
            {
                var s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        var (l1, l2) = (Lum(a), Lum(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }
}
