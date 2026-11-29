using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopImageDisplay.Services;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DesktopImageDisplay;

public partial class MainWindow : Window
{
    public const string WindowTitle = "Liquid Glass Photo Card";

    private const int CardMargin = 34;
    private const int MinCardWidth = 320;
    private const int MinCardHeight = 260;
    private const int MaxCardWidth = 1600;
    private const int MaxCardHeight = 1200;
    private const int ResizeGrip = 9;
    private const int MaxDecodeWidth = 2200;

    private static readonly string[] WeekdayNames =
    {
        "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"
    };

    private readonly ConfigStore _store;
    private readonly AppConfig _config;
    private readonly bool _launchedFromStartup;
    private readonly PhotoLibrary _library;
    private readonly DispatcherTimer _ticker;
    private readonly DispatcherTimer _clickThroughTimer;
    private readonly Random _random = new();
    private readonly List<string> _photos = new();
    private readonly List<int> _shuffleBag = new();

    private Forms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _trayDrawingIcon;

    private BitmapSource? _currentBitmap;
    private string? _currentPath;
    private int _currentIndex = -1;
    private bool _showingA;
    private bool _switching;
    private bool _loaded;
    private bool _exitRequested;
    private bool _isEmpty = true;
    private bool _hasShownTrayTip;
    private int _hoverVersion;
    private int _lastClockMinute = -1;

    private DateTime _nextSwitchAt = DateTime.MaxValue;
    private DateTime _nextScanAt = DateTime.MaxValue;

    private bool _pointerDown;
    private bool _isDragging;
    private bool _isResizing;
    private ResizeEdge _resizeEdge = ResizeEdge.None;
    private Point _startScreenPoint;
    private double _startWindowLeft;
    private double _startWindowTop;
    private double _startWindowWidth;
    private double _startWindowHeight;
    private IntPtr _windowHandle;
    private bool _clickThrough;
    private bool _desktopTopmost;

    [Flags]
    private enum ResizeEdge
    {
        None = 0,
        Left = 1,
        Right = 2,
        Top = 4,
        Bottom = 8
    }

