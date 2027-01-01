using System.Runtime.InteropServices;

namespace TextreamWindows.App.Overlay;

/// <summary>仅将浮层识别结果显示为简体，保留原稿及匹配输入。</summary>
public static class SimplifiedChinese
{
    private const uint LcmapSimplifiedChinese = 0x02000000;

    public static string From(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }
        var buffer = new char[text.Length];
        var written = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, text, text.Length, buffer, buffer.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return written > 0 ? new string(buffer, 0, written).Replace('後', '后') : text; // 轉不了就照原樣顯示
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(
        string localeName, uint mapFlags, string source, int sourceLength, [Out] char[] destination, int destinationLength,
        IntPtr versionInformation, IntPtr reserved, IntPtr sortHandle);
}
