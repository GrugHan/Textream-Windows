using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;
using TextreamWindows.App.Services;
using TextreamWindows.Core.Overlay;
using TextreamWindows.Core.Session;
using TextreamWindows.Core.Text;

namespace TextreamWindows.App.Overlay;

/// <summary>
/// 浮層的內容（計畫書第 5 階段步驟 2、3、6；2026-10-08 瓦基要求參考 Mac 版調整）：
/// <list type="bullet">
/// <item>上方：狀態（● 跟著你念、○ 等你開口、定速捲動）與經過時間。</item>
/// <item>中間：整篇講稿排成一長條往上平移（<see cref="ReadingScroll"/>），目前那行停在上方三分之一；
/// 讀過的變淡、目前要念的 2～4 個字高亮、沒讀的亮白。
/// 不做上下邊緣淡出：第一版有，還沒讀的第一行被淡出蓋成灰色，瓦基 2026-10-08 要拿掉，三種顏色就夠清楚。</item>
/// <item>下方：麥克風音量條（已读进度为蓝紫色）與 ✕ 結束鍵；頂端膠囊再加一條「可以拉」的提示線。</item>
/// <item>讀完：中間換成「✓ 讀完了」。</item>
/// </list>
/// 浮層一律深色（跟 Mac 版一樣），不跟系統深淺色；配色要套品牌色時讀 DESIGN.md（第 5 階段步驟 8）。
/// </summary>
public sealed class OverlayView : Border
{
    private const int MeterBars = 30;

    private static readonly Color Ink = Colors.White;
    private static readonly Brush AheadBrush = Frozen(Ink);

    private static readonly Brush ReadingBrush = Frozen(Color.FromRgb(0xFF, 0xD6, 0x0A));
    private static readonly Brush DoneBrush = Frozen(BrandPalette.Highlight);
    private static readonly Brush MutedBrush = Frozen(Color.FromArgb(0x8C, Ink.R, Ink.G, Ink.B)); // 約 55%
    private static readonly Brush MeterIdleBrush = Frozen(Color.FromArgb(0x33, Ink.R, Ink.G, Ink.B));

    private readonly TextBlock _text;
    private readonly ShapePath _shade = new() { IsHitTestVisible = false };
    private readonly TextBlock _highlightText;
    private readonly Border _marker;
    private string _lastHeard = "";
    private readonly Run _ahead = new() { Foreground = AheadBrush };
    private readonly TranslateTransform _shift = new();
    private readonly Canvas _viewport;
    private readonly TextBlock _status;
    private readonly TextBlock _elapsed;
    private readonly TextBlock _heard;
    private string _heardFull = "";
    private readonly Button _transport;
    private readonly LevelStrip _meter = new();
    private readonly TextBlock _escapeHint;
    private string _symbol = "";
    public event Action? TransportRequested;

    private readonly UIElement _reading;
    private readonly UIElement _done;
    private PromptScript? _prompt;
    private PromptDisplay? _display;
    private FollowMode _mode;
    private int _shownProgress = -1;
    private double _target;
    private int _currentStart;
    private int _currentEnd;
    private Point? _pressedAt;
    private int _wheelDelta;