    public MainWindow(ConfigStore store, AppConfig config, bool launchedFromStartup = false)
    {
        _store = store;
        _config = config;
        _launchedFromStartup = launchedFromStartup;

        InitializeComponent();

        _library = new PhotoLibrary(store.ResolveImagesFolder(_config));
        _ticker = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _ticker.Tick += Ticker_Tick;

        _clickThroughTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _clickThroughTimer.Tick += ClickThroughTimer_Tick;

        GrainOverlay.Fill = CreateGrainBrush();

        Card.MouseEnter += Card_MouseEnter;
        Card.MouseLeave += Card_MouseLeave;

        ApplyConfiguredGeometry();
        Activated += Window_Activated;
        UpdateClock();
        ApplyInfoVisibility();
        UpdateMenuChecks();

        try
        {
            Directory.CreateDirectory(_library.Folder);
        }
        catch (Exception ex)
        {
            Logger.Error($"Could not create photo folder: {_library.Folder}", ex);
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        _ticker.Start();
        _clickThroughTimer.Start();
        CreateTrayIcon();
        SendToBottom();
        Dispatcher.BeginInvoke(new Action(SendToBottom), DispatcherPriority.ApplicationIdle);

        if (_launchedFromStartup)
        {
            ShowStartupBalloon();
        }

        _ = LoadFirstImageAsync();

        if (!_config.HasShownHint)
        {
            _config.HasShownHint = true;
            _store.Save(_config);
            ShowIntroHint();
        }
    }

    private async Task LoadFirstImageAsync()
    {
        try
        {
            await SwitchImageAsync(manual: false);
        }
        catch (Exception ex)
        {
            Logger.Error("Initial image load failed.", ex);
            ShowEmptyState();
        }
    }

    private async Task SwitchImageAsync(bool manual)
    {
        if (_switching || _exitRequested)
        {
            return;
        }

        _switching = true;
        try
        {
            RefreshPhotoList(logChanges: true);

            if (_photos.Count == 0)
            {
                ShowEmptyState();
                ResetAutoTimer();
                if (manual)
                {
                    ShowToast("pic 文件夹里还没有图片");
                }
                return;
            }

            if (_isEmpty)
            {
                HideEmptyState();
            }

            var previousIndex = _currentIndex;
            var attempts = Math.Min(_photos.Count, 32);
            Exception? lastError = null;

            for (var attempt = 0; attempt < attempts; attempt++)
            {
                var index = PickNextIndex();
                if (index < 0)
                {
                    break;
                }

                var path = _photos[index];
                BitmapSource bitmap;
                try
                {
                    bitmap = await Task.Run(() => PhotoLibrary.LoadBitmap(path, MaxDecodeWidth));
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    Logger.Error($"Could not load image: {path}", ex);
                    // Move the cursor past the unreadable file so the retry loop
                    // does not keep choosing the same image.
                    _currentIndex = index;
                    continue;
                }

                if (_exitRequested)
                {
                    return;
                }

                var animate = _currentBitmap is not null;
                _currentIndex = index;
                _currentPath = path;
                _currentBitmap = bitmap;
                ShowPhoto(bitmap, animate);
                UpdateCaption();
                ResetAutoTimer();

                Logger.Info($"{(manual ? "Manual" : "Automatic")} switch to: {path}");

                if (animate)
                {
                    await Task.Delay(920);
                }

                return;
            }

            if (lastError is not null)
            {
                Logger.Error("No readable image was found in the photo folder.", lastError);
            }

            _currentIndex = previousIndex;
            if (_currentBitmap is null)
            {
                ShowEmptyState();
            }
            ShowToast("没有可读取的图片，请检查文件格式");
            ResetAutoTimer();
        }
        finally
        {
            _switching = false;
        }
    }

    private void RefreshPhotoList(bool logChanges)
    {
        var scanned = _library.Scan();

        var changed = scanned.Count != _photos.Count ||
                      !scanned.SequenceEqual(_photos, StringComparer.OrdinalIgnoreCase);

        if (changed)
        {
            _photos.Clear();
            _photos.AddRange(scanned);
            _shuffleBag.Clear();

            if (!string.IsNullOrEmpty(_currentPath))
            {
                _currentIndex = _photos.FindIndex(
                    p => string.Equals(p, _currentPath, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                _currentIndex = -1;
            }

            if (logChanges)
            {
                Logger.Info($"Photo folder scan: {_photos.Count} file(s) in {_library.Folder}");
            }
        }

        _nextScanAt = DateTime.Now.AddSeconds(8);

        if (_photos.Count == 0)
        {
            _currentIndex = -1;
        }
    }

    private int PickNextIndex()
    {
        if (_photos.Count == 0)
        {
            return -1;
        }

        if (!_config.Shuffle)
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count)
            {
                return 0;
            }

            return (_currentIndex + 1) % _photos.Count;
        }

        if (_shuffleBag.Count == 0)
        {
            var indices = Enumerable.Range(0, _photos.Count).ToList();
            for (var i = indices.Count - 1; i > 0; i--)
            {
                var j = _random.Next(i + 1);
                (indices[i], indices[j]) = (indices[j], indices[i]);
            }

            if (indices.Count > 1 && indices[0] == _currentIndex)
            {
                (indices[0], indices[1]) = (indices[1], indices[0]);
            }

            _shuffleBag.AddRange(indices);
        }

        var next = _shuffleBag[0];
        _shuffleBag.RemoveAt(0);
        return next;
    }

    private void ShowPhoto(BitmapSource bitmap, bool animate)
    {
        var incoming = _showingA ? PhotoB : PhotoA;
        var outgoing = _showingA ? PhotoA : PhotoB;
        var incomingScale = _showingA ? PhotoBScale : PhotoAScale;
        var outgoingScale = _showingA ? PhotoAScale : PhotoBScale;

        incoming.BeginAnimation(OpacityProperty, null);
        incomingScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        incomingScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        incoming.Source = bitmap;
        incoming.Opacity = 1;
        incoming.Visibility = Visibility.Visible;
        incomingScale.ScaleX = 1;
        incomingScale.ScaleY = 1;

        if (!animate)
        {
            outgoing.BeginAnimation(OpacityProperty, null);
            outgoing.Visibility = Visibility.Collapsed;
            outgoing.Source = null;
            outgoingScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            outgoingScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _showingA = !_showingA;
            return;
        }

        incoming.Opacity = 0;
        incomingScale.ScaleX = 1.045;
        incomingScale.ScaleY = 1.045;

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(850))
        {
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        incoming.BeginAnimation(OpacityProperty, fadeIn);

        var scaleDownX = new DoubleAnimation(1.045, 1, TimeSpan.FromMilliseconds(1450))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        var scaleDownY = (DoubleAnimation)scaleDownX.Clone();
        incomingScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleDownX);
        incomingScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleDownY);

        PlaySwitchSheen();

        outgoing.BeginAnimation(OpacityProperty, null);
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        fadeOut.Completed += (_, _) =>
        {
            outgoing.Visibility = Visibility.Collapsed;
            outgoing.BeginAnimation(OpacityProperty, null);
            outgoing.Source = null;
            outgoingScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            outgoingScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        };
        outgoing.BeginAnimation(OpacityProperty, fadeOut);

