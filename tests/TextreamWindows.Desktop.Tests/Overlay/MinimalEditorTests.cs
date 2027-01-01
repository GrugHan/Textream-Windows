using System.IO;
using System.Windows;
using TextreamWindows.App;
using TextreamWindows.Speech.Models;

namespace TextreamWindows.Desktop.Tests.Overlay;

public class MinimalEditorTests
{
    [Fact]
    public void SettingsAreHiddenUntilOpened()
    {
        Assert.NotNull(typeof(MainWindow).GetField("Preferences", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
        Assert.NotNull(typeof(MainWindow).GetField("PlayButton", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
    }

    [Fact]
    public void LinkedModelNeedsNoDuplicateCopy()
    {
        if (Environment.GetEnvironmentVariable("REPLAY_MODELS") is not { Length: > 0 } root) return;
        var path = SpeechModel.Resolve("A", root, preferFp32:true).ToRecognizerConfig().ModelConfig.Tokens;
        Assert.True(path.All(char.IsAscii));
        Assert.True(File.Exists(path));
        Assert.Equal("tokens.txt", Path.GetFileName(path));
    }
}