    /// <param name="fontSize">講稿字級；沒給就用這種浮層的預設（瓦基 2026-10-08 起可在主視窗調）</param>
    public OverlayView(OverlayStyle style, double? fontSize = null)
    {
        Style = style;
        Background = Frozen(Colors.Black); // 不透明（瓦基 2026-10-08：不要半透明），閱讀前哨站的黑色
        CornerRadius = style switch
        {
            OverlayStyle.Capsule => new CornerRadius(0, 0, 26, 26), // 貼著螢幕頂端，像瀏海一樣只有下面兩個角是圓的
            OverlayStyle.Floating => new CornerRadius(16),
            _ => new CornerRadius(0),
        };
        Padding = style switch
        {
            OverlayStyle.Capsule => new Thickness(12, 4, 12, 4),
            OverlayStyle.Floating => new Thickness(16, 6, 16, 12),
            _ => new Thickness(120, 40, 120, 40),
        };
        var textSize = OverlayLayout.ClampFontSize(fontSize ?? OverlayLayout.DefaultFontSize(style));

        // 上方：狀態與經過時間
        _status = SmallText(HorizontalAlignment.Left);
        _elapsed = SmallText(HorizontalAlignment.Right);
        _elapsed.FontFamily = new FontFamily("Cascadia Mono, Consolas");
        var header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        header.Children.Add(_status);
        header.Children.Add(_elapsed);

        // 中間：講稿，整條往上平移
        _text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = textSize,
            LineHeight = textSize * 1.45,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = _shift,
        };
        var bg = Colors.Black;
        _shade.Fill = Frozen(Color.FromArgb(0xB2, bg.R, bg.G, bg.B));
        _shade.RenderTransform = _shift;
        _highlightText = new TextBlock
        {
            IsHitTestVisible = false, TextWrapping = _text.TextWrapping,
            FontFamily = _text.FontFamily, FontSize = _text.FontSize, LineHeight = _text.LineHeight,
            VerticalAlignment = VerticalAlignment.Top,
            Foreground = ReadingBrush
        };
        _marker = new Border
        {
            IsHitTestVisible = false, RenderTransform = _shift, Clip = Geometry.Empty,
            Background = Background, Child = _highlightText
        };
        _text.Inlines.Add(_ahead);
        // 放在 Canvas 上：高度不受浮層限制，整條講稿都排得出來，再用平移決定看哪一段。
        // （第一版放在 Grid 裡，超出浮層高度的部分被 WPF 裁掉，往上平移後只剩空白，2026-10-08 測試抓到）
        _viewport = new Canvas
        {
            ClipToBounds = true,
            Background = Brushes.Transparent,
            Children = { _text, _shade, _marker },
        };
        _viewport.SizeChanged += (_, e) =>
        {
            _marker.Width = _text.Width = e.NewSize.Width;
            _shownProgress = -1; // Recompute on the next progress update after a resize.
        };

        _text.SizeChanged += (_, _) => { if (_display is not null) ScrollToCurrent(); };
        var doneText = new TextBlock
        {
            Text = "✓ 读完了",
            Foreground = DoneBrush,
            FontSize = Math.Max(18, textSize * 0.9),
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // 讀完停在這裡，由瓦基自己選（2026-10-08）：重來＝從頭再念一次，結束＝回編輯器
        var again = PillButton("重来（Ctrl+Alt+L）"); // 瓦基 2026-10-08：讀完再按 Ctrl+Alt+L 就是重來
        again.Click += (_, _) => RestartRequested?.Invoke();
        var end = PillButton("结束（Esc）");
        end.Click += (_, _) => CloseRequested?.Invoke();
        // 頂端膠囊可能只有 100 高：字和鍵排成一列；其他浮層上下排
        var oneRow = style == OverlayStyle.Capsule;
        var choices = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = oneRow ? new Thickness(10, 0, 0, 0) : new Thickness(0, 12, 0, 0),
            Children = { again, end },
        };
        _done = new Grid
        {
            Visibility = Visibility.Collapsed,
            Children =
            {
                new StackPanel
                {
                    Orientation = oneRow ? Orientation.Horizontal : Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { doneText, choices },
                },
            },
        };
        _reading = _viewport;
        var middle = new Grid { Children = { _viewport, _done } };