        _showingA = !_showingA;
    }

    private void PlaySwitchSheen()
    {
        if (CardClipHost.ActualWidth <= 0)
        {
            return;
        }

        SheenTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        SwitchSheen.BeginAnimation(OpacityProperty, null);
        SheenTranslate.X = -SwitchSheen.Width - 30;

        var slide = new DoubleAnimation(
            SheenTranslate.X,
            CardClipHost.ActualWidth + SwitchSheen.Width * 0.4,
            TimeSpan.FromMilliseconds(980))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        SheenTranslate.BeginAnimation(TranslateTransform.XProperty, slide);

        var opacity = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop
        };
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        opacity.KeyFrames.Add(new EasingDoubleKeyFrame(
            0.7,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(
            0.45,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(560))));
        opacity.KeyFrames.Add(new EasingDoubleKeyFrame(
            0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(980)),
            new CubicEase { EasingMode = EasingMode.EaseIn }));
        SwitchSheen.BeginAnimation(OpacityProperty, opacity);
    }

    private void UpdateCaption()
    {
        if (_currentPath is null)
        {
            return;
        }

        CaptionText.Text = Path.GetFileNameWithoutExtension(_currentPath);
        CaptionText.ToolTip = _currentPath;
        IndexText.Text = $"第 {Math.Max(1, _currentIndex + 1)} / {Math.Max(1, _photos.Count)} 张";
        UpdateStatusText();
        ApplyInfoVisibility();
    }

    private void UpdateStatusText()
    {
        if (_currentPath is null || _isEmpty)
        {
            return;
        }

        string auto;

        if (_config.IntervalMinutes <= 0)
        {
            auto = "自动切换已关闭";
        }
        else
        {
            var remaining = _nextSwitchAt - DateTime.Now;
            if (remaining <= TimeSpan.Zero)
            {
                auto = "即将切换";
            }
            else if (remaining.TotalSeconds < 60)
            {
                auto = $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))} 秒后切换";
            }
            else
            {
                auto = $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))} 分钟后切换";
            }
        }

        StatusText.Text = auto;
    }

    private void ResetAutoTimer()
    {
        _nextSwitchAt = _config.IntervalMinutes > 0
            ? DateTime.Now.AddMinutes(_config.IntervalMinutes)
            : DateTime.MaxValue;
        UpdateStatusText();
    }

    private void Ticker_Tick(object? sender, EventArgs e)
    {
        if (!_loaded || _exitRequested)
        {
            return;
        }

        UpdateClock();
        UpdateStatusText();

        if (_isEmpty)
        {
            if (!_switching && DateTime.Now >= _nextScanAt)
            {
                _nextScanAt = DateTime.Now.AddSeconds(8);
                RefreshPhotoList(logChanges: false);
                if (_photos.Count > 0)
                {
                    _ = SwitchImageAsync(manual: false);
                }
            }
            return;
        }

        if (!_switching &&
            _config.IntervalMinutes > 0 &&
            DateTime.Now >= _nextSwitchAt)
        {
            _ = SwitchImageAsync(manual: false);
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        if (now.Minute == _lastClockMinute)
        {
            return;
        }

        _lastClockMinute = now.Minute;
        TimeText.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        DateText.Text = $"{now.Month}月{now.Day}日";
        WeekText.Text = WeekdayNames[(int)now.DayOfWeek];
    }

    private void ApplyInfoVisibility()
    {
        var visible = _config.ShowInfo ? Visibility.Visible : Visibility.Collapsed;
        ClockChip.Visibility = visible;
        var showPhotoInfo = visible == Visibility.Visible && !_isEmpty && _currentPath is not null;
        InfoPanel.Visibility = showPhotoInfo ? Visibility.Visible : Visibility.Collapsed;
        InfoHaze.Visibility = showPhotoInfo ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowEmptyState()
    {
        _isEmpty = true;
        _currentPath = null;
        _currentBitmap = null;
        _currentIndex = -1;

        foreach (var image in new[] { PhotoA, PhotoB })
        {
            image.BeginAnimation(OpacityProperty, null);
            image.Visibility = Visibility.Collapsed;
            image.Source = null;
        }

        PhotoHost.Visibility = Visibility.Collapsed;
        EmptyState.Visibility = Visibility.Visible;
        EmptyOpenButton.Visibility = Visibility.Visible;
        NextButton.Visibility = Visibility.Collapsed;
        InfoPanel.Visibility = Visibility.Collapsed;
        InfoHaze.Visibility = Visibility.Collapsed;
        ClockChip.Visibility = _config.ShowInfo ? Visibility.Visible : Visibility.Collapsed;

        // If files exist but none can be decoded, do not hammer the disk every
        // few seconds; an empty folder is safe to rescan a little more often.
        _nextScanAt = DateTime.Now.AddSeconds(_photos.Count > 0 ? 60 : 8);
        UpdateStatusText();
    }

    private void HideEmptyState()
    {
        if (!_isEmpty)
        {
            return;
        }

        _isEmpty = false;
        EmptyState.Visibility = Visibility.Collapsed;
        EmptyOpenButton.Visibility = Visibility.Collapsed;
        PhotoHost.Visibility = Visibility.Visible;
        NextButton.Visibility = Visibility.Visible;
        ApplyInfoVisibility();
    }

    private void ApplyConfiguredGeometry()
    {
        var maxWidth = Math.Max(
            MinCardWidth,
            Math.Min(MaxCardWidth, (int)(SystemParameters.VirtualScreenWidth - 2 * CardMargin - 40)));
        var maxHeight = Math.Max(
            MinCardHeight,
            Math.Min(MaxCardHeight, (int)(SystemParameters.VirtualScreenHeight - 2 * CardMargin - 40)));

        _config.Width = Math.Clamp(_config.Width, MinCardWidth, maxWidth);
        _config.Height = Math.Clamp(_config.Height, MinCardHeight, maxHeight);

        Width = _config.Width + CardMargin * 2;
        Height = _config.Height + CardMargin * 2;

        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = SystemParameters.VirtualScreenWidth;
        var virtualHeight = SystemParameters.VirtualScreenHeight;

        var cardX = _config.X ??
                    (virtualLeft + virtualWidth - _config.Width - 56);
        var cardY = _config.Y ??
                    (virtualTop + (virtualHeight - _config.Height) / 2);

        cardX = Math.Clamp(cardX, virtualLeft - _config.Width + 160, virtualLeft + virtualWidth - 160);
        cardY = Math.Clamp(cardY, virtualTop - _config.Height + 100, virtualTop + virtualHeight - 100);

        Left = cardX - CardMargin;
        Top = cardY - CardMargin;
    }

    private void ClampWindowToScreen()
    {
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = SystemParameters.VirtualScreenWidth;
        var virtualHeight = SystemParameters.VirtualScreenHeight;

        var cardWidth = Math.Max(MinCardWidth, ActualWidth - CardMargin * 2);
        var cardHeight = Math.Max(MinCardHeight, ActualHeight - CardMargin * 2);

        var minLeft = virtualLeft - cardWidth + 160;
        var maxLeft = virtualLeft + virtualWidth - 160;
        var minTop = virtualTop - cardHeight + 100;
        var maxTop = virtualTop + virtualHeight - 100;

        Left = Math.Clamp(Left, minLeft, maxLeft);
        Top = Math.Clamp(Top, minTop, maxTop);
    }

    private void PersistGeometry()
    {
        UpdateLayout();

        if (Card.ActualWidth >= MinCardWidth && Card.ActualHeight >= MinCardHeight)
        {
            _config.Width = (int)Math.Round(Card.ActualWidth);
            _config.Height = (int)Math.Round(Card.ActualHeight);
        }

        _config.X = Math.Round(Left + CardMargin);
        _config.Y = Math.Round(Top + CardMargin);
        _store.Save(_config);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowHandle = PresentationSource.FromVisual(this) is HwndSource source
            ? source.Handle
            : IntPtr.Zero;
    }

    private void Window_Activated(object? sender, EventArgs e)
    {
        // Clicking raises a normal window. Immediately return the card to the
        // desktop layer so it never sits above other applications.
        Dispatcher.BeginInvoke(new Action(SendToBottom), DispatcherPriority.Background);
    }

    private void SendToBottom()
    {
        if (_desktopTopmost)
        {
            // While Windows is showing the desktop, the card is deliberately
            // raised just enough to stay visible. Normal windows still take
            // over as soon as they become the foreground application.
            return;
        }

        if (_windowHandle != IntPtr.Zero)
        {
            NativeMethods.SetWindowBottom(_windowHandle);
        }
    }

    private void UpdateDesktopPresence()
    {
        if (!IsVisible || _exitRequested || _windowHandle == IntPtr.Zero)
        {
            return;
        }

        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.GetWindowThreadProcessId(foreground, out var foregroundPid);
        var isOurs = foregroundPid == (uint)Environment.ProcessId;
        var isDesktop = NativeMethods.IsDesktopWindow(foreground);

        if (_desktopTopmost)
        {
            if (!isDesktop && !isOurs)
            {
                _desktopTopmost = false;
                NativeMethods.SetTopmost(_windowHandle, false);
                NativeMethods.SetWindowBottom(_windowHandle);
                Logger.Info("Foreground app returned; card moved back to the desktop layer.");
            }
            return;
        }

        if (!isDesktop || _pointerDown || MenuPopup.IsOpen)
        {
            return;
        }

        var (anyDesktop, anyForeign) = SampleCardSurface();
        if (!anyDesktop || anyForeign)
        {
            return;
        }

        _desktopTopmost = true;
        NativeMethods.SetTopmost(_windowHandle, true);
        Logger.Info("Desktop is showing; card temporarily raised for desktop view.");
    }

    private (bool AnyDesktop, bool AnyForeign) SampleCardSurface()
    {
        if (Card.ActualWidth <= 0 || Card.ActualHeight <= 0)
        {
            return (false, false);
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var topLeft = Card.PointToScreen(new Point(0, 0));
        var width = Card.ActualWidth * dpi.DpiScaleX;
        var height = Card.ActualHeight * dpi.DpiScaleY;

        var anyDesktop = false;
        for (var row = 1; row <= 3; row++)
        {
            for (var column = 1; column <= 3; column++)
            {
                var x = (int)Math.Round(topLeft.X + width * column / 4.0);
                var y = (int)Math.Round(topLeft.Y + height * row / 4.0);
                var hit = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = x, Y = y });

                if (hit == IntPtr.Zero || hit == _windowHandle)
                {
                    continue;
                }

                if (NativeMethods.IsDesktopWindow(hit))
                {
                    anyDesktop = true;
                    continue;
                }

                return (anyDesktop, true);
            }
        }

        return (anyDesktop, false);
    }

    protected override void OnClosed(EventArgs e)
    {
        _ticker.Stop();
        _clickThroughTimer.Stop();
        DisposeTray();
        base.OnClosed(e);
    }

    private void ClickThroughTimer_Tick(object? sender, EventArgs e)
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        if (!IsVisible)
        {
            UpdateClickThrough(false);
            return;
        }

        if (_pointerDown || MenuPopup.IsOpen)
        {
            UpdateClickThrough(false);
        }
        else
        {
            UpdateClickThrough(!IsCursorOverCard());
        }

        UpdateDesktopPresence();
    }

    private void UpdateClickThrough(bool enabled)
    {
        if (_clickThrough == enabled)
        {
            return;
        }

        NativeMethods.SetClickThrough(_windowHandle, enabled);
        _clickThrough = enabled;
    }

    private bool IsCursorOverCard()
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return true;
        }

        if (Card.ActualWidth <= 0 || Card.ActualHeight <= 0)
        {
            return true;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var topLeft = Card.PointToScreen(new Point(0, 0));
        var width = Card.ActualWidth * dpi.DpiScaleX;
        var height = Card.ActualHeight * dpi.DpiScaleY;
        var radius = 34 * dpi.DpiScaleX;

        return InsideRoundedRect(cursor.X, cursor.Y, topLeft.X, topLeft.Y, width, height, radius);
    }

    private static bool InsideRoundedRect(
        double x, double y, double left, double top, double width, double height, double radius)
    {
        if (x < left || x > left + width || y < top || y > top + height)
        {
            return false;
        }

        radius = Math.Min(radius, Math.Min(width, height) / 2);
        if (x >= left + radius && x <= left + width - radius)
        {
            return true;
        }

        if (y >= top + radius && y <= top + height - radius)
        {
            return true;
        }

        var centerX = x < left + radius ? left + radius : left + width - radius;
        var centerY = y < top + radius ? top + radius : top + height - radius;
        var dx = x - centerX;
        var dy = y - centerY;
        return dx * dx + dy * dy <= radius * radius;
    }

    private void CardClipHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var width = CardClipHost.ActualWidth;
        var height = CardClipHost.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var radius = Math.Min(32, Math.Min(width, height) / 2);
        var clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        clip.Freeze();
        CardClipHost.Clip = clip;
    }

    private void Card_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoverVersion++;
        UpdateClickThrough(false);
        HoverControls.IsHitTestVisible = true;
        AnimateElementOpacity(HoverControls, 1, 190);
        AnimateElementOpacity(ResizeHints, 0.9, 220);

        TopGlow.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.74, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        CardShadow.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(320))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        if (!_pointerDown)
        {
            InteractiveLayer.Cursor = Cursors.Hand;
        }
    }

    private void Card_MouseLeave(object sender, MouseEventArgs e)
    {
        var version = ++_hoverVersion;
        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (version == _hoverVersion && !Card.IsMouseOver)
            {
                HoverControls.IsHitTestVisible = false;
            }
        };
        HoverControls.BeginAnimation(OpacityProperty, fadeOut);

        ResizeHints.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            });

        TopGlow.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.55, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        CardShadow.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(360))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private static void AnimateElementOpacity(UIElement element, double target, int milliseconds)
    {
        element.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(target, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
    }

    private void InteractiveLayer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _switching)
        {
            return;
        }

        MenuPopup.IsOpen = false;
        _startScreenPoint = PointToScreen(e.GetPosition(this));
        _startWindowLeft = Left;
        _startWindowTop = Top;
        _startWindowWidth = Width;
        _startWindowHeight = Height;
        _resizeEdge = GetResizeEdge(e.GetPosition(InteractiveLayer));
        _isResizing = _resizeEdge != ResizeEdge.None;
        _isDragging = false;
        _pointerDown = true;

        InteractiveLayer.CaptureMouse();
        InteractiveLayer.Cursor = _isResizing ? CursorFor(_resizeEdge) : Cursors.SizeAll;
        e.Handled = true;
    }

    private void InteractiveLayer_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_pointerDown)
        {
            if (!MenuPopup.IsOpen)
            {
                var edge = GetResizeEdge(e.GetPosition(InteractiveLayer));
                InteractiveLayer.Cursor = edge == ResizeEdge.None ? Cursors.Hand : CursorFor(edge);
            }
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndPointerGesture();
            return;
        }

        var screen = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        var dx = (screen.X - _startScreenPoint.X) / dpi.DpiScaleX;
        var dy = (screen.Y - _startScreenPoint.Y) / dpi.DpiScaleY;

        if (!_isResizing && !_isDragging && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
        {
            _isDragging = true;
        }

        if (_isResizing)
        {
            ApplyResize(dx, dy);
        }
        else if (_isDragging)
        {
            MoveWindow(dx, dy);
        }

        if (_isDragging || _isResizing)
        {
            e.Handled = true;
        }
    }

    private void InteractiveLayer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pointerDown)
        {
            return;
        }

        var wasMoved = _isDragging || _isResizing;
        var wasClick = !wasMoved;
        EndPointerGesture();

        if (wasMoved)
        {
            PersistGeometry();
        }
        else if (wasClick)
        {
            if (_isEmpty)
            {
                RefreshPhotoList(logChanges: false);
                if (_photos.Count > 0)
                {
                    _ = SwitchImageAsync(manual: true);
                }
                else
                {
                    ShowToast("还没有图片，先放几张到 pic 里吧");
                }
            }
            else if (_config.ClickToSwitch)
            {
                _ = SwitchImageAsync(manual: true);
            }
        }

        SendToBottom();
        e.Handled = true;
    }

    private void InteractiveLayer_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_pointerDown)
        {
            _pointerDown = false;
            _isDragging = false;
            _isResizing = false;
            _resizeEdge = ResizeEdge.None;
            InteractiveLayer.Cursor = Cursors.Hand;
        }
    }

    private void EndPointerGesture()
    {
        _pointerDown = false;
        _isDragging = false;
        _isResizing = false;
        _resizeEdge = ResizeEdge.None;
        if (InteractiveLayer.IsMouseCaptured)
        {
            InteractiveLayer.ReleaseMouseCapture();
        }
        InteractiveLayer.Cursor = Cursors.Hand;
    }

    private void MoveWindow(double dx, double dy)
    {
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = SystemParameters.VirtualScreenWidth;
        var virtualHeight = SystemParameters.VirtualScreenHeight;
        var cardWidth = Math.Max(MinCardWidth, Width - CardMargin * 2);
        var cardHeight = Math.Max(MinCardHeight, Height - CardMargin * 2);

        var cardLeft = _startWindowLeft + dx + CardMargin;
        var cardTop = _startWindowTop + dy + CardMargin;

        cardLeft = Math.Clamp(cardLeft, virtualLeft - cardWidth + 160, virtualLeft + virtualWidth - 160);
        cardTop = Math.Clamp(cardTop, virtualTop - cardHeight + 100, virtualTop + virtualHeight - 100);

        Left = cardLeft - CardMargin;
        Top = cardTop - CardMargin;
    }

    private void ApplyResize(double dx, double dy)
    {
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = SystemParameters.VirtualScreenWidth;
        var virtualHeight = SystemParameters.VirtualScreenHeight;

        var maxWidth = Math.Max(
            MinCardWidth,
            Math.Min(MaxCardWidth, (int)(virtualWidth - 40)));
        var maxHeight = Math.Max(
            MinCardHeight,
            Math.Min(MaxCardHeight, (int)(virtualHeight - 40)));

        var newWidth = _startWindowWidth;
        var newHeight = _startWindowHeight;
        var newLeft = _startWindowLeft;
        var newTop = _startWindowTop;

        if (_resizeEdge.HasFlag(ResizeEdge.Right))
        {
            newWidth = Math.Clamp(_startWindowWidth + dx, MinCardWidth + CardMargin * 2, maxWidth + CardMargin * 2);
        }
        else if (_resizeEdge.HasFlag(ResizeEdge.Left))
        {
            newWidth = Math.Clamp(_startWindowWidth - dx, MinCardWidth + CardMargin * 2, maxWidth + CardMargin * 2);
            newLeft = _startWindowLeft + (_startWindowWidth - newWidth);
        }

        if (_resizeEdge.HasFlag(ResizeEdge.Bottom))
        {
            newHeight = Math.Clamp(_startWindowHeight + dy, MinCardHeight + CardMargin * 2, maxHeight + CardMargin * 2);
        }
        else if (_resizeEdge.HasFlag(ResizeEdge.Top))
        {
            newHeight = Math.Clamp(_startWindowHeight - dy, MinCardHeight + CardMargin * 2, maxHeight + CardMargin * 2);
            newTop = _startWindowTop + (_startWindowHeight - newHeight);
        }

        if (_resizeEdge.HasFlag(ResizeEdge.Left))
        {
            var minLeft = virtualLeft - newWidth + 160;
            var maxLeft = virtualLeft + virtualWidth - 160;
            newLeft = Math.Clamp(newLeft, minLeft, maxLeft);
        }

        if (_resizeEdge.HasFlag(ResizeEdge.Top))
        {
            var minTop = virtualTop - newHeight + 100;
            var maxTop = virtualTop + virtualHeight - 100;
            newTop = Math.Clamp(newTop, minTop, maxTop);
        }

        Width = newWidth;
        Height = newHeight;
        Left = newLeft;
        Top = newTop;
        InteractiveLayer.Cursor = CursorFor(_resizeEdge);
    }

    private ResizeEdge GetResizeEdge(Point point)
    {
        if (InteractiveLayer.ActualWidth <= 0 || InteractiveLayer.ActualHeight <= 0)
        {
            return ResizeEdge.None;
        }

        var edge = ResizeEdge.None;
        if (point.X <= ResizeGrip)
        {
            edge |= ResizeEdge.Left;
        }
        else if (point.X >= InteractiveLayer.ActualWidth - ResizeGrip)
        {
            edge |= ResizeEdge.Right;
        }

        if (point.Y <= ResizeGrip)
        {
            edge |= ResizeEdge.Top;
        }
        else if (point.Y >= InteractiveLayer.ActualHeight - ResizeGrip)
        {
            edge |= ResizeEdge.Bottom;
        }

        return edge;
    }

    private static Cursor CursorFor(ResizeEdge edge)
    {
        var horizontal = edge.HasFlag(ResizeEdge.Left) || edge.HasFlag(ResizeEdge.Right);
        var vertical = edge.HasFlag(ResizeEdge.Top) || edge.HasFlag(ResizeEdge.Bottom);

        if (horizontal && vertical)
        {
            var left = edge.HasFlag(ResizeEdge.Left);
            var top = edge.HasFlag(ResizeEdge.Top);
            return left ^ top ? Cursors.SizeNESW : Cursors.SizeNWSE;
        }

        if (horizontal)
        {
            return Cursors.SizeWE;
        }

        if (vertical)
        {
            return Cursors.SizeNS;
        }

        return Cursors.Hand;
    }

    private void InteractiveLayer_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        MenuPopup.PlacementTarget = InteractiveLayer;
        MenuPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        MenuPopup.HorizontalOffset = 2;
        MenuPopup.VerticalOffset = 2;
        UpdateMenuChecks();
        MenuPopup.IsOpen = true;
        e.Handled = true;
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        MenuPopup.PlacementTarget = MenuButton;
        MenuPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MenuPopup.HorizontalOffset = -214;
        MenuPopup.VerticalOffset = 6;
        UpdateMenuChecks();
        MenuPopup.IsOpen = true;
        e.Handled = true;
    }

    private void NextButton_Click(object sender, RoutedEventArgs e)
    {
        _ = SwitchImageAsync(manual: true);
        e.Handled = true;
    }

    private void EmptyOpenButton_Click(object sender, RoutedEventArgs e)
    {
        OpenPhotoFolder();
        e.Handled = true;
    }

    private void MenuAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string action })
        {
            return;
        }

        MenuPopup.IsOpen = false;

        switch (action)
        {
            case "next":
                _ = SwitchImageAsync(manual: true);
                break;

            case "info":
                _config.ShowInfo = !_config.ShowInfo;
                _store.Save(_config);
                ApplyInfoVisibility();
                UpdateMenuChecks();
                ShowToast(_config.ShowInfo ? "已显示时间与信息" : "已隐藏时间与信息");
                break;

            case "shuffle":
                _config.Shuffle = !_config.Shuffle;
                _shuffleBag.Clear();
                _store.Save(_config);
                UpdateMenuChecks();
                ShowToast(_config.Shuffle ? "已开启随机播放" : "已关闭随机播放");
                break;

            case "startup":
                var enableStartup = !_config.StartWithWindows;
                if (!StartupManager.TrySetEnabled(enableStartup, out var startupError))
                {
                    ShowToast(startupError ?? "设置开机启动失败");
                    break;
                }

                _config.StartWithWindows = enableStartup;
                _store.Save(_config);
                UpdateMenuChecks();
                ShowToast(enableStartup ? "已开启开机自动启动" : "已关闭开机自动启动");
                break;

            case "settings":
                OpenSettings();
                break;

            case "folder":
                OpenPhotoFolder();
                break;

            case "refresh":
                RefreshPhotoList(logChanges: true);
                UpdateMenuChecks();
                if (_photos.Count == 0)
                {
                    ShowEmptyState();
                    ShowToast("没有找到图片");
                }
                else
                {
                    UpdateCaption();
                    ShowToast($"已找到 {_photos.Count} 张图片");
                    if (_isEmpty)
                    {
                        _ = SwitchImageAsync(manual: false);
                    }
                }
                break;

            case "hide":
                HideToTray();
                break;

            case "exit":
                ExitApp();
                break;
        }
    }

    private void UpdateMenuChecks()
    {
        CheckInfo.Visibility = _config.ShowInfo ? Visibility.Visible : Visibility.Collapsed;
        CheckShuffle.Visibility = _config.Shuffle ? Visibility.Visible : Visibility.Collapsed;
        CheckStartup.Visibility = _config.StartWithWindows ? Visibility.Visible : Visibility.Collapsed;
    }

    public void OpenSettings()
    {
        if (!IsVisible)
        {
            ShowCard();
        }

        var dialog = new SettingsWindow(_config.Clone())
        {
            Owner = this,
            // The card itself never floats; its settings dialog may, so it is
            // always reachable while the card sits on the desktop layer.
            Topmost = true
        };

        if (dialog.ShowDialog() == true && dialog.ResultConfig is { } updated)
        {
            ApplySettings(updated);
        }

        SendToBottom();
    }

    private void ApplySettings(AppConfig updated)
    {
        var maxWidth = Math.Max(
            MinCardWidth,
            Math.Min(MaxCardWidth, (int)(SystemParameters.VirtualScreenWidth - 40)));
        var maxHeight = Math.Max(
            MinCardHeight,
            Math.Min(MaxCardHeight, (int)(SystemParameters.VirtualScreenHeight - 40)));

        _config.Width = Math.Clamp(updated.Width, MinCardWidth, maxWidth);
        _config.Height = Math.Clamp(updated.Height, MinCardHeight, maxHeight);
        _config.IntervalMinutes = updated.IntervalMinutes;
        _config.ShowInfo = updated.ShowInfo;
        _config.Shuffle = updated.Shuffle;
        _config.ClickToSwitch = updated.ClickToSwitch;
        _config.StartWithWindows = updated.StartWithWindows;

        Width = _config.Width + CardMargin * 2;
        Height = _config.Height + CardMargin * 2;

        if (updated.X is double x)
        {
            Left = x - CardMargin;
        }

        if (updated.Y is double y)
        {
            Top = y - CardMargin;
        }

        UpdateLayout();
        ClampWindowToScreen();
        _shuffleBag.Clear();

        PersistGeometry();
        ApplyInfoVisibility();
        UpdateMenuChecks();
        UpdateCaption();
        ResetAutoTimer();
        ShowToast("设置已保存");
        Logger.Info("Settings applied.");
    }

    private void OpenPhotoFolder()
    {
        try
        {
            Directory.CreateDirectory(_library.Folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{_library.Folder}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Logger.Error("Could not open photo folder.", ex);
            ShowToast("无法打开图片文件夹");
        }
    }

    private void HideToTray()
    {
        MenuPopup.IsOpen = false;

        if (_desktopTopmost)
        {
            _desktopTopmost = false;
            NativeMethods.SetTopmost(_windowHandle, false);
        }

        Hide();

        if (!_hasShownTrayTip && _trayIcon is not null)
        {
            _hasShownTrayTip = true;
            _trayIcon.BalloonTipTitle = "照片卡片";
            _trayIcon.BalloonTipText = "双击托盘图标可以重新显示卡片。";
            _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
            _trayIcon.ShowBalloonTip(2500);
        }
    }

    private void ShowCard()
    {
        if (!IsVisible)
        {
            Show();
        }

        UpdateClickThrough(false);
        SendToBottom();
    }

    private void ShowStartupBalloon()
    {
        if (_trayIcon is null)
        {
            return;
        }

        _trayIcon.BalloonTipTitle = "照片卡片";
        _trayIcon.BalloonTipText = "已随 Windows 启动，卡片在桌面层。按 Win+D 查看桌面。";
        _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
        _trayIcon.ShowBalloonTip(3500);
    }

    private void CreateTrayIcon()
    {
        try
        {
            Forms.Application.EnableVisualStyles();
            _trayDrawingIcon = TrayIconFactory.Create();

            var menu = new Forms.ContextMenuStrip
            {
                ShowImageMargin = false,
                Font = new Drawing.Font("Microsoft YaHei UI", 9f)
            };

            var showItem = new Forms.ToolStripMenuItem("显示卡片");
            showItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ShowCard));
            menu.Items.Add(showItem);

            var nextItem = new Forms.ToolStripMenuItem("下一张");
            nextItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() => _ = SwitchImageAsync(manual: true)));
            menu.Items.Add(nextItem);
            menu.Items.Add(new Forms.ToolStripSeparator());

            var settingsItem = new Forms.ToolStripMenuItem("卡片设置…");
            settingsItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(OpenSettings));
            menu.Items.Add(settingsItem);

            var folderItem = new Forms.ToolStripMenuItem("打开图片文件夹");
            folderItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(OpenPhotoFolder));
            menu.Items.Add(folderItem);
            menu.Items.Add(new Forms.ToolStripSeparator());

            var exitItem = new Forms.ToolStripMenuItem("退出");
            exitItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ExitApp));
            menu.Items.Add(exitItem);

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = _trayDrawingIcon,
                Text = "液态玻璃照片卡片",
                Visible = true,
                ContextMenuStrip = menu
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(ShowCard));
            Logger.Info("Tray icon created.");
        }
        catch (Exception ex)
        {
            Logger.Error("Could not create tray icon.", ex);
            DisposeTray();
        }
    }

    private void DisposeTray()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _trayDrawingIcon?.Dispose();
        _trayDrawingIcon = null;
    }

    private void ExitApp()
    {
        if (_exitRequested)
        {
            return;
        }

        _exitRequested = true;
        _ticker.Stop();
        _clickThroughTimer.Stop();
        PersistGeometry();
        DisposeTray();
        Application.Current.Shutdown();
    }

    public void PrepareForSystemShutdown()
    {
        if (_exitRequested)
        {
            return;
        }

        _exitRequested = true;
        _ticker.Stop();
        _clickThroughTimer.Stop();
        PersistGeometry();
        DisposeTray();
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_exitRequested)
        {
            return;
        }

        e.Cancel = true;
        HideToTray();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (MenuPopup.IsOpen)
            {
                MenuPopup.IsOpen = false;
            }
            else
            {
                HideToTray();
            }
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Right or Key.Down or Key.PageDown or Key.Space)
        {
            _ = SwitchImageAsync(manual: true);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenPhotoFolder();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenSettings();
            e.Handled = true;
        }
    }

    private void ShowIntroHint()
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop
        };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(550)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(6200))));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(7100)),
            new CubicEase { EasingMode = EasingMode.EaseIn }));
        HintBar.BeginAnimation(OpacityProperty, animation);
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        HintBar.BeginAnimation(OpacityProperty, null);
        HintBar.Opacity = 0;

        var animation = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop
        };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2100))));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2600)),
            new CubicEase { EasingMode = EasingMode.EaseIn }));
        ToastBar.BeginAnimation(OpacityProperty, animation);
    }

    private static ImageBrush CreateGrainBrush()
    {
        const int size = 128;
        var pixels = new byte[size * size * 4];
        var random = new Random(20261128);

        for (var i = 0; i < size * size; i++)
        {
            var value = (byte)random.Next(160, 256);
            var alpha = (byte)random.Next(4, 14);
            var offset = i * 4;
            pixels[offset] = value;
            pixels[offset + 1] = value;
            pixels[offset + 2] = value;
            pixels[offset + 3] = alpha;
        }

        var bitmap = BitmapSource.Create(
            size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();

        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, size, size),
            Stretch = Stretch.Fill
        };
        brush.Freeze();
        return brush;
    }
}
