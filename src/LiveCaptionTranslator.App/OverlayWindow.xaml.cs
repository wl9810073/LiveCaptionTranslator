using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.App;

/// <summary>
/// Borderless subtitle card. It is interactive now: drag its body, resize from any edge
/// or corner, open the gear options popup, or exit with X. Each translated sentence is
/// one wrapped paragraph in a scrollable history; taller windows reveal earlier lines.
/// </summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExLayered = 0x00080000L;
    private const int MaximumHistoryLines = 50;

    private AppSettings _settings;
    private Popup _optionsPopup;
    private RadioButton _onlineRadio = null!;
    private RadioButton _localRadio = null!;
    private ComboBox _languageCombo = null!;
    private Slider _fontSizeSlider = null!;
    private Slider _opacitySlider = null!;
    private TextBlock _fontSizeValueText = null!;
    private TextBlock _opacityValueText = null!;
    private TextBlock? _activeLine;
    private bool _updatingControls = true;
    private bool _geometryInitialized;
    private bool _allowClose;
    private bool _closingOptionsFromCode;
    private bool _popupClosedByGearPress;

    public OverlayWindow(AppSettings settings)
    {
        _settings = settings.Normalize();
        InitializeComponent();

        _optionsPopup = BuildOptionsPopup();
        _optionsPopup.PlacementTarget = GearButton;
        _optionsPopup.Placement = PlacementMode.Bottom;
        _optionsPopup.HorizontalOffset = -200;
        _optionsPopup.VerticalOffset = 4;
        _optionsPopup.Closed += (_, _) =>
        {
            // StaysOpen=false closes on mouse-down before Click fires. Remember that this
            // close came from the gear so the following Click closes instead of reopening.
            _popupClosedByGearPress = !_closingOptionsFromCode
                && GearButton.IsMouseOver
                && Mouse.LeftButton == MouseButtonState.Pressed;
            _closingOptionsFromCode = false;
        };
        GearButton.MouseEnter += (_, _) =>
        {
            if (Mouse.LeftButton == MouseButtonState.Released)
            {
                _popupClosedByGearPress = false;
            }
        };

        RestoreInitialGeometry(_settings);
        ApplyAppearance(_settings);
        SyncControlsFromSettings();
        _updatingControls = false;
        _geometryInitialized = true;

        Panel.MouseLeftButtonDown += OnPanelMouseLeftButtonDown;
        SourceInitialized += (_, _) => ApplyInteractiveTopmostStyle();
        SizeChanged += (_, _) => ScrollToEndNow();
        Loaded += (_, _) => ScrollToEndNow();
        Closing += OnWindowClosing;
        AddResizeThumbs();
    }

    public event Action<AppSettings>? SettingsChanged;

    public event Action? ExitRequested;

    public event Action? ClearScreenRequested;

    /// <summary>Show the empty waiting window (Live Captions is on but has no text yet).</summary>
    public void ShowWaiting()
    {
        EnsureShown();

        if (HistoryPanel.Children.Count == 0)
        {
            PlaceholderText.Visibility = Visibility.Visible;
        }

        ScrollToEndDeferred();
    }

    public void SetLocalModelLoading(bool loading)
    {
        PlaceholderText.Text = loading ? "正在加载本地模型…" : "等待字幕…";
    }

    public void HideOverlay()
    {
        CloseOptionsPopup();
        if (IsVisible)
        {
            Hide();
        }
    }

    public void ClearHistory()
    {
        HistoryPanel.Children.Clear();
        _activeLine = null;
        PlaceholderText.Visibility = Visibility.Visible;
        ScrollToEndDeferred();
    }

    /// <summary>Start a new streaming translation entry, shown first as a dim ellipsis.</summary>
    public void BeginTranslation()
    {
        EnsureShown();
        PlaceholderText.Visibility = Visibility.Collapsed;
        _activeLine = CreateHistoryLine("…");
        _activeLine.Opacity = 0.55;
        HistoryPanel.Children.Add(_activeLine);
        TrimHistory();
        ScrollToEndDeferred();
    }

    public void UpdateStreaming(string accumulatedText)
    {
        if (_activeLine is null)
        {
            BeginTranslation();
        }

        _activeLine!.Text = accumulatedText;
        _activeLine.Opacity = 1;
        ScrollToEndDeferred();
    }

    public void CompleteTranslation(string text)
    {
        if (_activeLine is null)
        {
            BeginTranslation();
        }

        _activeLine!.Text = text;
        _activeLine.Opacity = 1;
        _activeLine = null;
        ScrollToEndDeferred();
    }

    public void CancelTranslation()
    {
        if (_activeLine is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_activeLine.Text) || _activeLine.Text == "…")
        {
            HistoryPanel.Children.Remove(_activeLine);
        }

        _activeLine = null;
        if (HistoryPanel.Children.Count == 0)
        {
            PlaceholderText.Visibility = Visibility.Visible;
        }

        ScrollToEndDeferred();
    }

    /// <summary>Called by the app only when it is really shutting down.</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    private void EnsureShown()
    {
        if (!IsVisible)
        {
            Show();
        }
    }

    private TextBlock CreateHistoryLine(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = _settings.TranslationFontSize,
            LineHeight = Math.Round(_settings.TranslationFontSize * 1.48),
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(248, 248, 248)),
            Margin = new Thickness(0, 0, 0, 5),
            IsHitTestVisible = false,
        };
    }

    private void TrimHistory()
    {
        while (HistoryPanel.Children.Count > MaximumHistoryLines)
        {
            if (ReferenceEquals(HistoryPanel.Children[0], _activeLine))
            {
                break;
            }

            HistoryPanel.Children.RemoveAt(0);
        }
    }

    private void ScrollToEndNow()
    {
        HistoryScroll.UpdateLayout();
        HistoryScroll.ScrollToEnd();
    }

    private void ScrollToEndDeferred()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ScrollToEndNow));
    }

    private void OnPanelMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (_optionsPopup.IsOpen)
        {
            return;
        }

        try
        {
            DragMove();
            EmitSettings();
        }
        catch (InvalidOperationException)
        {
            // Synthetic input can deliver a mouse-down without the physical button still held.
        }
    }

    private void OnGearClicked(object sender, RoutedEventArgs e)
    {
        if (_optionsPopup.IsOpen)
        {
            CloseOptionsPopup();
            return;
        }

        if (_popupClosedByGearPress)
        {
            _popupClosedByGearPress = false;
            return;
        }

        SyncControlsFromSettings();
        _optionsPopup.IsOpen = true;
    }

    private void CloseOptionsPopup()
    {
        if (!_optionsPopup.IsOpen)
        {
            _popupClosedByGearPress = false;
            return;
        }

        _closingOptionsFromCode = true;
        _optionsPopup.IsOpen = false;
        _popupClosedByGearPress = false;
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e)
    {
        ExitRequested?.Invoke();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        ExitRequested?.Invoke();
    }

    private void RestoreInitialGeometry(AppSettings settings)
    {
        Width = settings.OverlayWidth;
        Height = settings.OverlayHeight;

        if (settings.OverlayLeft is double left
            && settings.OverlayTop is double top
            && IsReachableOnVirtualScreen(left, top, Width, Height))
        {
            Left = left;
            Top = top;
        }
        else
        {
            SetDefaultGeometry();
        }
    }

    private void SetDefaultGeometry()
    {
        Width = AppSettings.DefaultWidth;
        Height = AppSettings.DefaultHeight;
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + (workArea.Width - Width) / 2;
        Top = workArea.Bottom - Height - AppSettings.DefaultBottomMargin;
        if (Top < workArea.Top)
        {
            Top = workArea.Top;
        }
    }

    private static bool IsReachableOnVirtualScreen(double left, double top, double width, double height)
    {
        var right = left + width;
        var bottom = top + height;
        var screenLeft = SystemParameters.VirtualScreenLeft;
        var screenTop = SystemParameters.VirtualScreenTop;
        var screenRight = screenLeft + SystemParameters.VirtualScreenWidth;
        var screenBottom = screenTop + SystemParameters.VirtualScreenHeight;
        var overlapX = Math.Min(right, screenRight) - Math.Max(left, screenLeft);
        var overlapY = Math.Min(bottom, screenBottom) - Math.Max(top, screenTop);
        return overlapX >= Math.Min(80, width) && overlapY >= Math.Min(40, height);
    }

    private void ApplyAppearance(AppSettings settings)
    {
        var alpha = (byte)Math.Round(settings.BackgroundOpacity * 255);
        var panelBrush = new SolidColorBrush(Color.FromArgb(alpha, 15, 20, 27));
        panelBrush.Freeze();
        Panel.Background = panelBrush;

        foreach (var line in HistoryPanel.Children.OfType<TextBlock>())
        {
            line.FontSize = settings.TranslationFontSize;
            line.LineHeight = Math.Round(settings.TranslationFontSize * 1.48);
        }

        PlaceholderText.FontSize = Math.Max(16, Math.Round(settings.TranslationFontSize * 0.7));
    }

    private void EmitSettings()
    {
        if (!_geometryInitialized)
        {
            return;
        }

        _settings = (_settings with
        {
            OverlayLeft = Math.Round(Left),
            OverlayTop = Math.Round(Top),
            OverlayWidth = Math.Round(Width),
            OverlayHeight = Math.Round(Height),
        }).Normalize();
        SettingsChanged?.Invoke(_settings);
    }

    private void UpdateAppearanceFromControls()
    {
        if (_updatingControls)
        {
            return;
        }

        var backend = _localRadio.IsChecked == true ? TranslationBackend.Local : TranslationBackend.Online;
        var languageIndex = _languageCombo.SelectedIndex;
        var language = languageIndex >= 0 && languageIndex < SourceLanguageCatalog.All.Count
            ? SourceLanguageCatalog.All[languageIndex]
            : SourceLanguage.English;
        var updated = (_settings with
        {
            TranslationBackend = backend,
            SourceLanguage = language,
            TranslationFontSize = Math.Round(_fontSizeSlider.Value),
            BackgroundOpacity = Math.Round(_opacitySlider.Value) / 100.0,
        }).Normalize();

        UpdateValueLabels();
        if (updated == _settings)
        {
            return;
        }

        _settings = updated;
        ApplyAppearance(_settings);
        EmitSettings();
    }

    private void SyncControlsFromSettings()
    {
        var previousUpdating = _updatingControls;
        _updatingControls = true;
        _fontSizeSlider.Value = _settings.TranslationFontSize;
        _opacitySlider.Value = _settings.BackgroundOpacity * 100;
        _onlineRadio.IsChecked = _settings.TranslationBackend == TranslationBackend.Online;
        _localRadio.IsChecked = _settings.TranslationBackend == TranslationBackend.Local;
        _languageCombo.SelectedIndex = Math.Max(
            0,
            SourceLanguageCatalog.All.ToList().IndexOf(_settings.SourceLanguage));
        UpdateValueLabels();
        _updatingControls = previousUpdating;
    }

    private void UpdateValueLabels()
    {
        _fontSizeValueText.Text = Math.Round(_fontSizeSlider.Value).ToString("0");
        _opacityValueText.Text = Math.Round(_opacitySlider.Value).ToString("0") + "%";
    }

    private Popup BuildOptionsPopup()
    {
        var foreground = new SolidColorBrush(Color.FromRgb(240, 242, 245));
        var muted = new SolidColorBrush(Color.FromRgb(170, 178, 190));
        var stack = new StackPanel { Margin = new Thickness(16) };

        TextBlock AddText(string text, double size, bool bold = false, double top = 0, Brush? brush = null)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = brush ?? foreground,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, top, 0, 5),
            };
            stack.Children.Add(block);
            return block;
        }

        (Slider Slider, TextBlock ValueText) AddSliderRow(
            string title,
            string automationId,
            double minimum,
            double maximum,
            double initial,
            double top,
            double valueWidth)
        {
            AddText(title, 14, true, top);
            var row = new DockPanel();
            var slider = new Slider
            {
                Minimum = minimum,
                Maximum = maximum,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Width = 205,
                Value = initial,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var valueText = new TextBlock
            {
                Text = initial.ToString("0"),
                Width = valueWidth,
                TextAlignment = TextAlignment.Right,
                Foreground = muted,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(valueText, Dock.Right);
            row.Children.Add(valueText);
            row.Children.Add(slider);
            AutomationProperties.SetAutomationId(slider, automationId);
            slider.ValueChanged += (_, _) => UpdateAppearanceFromControls();
            stack.Children.Add(row);
            return (slider, valueText);
        }

        Button AddButton(string content, string automationId, double top)
        {
            var button = new Button
            {
                Content = content,
                Margin = new Thickness(0, top, 0, 0),
                Padding = new Thickness(8, 5, 8, 5),
            };
            AutomationProperties.SetAutomationId(button, automationId);
            stack.Children.Add(button);
            return button;
        }

        AddText("翻译模型", 14, true);
        _onlineRadio = new RadioButton
        {
            Content = "在线翻译（默认）",
            Foreground = foreground,
            Margin = new Thickness(0, 2, 0, 2),
        };
        _localRadio = new RadioButton
        {
            Content = "本地模型 qwen3:8b",
            Foreground = foreground,
            Margin = new Thickness(0, 2, 0, 3),
        };
        AutomationProperties.SetAutomationId(_onlineRadio, "OnlineModelRadio");
        AutomationProperties.SetAutomationId(_localRadio, "LocalModelRadio");
        _onlineRadio.Checked += (_, _) => UpdateAppearanceFromControls();
        _localRadio.Checked += (_, _) => UpdateAppearanceFromControls();
        stack.Children.Add(_onlineRadio);
        stack.Children.Add(_localRadio);
        AddText("在线会把字幕发给第三方服务；本地不上传但用显卡。", 11.5, brush: muted);

        AddText("字幕语言（说话的语言）", 14, true, 9);
        _languageCombo = new ComboBox { Width = 210, SelectedIndex = 0 };
        foreach (var language in SourceLanguageCatalog.All)
        {
            _languageCombo.Items.Add(SourceLanguageCatalog.GetDisplayName(language));
        }

        AutomationProperties.SetAutomationId(_languageCombo, "LanguageCombo");
        _languageCombo.SelectionChanged += (_, _) => UpdateAppearanceFromControls();
        stack.Children.Add(_languageCombo);
        AddText("Windows 实时字幕的识别语言也要设成同一种。", 11.5, top: 4, brush: muted);

        (_fontSizeSlider, _fontSizeValueText) = AddSliderRow("字号", "FontSizeSlider", 20, 56, 32, 9, 32);
        (_opacitySlider, _opacityValueText) = AddSliderRow("背景不透明度", "OpacitySlider", 35, 95, 78, 8, 38);

        var reset = AddButton("恢复默认位置和大小", "ResetGeometryButton", 13);
        reset.Click += (_, _) =>
        {
            SetDefaultGeometry();
            ScrollToEndNow();
            EmitSettings();
        };

        var clear = AddButton("一键清屏", "ClearScreenButton", 6);
        clear.Click += (_, _) =>
        {
            CloseOptionsPopup();
            ClearScreenRequested?.Invoke();
        };

        return new Popup
        {
            AllowsTransparency = true,
            StaysOpen = false,
            PopupAnimation = PopupAnimation.None,
            Child = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(250, 31, 36, 45)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Child = stack,
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.5, Color = Colors.Black },
            },
        };
    }

    private void ApplyInteractiveTopmostStyle()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        style |= WsExToolWindow | WsExLayered;
        // Deliberately no WS_EX_TRANSPARENT / WS_EX_NOACTIVATE: the card must be clickable.
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
    }

    private void AddResizeThumbs()
    {
        void AddThumb(
            string tag,
            HorizontalAlignment horizontal,
            VerticalAlignment vertical,
            double width,
            double height,
            Cursor cursor,
            Thickness margin)
        {
            var thumb = new Thumb
            {
                Tag = tag,
                Width = width,
                Height = height,
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Style = (Style)FindResource("InvisibleThumb"),
                Cursor = cursor,
                Margin = margin,
            };
            thumb.DragStarted += OnResizeStarted;
            thumb.DragDelta += OnResizeDelta;
            thumb.DragCompleted += (_, _) => EmitSettings();
            RootGrid.Children.Add(thumb);
        }

        AddThumb("Left", HorizontalAlignment.Left, VerticalAlignment.Stretch, 6, double.NaN, Cursors.SizeWE, new Thickness(10, 16, 0, 16));
        AddThumb("Right", HorizontalAlignment.Right, VerticalAlignment.Stretch, 6, double.NaN, Cursors.SizeWE, new Thickness(0, 16, 10, 16));
        AddThumb("Top", HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 6, Cursors.SizeNS, new Thickness(16, 10, 16, 0));
        AddThumb("Bottom", HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 6, Cursors.SizeNS, new Thickness(16, 0, 16, 10));
        AddThumb("TopLeft", HorizontalAlignment.Left, VerticalAlignment.Top, 14, 14, Cursors.SizeNWSE, new Thickness(8, 8, 0, 0));
        AddThumb("TopRight", HorizontalAlignment.Right, VerticalAlignment.Top, 14, 14, Cursors.SizeNESW, new Thickness(0, 8, 8, 0));
        AddThumb("BottomLeft", HorizontalAlignment.Left, VerticalAlignment.Bottom, 14, 14, Cursors.SizeNESW, new Thickness(8, 0, 0, 8));
        AddThumb("BottomRight", HorizontalAlignment.Right, VerticalAlignment.Bottom, 14, 14, Cursors.SizeNWSE, new Thickness(0, 0, 8, 8));
    }

    private void OnResizeStarted(object sender, DragStartedEventArgs e)
    {
        _resizeStartLeft = Left;
        _resizeStartTop = Top;
        _resizeStartWidth = Width;
        _resizeStartHeight = Height;
    }

    private double _resizeStartLeft;
    private double _resizeStartTop;
    private double _resizeStartWidth;
    private double _resizeStartHeight;

    private void OnResizeDelta(object sender, DragDeltaEventArgs e)
    {
        var tag = (string)((Thumb)sender).Tag;

        if (tag.Contains("Right", StringComparison.Ordinal))
        {
            Width = Math.Max(MinWidth, _resizeStartWidth + e.HorizontalChange);
        }
        else if (tag.Contains("Left", StringComparison.Ordinal))
        {
            var width = Math.Max(MinWidth, _resizeStartWidth - e.HorizontalChange);
            Width = width;
            Left = _resizeStartLeft + (_resizeStartWidth - width);
        }

        if (tag.Contains("Bottom", StringComparison.Ordinal))
        {
            Height = Math.Max(MinHeight, _resizeStartHeight + e.VerticalChange);
        }
        else if (tag.Contains("Top", StringComparison.Ordinal))
        {
            var height = Math.Max(MinHeight, _resizeStartHeight - e.VerticalChange);
            Height = height;
            Top = _resizeStartTop + (_resizeStartHeight - height);
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private static IntPtr GetWindowLongPtr(IntPtr handle, int index)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(handle, index)
            : new IntPtr(GetWindowLong32(handle, index));
    }

    private static IntPtr SetWindowLongPtr(IntPtr handle, int index, IntPtr value)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(handle, index, value)
            : new IntPtr(SetWindowLong32(handle, index, value.ToInt32()));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr handle, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr handle, int index, int value);
}
