using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using TextreamWindows.App.Overlay;
using TextreamWindows.App.Services;
using TextreamWindows.Core.Overlay;
using TextreamWindows.Core.Session;
using TextreamWindows.Core.Text;

namespace TextreamWindows.Desktop.Tests.Overlay;

/// <summary>
/// 第 5.4 步碰到 Win32 的部分：錄影時隱藏、全域快捷鍵。只建視窗代碼（EnsureHandle），不把視窗顯示出來。
/// 用真的錄影畫面驗「看不到」是第 6.1 步（計畫書第 7.5 節的洋紅色測試）。
/// </summary>
public class OverlayWindowTests
{
    private const uint WdaNone = 0x0;
    private const uint WdaExcludeFromCapture = 0x11;
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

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
        if (error is not null)
        {
            throw new InvalidOperationException("STA 執行緒裡出錯", error);
        }
        return result;
    }

    [Theory]
    [InlineData(true, WdaExcludeFromCapture)]
    [InlineData(false, WdaNone)]
    public void TheOverlayIsExcludedFromScreenCaptureWhenAsked(bool hide, uint expected)
    {
        var affinity = OnSta(() =>
        {
            var window = new OverlayWindow(OverlayStyle.Floating, new ScreenRect(-5000, -5000, 300, 200), new PromptScript("我讀書"), FollowMode.Classic, 28)
            {
                HideFromCapture = hide,
            };
            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            Assert.True(GetWindowDisplayAffinity(hwnd, out var value));
            ((IOverlay)window).Close();
            return value;
        });

        Assert.Equal(expected, affinity);
    }

    [Theory]
    [InlineData(OverlayStyle.Capsule)]
    [InlineData(OverlayStyle.Floating)]
    [InlineData(OverlayStyle.FullScreen)]
    public void CaptureSettingSurvivesLayoutAndResize(OverlayStyle style)
    {
        OnSta(() =>
        {
            var window = new OverlayWindow(style, new ScreenRect(-5000, -5000, 450, 160),
                new PromptScript("试读这句话。"), FollowMode.WordTracking, 22)
                { HideFromCapture = true, ShowActivated = false, Topmost = false };
            try
            {
                window.Show();
                window.Width = 500;
                window.UpdateLayout();
                var hwnd = new WindowInteropHelper(window).Handle;
                Assert.True(GetWindowDisplayAffinity(hwnd, out var value));
                Assert.Equal(WdaExcludeFromCapture, value);
            }
            finally { ((IOverlay)window).Close(); }
            return true;
        });
    }

    [Fact]
    public void InlineLabelMenuCommitsAndCancelsWithoutDiskDialog()
    {
        if (Environment.GetEnvironmentVariable("TEXTREAM_LABEL_TEST") != "1") return;
        OnSta(() =>
        {
            var app = new TextreamWindows.App.App();
            app.InitializeComponent();
            var window = new TextreamWindows.App.MainWindow();
            var vm = (TextreamWindows.App.ViewModels.MainViewModel)window.DataContext;
            var originalText = vm.ScriptText;
            var files = (System.Windows.Controls.Button)window.FindName("FilesButton");
            var input = (System.Windows.Controls.TextBox)window.FindName("NameInput");
            var menu = files.ContextMenu!;
            var rename = menu.Items.OfType<System.Windows.Controls.MenuItem>()
                .Single(item => item.Header.ToString() == "重命名…");
            window.Left = -4600;
            window.Top = -4600;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Show();
            try
            {
                var source = PresentationSource.FromVisual(window)!;
                // Use only synthetic data in images, even if the app recalled a private draft.
                if (Environment.GetEnvironmentVariable("TEXTREAM_SNAPSHOT_DIR") is {Length: > 0} dir)
                {
                    vm.ScriptText = "如果只给你三十秒，怎么把一件事说清楚？\r\n\r\n先说结论，再讲一个亲身经历的例子。\r\n留一点停顿，让听众有时间想象那个画面。\r\n\r\n最后，把最想让大家记住的那句话，再说一遍。";
                    vm.Rename("三十秒讲清一件事");
                    vm.CaretIndex = 0;
                    vm.SelectedMicrophone = null;
                    window.Height = 690;
                    var page = (FrameworkElement)window.FindName("Page");
                    var prefs = (FrameworkElement)window.FindName("Preferences");
                    var writer = typeof(TextreamWindows.App.App).Assembly.GetType("TextreamWindows.App.SnapshotWriter")!.GetMethod("Save")!;
                    void Capture(string name)
                    {
                        window.UpdateLayout();
                        writer.Invoke(null, new object[] {window, System.IO.Path.Combine(dir, name + ".png")});
                    }
                    foreach (var theme in new [] { TextreamWindows.Core.Settings.AppTheme.Light, TextreamWindows.Core.Settings.AppTheme.Dark })
                    {
                        vm.Theme = theme;
                        page.Visibility = Visibility.Visible;
                        prefs.Visibility = Visibility.Collapsed;
                        Capture("editor-" + theme);
                        var play = (System.Windows.Controls.Button)window.FindName("PlayButton");
                        Assert.Equal(44, play.ActualWidth);
                        Assert.Equal(44, play.ActualHeight);
                        page.Visibility = Visibility.Collapsed;
                        prefs.Visibility = Visibility.Visible;
                        vm.Mode = FollowMode.WordTracking;
                        vm.OverlayStyle = OverlayStyle.Floating;
                        Capture("prefs-" + theme);
                        var done = ((System.Windows.Controls.Grid)prefs).Children
                            .OfType<System.Windows.Controls.DockPanel>()
                            .SelectMany(panel => panel.Children.OfType<System.Windows.Controls.Button>())
                            .Single(button => Equals(button.Content, "完成"));
                        Assert.Equal(System.Windows.Media.Colors.White,
                            Assert.IsType<System.Windows.Media.SolidColorBrush>(done.Foreground).Color);
                        vm.Mode = FollowMode.Classic;
                        vm.OverlayStyle = OverlayStyle.Capsule;
                        Capture("classic-" + theme);
                        var scroll = (System.Windows.Controls.ScrollViewer)window.FindName("PrefsScroll");
                        var slider = ((System.Windows.Controls.Panel)scroll.Content).Children
                            .OfType<System.Windows.Controls.DockPanel>().Where(x => x.IsVisible)
                            .SelectMany(x => x.Children.OfType<System.Windows.Controls.DockPanel>())
                            .SelectMany(x => x.Children.OfType<System.Windows.Controls.Slider>()).First();
                        var track = (System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track", slider);
                        Assert.Equal(slider.Value, track.Value);
                        Assert.Equal(slider.Maximum, track.Maximum);
                        Assert.Equal(slider.Minimum, track.Minimum);
                        var value = slider.Value;
                        slider.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty, value == 2 ? 3d : 2d);
                        Assert.Equal(slider.Value, vm.ScrollSpeed);
                        slider.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty, value);
                    }
                    prefs.Visibility = Visibility.Collapsed;
                    page.Visibility = Visibility.Visible;
                    vm.ScriptText = "";
                }
                foreach(var key in new[] {Key.Enter,Key.Escape})
                {
                    rename.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                    window.UpdateLayout();
                    Assert.True(input.IsVisible);
                    input.Text = key == Key.Enter ? "第七期口播" : "取消";
                    var args = new KeyEventArgs(Keyboard.PrimaryDevice,source,0,key)
                        { RoutedEvent = Keyboard.KeyDownEvent };
                    input.RaiseEvent(args);
                    window.UpdateLayout();
                    Assert.Equal("第七期口播",vm.FileLabel);
                    Assert.True(files.IsVisible && !input.IsVisible);
                    Assert.Equal("Textream-Windows",window.Title);
                }
            }
            finally { vm.ScriptText = originalText; window.Close(); }
            return true;
        });
    }

    [Fact]
    public void AHotkeyMessageRunsItsAction()
    {
        // 用一組不會跟正式快捷鍵（Ctrl+Alt+L、↑、↓）撞到的組合：瓦基的 Textream 開著時測試也能跑
        var (registered, pressed, second) = OnSta(() =>
        {
            var window = new Window();
            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            var count = 0;
            using var hotkeys = new GlobalHotkeys(window);
            var ok = hotkeys.Add(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F24, () => count++);

            SendMessage(hwnd, WmHotkey, (IntPtr)hotkeys.IdOf(Key.F24), IntPtr.Zero);

            // 同一組合再註冊一次（像是開了兩個 Textream）：回 false，不丟例外
            var other = new Window();
            new WindowInteropHelper(other).EnsureHandle();
            using var again = new GlobalHotkeys(other);
            var duplicate = again.Add(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F24, () => { });
            other.Close();
            window.Close();
            return (ok, count, duplicate);
        });

        Assert.True(registered);
        Assert.Equal(1, pressed);
        Assert.False(second);
    }

    [Fact]
    public void ARemovedHotkeyIsReleasedForOthers()
    {
        // Esc 只在浮層開著時註冊，關掉就要還給別的程式（瓦基 2026-10-08）
        var (removed, takenByOther, removedTwice) = OnSta(() =>
        {
            var window = new Window();
            new WindowInteropHelper(window).EnsureHandle();
            using var hotkeys = new GlobalHotkeys(window);
            hotkeys.Add(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F23, () => { });

            var ok = hotkeys.Remove(Key.F23);
            var other = new Window();
            new WindowInteropHelper(other).EnsureHandle();
            using var again = new GlobalHotkeys(other);
            var taken = again.Add(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F23, () => { });
            var twice = hotkeys.Remove(Key.F23); // 沒註冊的鍵：回 false，不丟例外
            other.Close();
            window.Close();
            return (ok, taken, twice);
        });

        Assert.True(removed);
        Assert.True(takenByOther);
        Assert.False(removedTwice);
    }
}