        // 下方：音量條與 ✕
        var size = style == OverlayStyle.FullScreen ? 40 : 24;
        _transport = RoundButton(size,"停止收音","mic");
        _transport.Click += (_, _) => TransportRequested?.Invoke();
        var closeButton = RoundButton(size, "结束（Esc）", "close");
        closeButton.Click += (_, _) => CloseRequested?.Invoke();
        _escapeHint = SmallText(HorizontalAlignment.Right);
        _escapeHint.Text = "Esc";
        _escapeHint.Visibility = Visibility.Collapsed;
        _escapeHint.VerticalAlignment = VerticalAlignment.Center;
        var close = new StackPanel { Orientation = Orientation.Horizontal, Children = { _transport, _escapeHint, closeButton } };
        var meter = _meter;
        meter.Height = style == OverlayStyle.FullScreen ? 32 : 24;
        meter.Width = style switch {OverlayStyle.Capsule => 148, OverlayStyle.FullScreen => 240, _=>160};
        var preferred = meter.Width;
        SizeChanged += (_,_) =>
        {
            var available = ActualWidth-Padding.Left-Padding.Right;
            var compact = available < 180;
            foreach (var button in new[]{_transport,closeButton})
            {
                button.Margin = new Thickness(compact ? 2 : 6,0,0,0);
                button.Width = button.Height = compact ? 20 : size;
            }
            meter.Width = Math.Clamp(available - 2 * (compact ? 22 : size + 6) - 48, 10, preferred);
        };
        _heard = new TextBlock
        {
            FontSize = style == OverlayStyle.FullScreen ? 18 : 11,
            Foreground = MutedBrush,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 2, 0),
        };
        var heardBox = new Border { ClipToBounds = true, Child = _heard };
        heardBox.SizeChanged += (_, _) => ShowHeard();
        var footer = new Grid { Height = size, Margin = new Thickness(0, 4, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(meter, 0);
        Grid.SetColumn(heardBox, 1);
        Grid.SetColumn(close, 2);
        footer.Children.Add(meter);
        footer.Children.Add(heardBox);
        footer.Children.Add(close);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(header, 0);
        Grid.SetRow(middle, 1);
        Grid.SetRow(footer, 2);
        layout.Children.Add(header);
        layout.Children.Add(middle);
        layout.Children.Add(footer);
        if (style == OverlayStyle.Capsule)
        {
            // 下緣中間一條短線：提示這裡可以往下拉（Mac 版的 grabber）
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var grabber = new Rectangle { Width = 36, Height = 4, RadiusX = 2, RadiusY = 2, Fill = MeterIdleBrush, Margin = new Thickness(0, 4, 0, 0) };
            Grid.SetRow(grabber, 3);
            layout.Children.Add(grabber);
        }
        Child = layout;

        // 第 5.4 步：點任何一個字就從那裡開始、滾輪一格跳一行（往下是往後）
        _viewport.Cursor = Cursors.Hand;
        MouseLeftButtonDown += (_, e) => _pressedAt = e.GetPosition(this);
        MouseLeftButtonUp += (_, e) =>
        {
            var position = e.GetPosition(this);
            var wasClick = _pressedAt is { } pressed && (position - pressed).Length < ClickSlop;
            _pressedAt = null;
            if (wasClick && CharacterOffsetAt(position) is { } offset)
            {
                JumpRequested?.Invoke(offset);
            }
        };
        MouseWheel += (_, e) =>
        {
            _wheelDelta += e.Delta;
            var notches = _wheelDelta / Mouse.MouseWheelDeltaForOneLine;
            _wheelDelta -= notches * Mouse.MouseWheelDeltaForOneLine;
            if (notches != 0)
            {
                JumpRequested?.Invoke(LineJumpTarget(-notches));
            }
            e.Handled = true;
        };
    }

    public new OverlayStyle Style { get; }

    /// <summary>捲動要不要動畫（測試關掉，直接跳到位）。</summary>
    public bool AnimateScroll { get; set; } = true;

    /// <summary>最後一次捲動用的動作（測試看「跳越遠滑越久」）。</summary>
    public ScrollMotion? LastMotion { get; private set; }

    /// <summary>講稿往上捲了多少（DIP，捲動目標；測試看捲動有沒有跟著跳轉走）。</summary>
    public double ScrollOffset => _target;

    /// <summary>目前那一行（高亮那段）的頂端，從講稿最上面算（DIP）；還沒排版回 null。</summary>
    public double? CurrentLineTop => _display is null ? null : LineTop(CurrentRect());

    /// <summary>講稿位置 <paramref name="characterOffset"/> 那個字所在那一行的頂端，從講稿最上面算（DIP）；還沒排版回 null。</summary>
    public double? LineTopAt(int characterOffset) =>
        _display is null ? null : LineTop(CharacterRect(_display.ToDisplayOffset(characterOffset)));

    private static double? LineTop(Rect rect) => rect.IsEmpty ? null : rect.Top;

    /// <summary>目前那一行從哪個字量：高亮那段的第一個字，讀完了就是後面那段的開頭。</summary>
    private Rect CurrentRect() => CharacterRect(_currentStart);

    /// <summary>顯示文字位置 <paramref name="displayOffset"/> 那個字的框（整篇保持在同一个 Run 内）。</summary>
    private Rect CharacterRect(int displayOffset)
    {
        if (!_text.IsArrangeValid || !_text.IsMeasureValid) _text.UpdateLayout();
        if (displayOffset >= 0 && displayOffset < _ahead.Text.Length)
            return _ahead.ContentStart.GetPositionAtOffset(displayOffset, LogicalDirection.Forward)!.GetCharacterRect(LogicalDirection.Forward);
        return _ahead.ContentEnd.GetCharacterRect(LogicalDirection.Forward);
    }

    public string ElapsedText => _elapsed.Text;

    public string StatusText => _status.Text;

    /// <summary>講稿的字級。</summary>
    public double TextFontSize => _text.FontSize;

    /// <summary>浮層下方顯示的「剛剛聽到的話」（简体全文；畫面上放不下時只顯示最後一段）。</summary>
    public string HeardText => _heardFull;

    /// <summary>畫面上實際顯示的那一段（測試用）。</summary>
    public string HeardShownText => _heard.Text;

    /// <summary>顯示的那段整段放得下（測試用）。</summary>
    public bool HeardFits => TextWidth(_heard.Text) <= HeardRoom() + 0.5;

    /// <summary>中間那格扣掉左右留白，還有多寬可以放字。</summary>
    private double HeardRoom() =>
        ((_heard.Parent as FrameworkElement)?.ActualWidth ?? 0) - _heard.Margin.Left - _heard.Margin.Right;

    private double TextWidth(string text) =>
        new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(_heard.FontFamily, _heard.FontStyle, _heard.FontWeight, _heard.FontStretch),
            _heard.FontSize, _heard.Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;

    /// <summary>瓦基按了 ✕。</summary>
    public event Action? CloseRequested;

    public event Action? RestartRequested;

    /// <summary>瓦基點了某個字、或轉了滾輪：要跳去的講稿位置（文字元素）。</summary>
    public event Action<int>? JumpRequested;

    /// <summary>按下到放開移動不到這麼多（DIP）才算點一下；浮動視窗拖曳移動時不要誤跳。</summary>
    public const double ClickSlop = 4;

    public void Load(PromptScript prompt, FollowMode mode)
    {
        _prompt = prompt;
        _display = new PromptDisplay(prompt);
        _ahead.Text = _display.Text;
        _shade.Data = null;
        _marker.Clip = Geometry.Empty;
        _highlightText.Text = mode == FollowMode.WordTracking ? _display.Text : "";
        _lastHeard = _heardFull = _heard.Text = "";
        _mode = mode;
        _shownProgress = -1;
        _target = 0;
        _shift.BeginAnimation(TranslateTransform.YProperty, null);
        _shift.Y = 0;
        Update(new OverlayStatus(0, TimeSpan.Zero, 0, false));
    }

    private int _shownSeconds = -1;

    public void Update(OverlayStatus status)
    {
        var seconds = (int)status.Elapsed.TotalSeconds;
        if (_shownSeconds != seconds)
        {
            _shownSeconds = seconds;
            _elapsed.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        }
        _status.Text = status.IsPreparing ? "正在准备语音识别…" : status.IsPaused ? "❚❚ 暂停中" : _mode switch
        {
            FollowMode.WordTracking => status.IsSpeaking ? "● 正在跟读" : "○ 等待说话",
            FollowMode.VoiceActivated => status.IsSpeaking ? "● 滚动中" : "○ 等待说话",
            _ => "定速滚动",
        };
        UpdateTransport(status);
        _meter.Push(status.IsPaused || status.IsPreparing ? -1 : status.AudioLevel,
            _prompt is { CharacterCount:>0 } ? Math.Clamp(status.Progress/(double)_prompt.CharacterCount,0,1) : 0);
        _status.Visibility = status.IsPreparing || status.IsPaused ? Visibility.Visible : Visibility.Hidden;
        _elapsed.Visibility = status.IsPreparing && ActualWidth < 300 ? Visibility.Hidden : Visibility.Visible;
        if (_lastHeard != status.Heard)
        {
            _lastHeard = status.Heard;
            _heardFull = SimplifiedChinese.From(status.Heard);
            ShowHeard();
        }
        ShowProgress(status.Progress);
    }

    /// <summary>浮層上 <paramref name="point"/>（本元件座標）那個字的講稿位置；不在講稿區（狀態列、音量條）回 null。</summary>
    public int? CharacterOffsetAt(Point point)
    {
        if (_display is null)
        {
            return null;
        }
        var inViewport = TranslatePoint(point, _viewport);
        if (inViewport.X < 0 || inViewport.Y < 0 || inViewport.X > _viewport.ActualWidth || inViewport.Y > _viewport.ActualHeight)
        {
            return null;
        }
        var inText = TranslatePoint(point, _text);
        if (_text.GetPositionFromPoint(inText, snapToText: true) is not { } pointer || DisplayOffsetOf(pointer) is not { } offset)
        {
            return null;
        }
        // 點在字的右半邊時，位置會靠到字的後面（或下一行開頭）：退回被點的那個字
        var after = pointer.GetCharacterRect(LogicalDirection.Forward);
        if (offset > 0 && (after.IsEmpty || inText.X < after.Left || inText.Y < after.Top))
        {
            offset--;
        }
        return _display.ToCharacterOffset(offset);
    }

    /// <summary>
    /// 滾輪：從目前那一行往下（正）或往上（負）數 <paramref name="lines"/> 行，那一行開頭的講稿位置。
    /// 只算跳過去之後畫面上目前那一行真的換掉的行（2026-10-10 診斷紀錄抓到兩種跳不動）：
    /// 段落之間的空行換算成下一段的開頭、只有標註的行跳過去會被推到後面，落點都還在原來那一行，往上滾到段落開頭就一格也動不了；
    /// 行首的字是上一行延續過來的（「改｜變，」），跳到「變」之後高亮那段會往前補到上一行的「改」（<see cref="ReadingHighlight"/>），
    /// 畫面上那一行沒動、往下一行算回來又是「變」自己，往下滾卡住；所以落點選這一行裡高亮那段也從這一行開始的第一個字。
    /// </summary>
    public int LineJumpTarget(int lines)
    {
        if (_display is null || _prompt is null)
        {
            return 0;
        }
        var target = Math.Max(0, _shownProgress);
        var rect = CurrentRect();
        if (rect.IsEmpty || lines == 0)
        {
            return target;
        }
        var direction = Math.Sign(lines);
        var lineTop = rect.Top;
        var y = rect.Top + rect.Height / 2;
        // 不捲過最後一行：跳到結尾會被當成讀完
        var lastLine = _text.ActualHeight - _text.LineHeight / 2;
        for (var remaining = Math.Abs(lines); remaining > 0 && y <= lastLine;)
        {
            y += direction * _text.LineHeight;
            if (y < 0)
            {
                return 0;
            }
            if (_text.GetPositionFromPoint(new Point(0, Math.Min(y, lastLine)), snapToText: true) is not { } pointer
                || DisplayOffsetOf(pointer) is not { } offset)
            {
                continue;
            }
            var lineStart = _display.ToCharacterOffset(offset);
            if (LineTopAt(lineStart) is not { } top || !(direction < 0 ? top < lineTop - 0.5 : top > lineTop + 0.5))
            {
                continue;
            }
            if (FirstShownOnLine(lineStart, top) is { } shown)
            {
                target = shown;
                lineTop = top;
                remaining--;
            }
        }
        return target;
    }

    /// <summary>
    /// 從 <paramref name="from"/> 往後、還在頂端 <paramref name="top"/> 這一行上，第一個跳過去之後高亮那段也從這一行開始的字；沒有回 null。
    /// 只有標註的行（高亮那段不會停在標註上）、延續上一行的字都會被跳過。
    /// </summary>
    private int? FirstShownOnLine(int from, double top)
    {
        var words = _prompt!.Words;
        var i = 0;
        while (i < words.Count && words[i].CharacterRange.End <= from)
        {
            i++;
        }
        for (; i < words.Count; i++)
        {
            var start = Math.Max(from, words[i].CharacterRange.Start);
            if (LineTopAt(start) is not { } wordTop || Math.Abs(wordTop - top) > 0.5)
            {
                return null;
            }
            if (LineTopAt(ReadingHighlight.Range(_prompt, _display!, start).Start) is { } shownTop && Math.Abs(shownTop - top) <= 0.5)
            {
                return start;
            }
        }
        return null;
    }

    /// <summary>TextBlock 裡的位置 → 顯示文字的位置（三段 Run：讀過、高亮、還沒讀）。</summary>
    private int? DisplayOffsetOf(TextPointer pointer)
    {
        if (pointer.CompareTo(_ahead.ContentStart) <= 0) return 0;
        if (pointer.CompareTo(_ahead.ContentEnd) >= 0) return _ahead.Text.Length;
        return _ahead.ContentStart.GetOffsetToPosition(pointer);
    }

    public void ShowDone()
    {
        _transport.Visibility = Visibility.Collapsed;
        _escapeHint.Visibility = Visibility.Visible;
        _reading.Visibility = Visibility.Collapsed;
        _done.Visibility = Visibility.Visible;
    }

    /// <summary>高亮位置（講稿的文字元素位置）變了才重排文字、重算捲動。</summary>
    private void ShowProgress(int progress)
    {
        if (_display is null || _prompt is null || progress == _shownProgress)
        {
            return;
        }
        _shownProgress = progress;

        var highlight = ReadingHighlight.Range(_prompt, _display, progress);
        _currentStart = _display.ToDisplayOffset(highlight.Start);
        _currentEnd = _display.ToDisplayOffset(highlight.End);
        ScrollToCurrent();
    }

    private void ScrollToCurrent()
    {
        var viewportHeight = _viewport.ActualHeight;
        if (viewportHeight <= 0)
        {
            return; // 還沒排版（剛開），下一次更新再捲
        }
        var rect = CurrentRect();
        if (rect.IsEmpty)
        {
            return;
        }


        // Both text layers are laid out once. Moving the clip changes only the
        // color of the current span, even when it wraps to another line.
        if (_mode == FollowMode.WordTracking)
        {
            double x = Math.Clamp(rect.Left, 0, _text.ActualWidth);
            double top = Math.Max(0, rect.Top);
            var g = new GeometryGroup { FillRule = FillRule.Nonzero };
            if (top > 0) g.Children.Add(new RectangleGeometry(new Rect(0, Math.Max(0, top - viewportHeight), _text.ActualWidth, Math.Min(top, viewportHeight))));
            if (x > 0) g.Children.Add(new RectangleGeometry(new Rect(0, top, x, rect.Height)));
            g.Freeze();
            _shade.Data = g;
            var clip = new GeometryGroup { FillRule = FillRule.Nonzero };
            if (_currentEnd > _currentStart)
            {
                var edge = _ahead.ContentStart.GetPositionAtOffset(_currentEnd, LogicalDirection.Backward);
                var last = edge?.GetCharacterRect(LogicalDirection.Backward) ?? Rect.Empty;
                if (!last.IsEmpty)
                {
                    var wrap = last.Top > top + 1;
                    var right = wrap ? _text.ActualWidth : last.Right;
                    clip.Children.Add(new RectangleGeometry(new Rect(x, top, Math.Max(0, right - x), rect.Height)));
                    if (wrap)
                        clip.Children.Add(new RectangleGeometry(new Rect(0, last.Top, Math.Max(0, last.Right), last.Height)));
                    if (last.Top > rect.Bottom + 1)
                        clip.Children.Add(new RectangleGeometry(new Rect(0, rect.Bottom, _text.ActualWidth, last.Top - rect.Bottom)));
                }
            }
            clip.Freeze();
            _marker.Clip = clip;
        }
        var lineTop = rect.Top;
        if (_mode != FollowMode.WordTracking && _text.ActualWidth > 0)
        {
            lineTop += rect.Height * Math.Clamp(rect.Left / _text.ActualWidth, 0, 1);
        }
        var target = ReadingScroll.Target(lineTop, viewportHeight);
        if (Math.Abs(target - _target) < 0.5)
        {
            return;
        }
        var motion = ReadingScroll.Motion(target - _target, rect.Height, _mode);
        LastMotion = motion;
        _target = target;
        if (!AnimateScroll || _mode == FollowMode.WordTracking)
        {
            _shift.BeginAnimation(TranslateTransform.YProperty, null);
            _shift.Y = -target;
            return;
        }
        var animation = new DoubleAnimation(-target, TimeSpan.FromSeconds(motion.Seconds))
        {
            EasingFunction = motion.EaseOut ? new CubicEase { EasingMode = EasingMode.EaseOut } : null,
        };
        _shift.BeginAnimation(TranslateTransform.YProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>放不下時只留最後幾個字（最新講的在右邊），前面補「…」；照實際字寬算，中英文都剛好放滿。</summary>
    private void ShowHeard()
    {
        var room = HeardRoom();
        if (room <= 0) { _heard.Text = ""; return; }
        var tail = _heardFull;
        var keep = Style == OverlayStyle.FullScreen ? 5 : 3;
        if (tail.Count(char.IsWhiteSpace) >= keep)
        {
            var words = tail.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if (words.Length>keep && words.All(x=>x.All(c=>c<128)))
                tail = string.Join(" ",words.TakeLast(keep));
        }
        if (TextWidth(tail) <= room)
        {
            _heard.Text = tail;
            return;
        }
        var elements = TextElements.Split(tail);
        var start = 0;
        var high = elements.Length;
        while (start < high)
        {
            var mid = (start + high) / 2;
            if (TextWidth("…" + string.Concat(elements[mid..])) <= room) high = mid;
            else start = mid + 1;
        }
        _heard.Text = TextWidth("…") > room ? "" : "…" + string.Concat(elements[start..]);
    }

    public void Navigate(int direction)
    {
        if (_prompt is null || _display is null) return;
        var target = direction switch
        {
            0 => 0,
            1 => SentenceNavigation.Previous(_prompt,_display,Math.Max(0,_shownProgress)),
            _ => LineJumpTarget(-Math.Max(1,(int)(_viewport.ActualHeight / _text.LineHeight)))
        };
        JumpRequested?.Invoke(target);
    }

    // A single drawing avoids invalidating the layout of the script on each audio sample.
    private sealed class LevelStrip : FrameworkElement
    {
        private readonly double[] _bars = new double[MeterBars];
        private int _lit;
        private int _activeSamples;
        public static readonly Brush ActiveBrush = Frozen(BrandPalette.Logo);
        private static readonly Brush Off = Frozen(Color.FromArgb(65,255,255,255));
        public void Push(float rms,double fraction)
        {
            var lit = (int)(fraction * (MeterBars - 1));
            // Static baseline at rest. Only incoming samples change the heights.
            var level = rms <= .002f ? 0 : Math.Min(1, Math.Sqrt((rms - .002) * 8));
            if (_activeSamples == 0 && level == 0 && lit == _lit) return;
            if (rms < 0)
            {
                Array.Clear(_bars);
                _activeSamples = 0;
            }
            else
            {
                Array.Copy(_bars, 1, _bars, 0, MeterBars - 1);
                _bars[^1] = level;
                _activeSamples = level > 0 ? MeterBars : Math.Max(0, _activeSamples - 1);
            }
            _lit = lit;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth<=0) return;
            var step = Math.Min(5, ActualWidth / MeterBars);
            var width = Math.Min(3,step*.68);
            var x = (ActualWidth - step*(MeterBars-1) - width)/2;
            for (var i=0; i<MeterBars; ++i)
            {
                var h = 5 + (Math.Min(28, ActualHeight) - 5) * _bars[i];
                dc.DrawRoundedRectangle(i<=_lit?ActiveBrush:Off,null,new Rect(x+i*step,(ActualHeight-h)/2,width,h),1.5,1.5);
            }
        }
    }

    private void UpdateTransport(OverlayStatus status)
    {
        var classic = _mode == FollowMode.Classic;
        var symbol = status.IsPreparing ? "wait" : classic ? status.IsPaused?"play":"pause" : status.IsPaused?"muted":"mic";
        if (_symbol == symbol) return;
        _symbol = symbol;
        _transport.Content = Icon(symbol,_transport.Width, !status.IsPaused && !status.IsPreparing);
        _transport.ToolTip = status.IsPreparing ? "取消收音准备" : classic ? status.IsPaused?"继续滚动":"暂停滚动" : status.IsPaused?"恢复收音":"停止收音";
        System.Windows.Automation.AutomationProperties.SetName(_transport,(string)_transport.ToolTip);
    }

    private static ShapePath Icon(string symbol,double size,bool lit=false)
    {
        var path = symbol switch
        {
            "pause" => "M3,1 H7 V15 H3 Z M10,1 H14 V15 H10 Z",
            "play" => "M3,1 L15,8 L3,15 Z",
            "close" => "M1,2.5 L2.5,1 L8,6.5 L13.5,1 L15,2.5 L9.5,8 L15,13.5 L13.5,15 L8,9.5 L2.5,15 L1,13.5 L6.5,8 Z",
            "wait" => "M0,6 H3 V9 H0 Z M6,6 H9 V9 H6 Z M12,6 H15 V9 H12 Z",
            "muted" => "M1,0 L16,15 L15,16 L0,1 Z M6,2 Q7,-1 10,1 Q11,2 11,7 Z M2,7 H4 Q4,12 10,11 L12,13 H9 V15 H11 V16 H5 V15 H7 V13 Q2,12 2,7",
            _ => "M5,3 A3,3 0 0 1 11,3 V8 A3,3 0 0 1 5,8 Z M2,7 H3.8 V8 A4.2,4.2 0 0 0 12.2,8 V7 H14 V8 A6,6 0 0 1 9,14 V15 H11 V16 H5 V15 H7 V14 A6,6 0 0 1 2,8 Z"
        };
        return new ShapePath { Data=Geometry.Parse(path), Fill=lit?LevelStrip.ActiveBrush:Frozen(Color.FromArgb(195,255,255,255)),
            Width=size*.45, Height=size*.45, Stretch=Stretch.Uniform, IsHitTestVisible=false };
    }

    private static Button RoundButton(double size,string tip,string symbol)
    {
        var circle=new FrameworkElementFactory(typeof(Border));
        circle.SetValue(Border.CornerRadiusProperty,new CornerRadius(size/2));
        circle.SetValue(Border.BackgroundProperty,Frozen(Color.FromArgb(38,255,255,255)));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
        circle.AppendChild(content);
        var button = new Button { Width=size, Height=size, MinWidth=0, MinHeight=0, Padding=new Thickness(0),
            Margin=new Thickness(6,0,0,0), Cursor=Cursors.Hand, ToolTip=tip, Focusable=false,
            Content=Icon(symbol,size), Template=new ControlTemplate(typeof(Button)){VisualTree=circle} };
        System.Windows.Automation.AutomationProperties.SetName(button,tip);
        return button;
    }

    private static TextBlock SmallText(HorizontalAlignment alignment) => new()
    {
        FontSize = 12,
        Foreground = MutedBrush,
        HorizontalAlignment = alignment,
        FontFamily = new FontFamily("Microsoft YaHei UI"),
    };

    /// <summary>「讀完了」底下的膠囊鈕：淡白底、白字。</summary>
    private static Button PillButton(string text)
    {
        var pill = new FrameworkElementFactory(typeof(Border));
        pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        pill.SetValue(Border.BackgroundProperty, Frozen(Color.FromArgb(0x26, Ink.R, Ink.G, Ink.B)));
        pill.SetValue(Border.PaddingProperty, new Thickness(16, 5, 16, 5));
        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        pill.AppendChild(label);
        return new Button
        {
            Content = text,
            Foreground = AheadBrush,
            FontSize = 14,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            Margin = new Thickness(6, 0, 6, 0),
            Cursor = Cursors.Hand,
            Focusable = false,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = pill },
        };
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
