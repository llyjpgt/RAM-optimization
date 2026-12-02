using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace RamOptimization
{
    internal sealed class WpfPopupWindow : Window
    {
        private readonly Action _onOptimizeClick;
        private readonly Action<bool> _onAutoOptimizeChanged;
        private readonly Action<bool> _onAutoStartChanged;
        private readonly Action _onElevateClick;
        private readonly Action<GlassTier> _onGlassTierChanged;
        private readonly Action<ThemePreference> _onThemePreferenceChanged;
        private readonly Action _onExitClick;

        private readonly bool _isAdmin;
        private bool _isDarkMode;
        private bool _isOptimizing;
        private bool _autoOptimize;
        private bool _autoStart;
        private GlassTier _glassTier;
        private ThemePreference _themePreference;
        private MemorySnapshot _snapshot;
        private string _statusMessage;
        private DateTime _lastDeactivateUtc = DateTime.MinValue;

        // Unified floating Liquid Glass surface
        private LiquidGlassSurface _glassSurface;
        private ScaleTransform _enterScale;
        private TranslateTransform _enterTranslate;

        // 1. Header
        private TextBlock _titleText;
        private Ellipse _pressureDot;
        private TextBlock _pressureText;
        private Border _optimizePill;
        private ContentPresenter _optIconHost;
        private TextBlock _optPillText;
        private ScaleTransform _optScale;
        private DropShadowEffect _optShadow;
        private bool _optHovered;
        private bool _optPressed;

        // 2. Hero Telemetry (directly on glass, zero nested box!)
        private TextBlock _bigPctNum;
        private TextBlock _bigPctSign;
        private TextBlock _heroMetaLine;
        private TextBlock _heroFeedbackLine;

        private Canvas _ringCanvas;
        private Path _ringTrack;
        private Path _ringFill;
        private DropShadowEffect _ringGlow;
        private Ellipse[] _ringDots;

        // 3. Controls (directly on glass, clean macOS menu-bar rows!)
        private Border _divTop;
        private Border _divBottom;
        private ContentPresenter[] _rowIcons;
        private TextBlock[] _rowLabels;
        private TextBlock _autoOptTag;
        private MacSwitchControl _swAutoOpt;
        private MacSwitchControl _swAutoStart;
        private MacSegmentedControl _segTheme;
        private MacSegmentedControl _segTier;

        // 4. Native Menu Footer Rows
        private Border _rowAdmin;
        private ContentPresenter _adminIcon;
        private TextBlock _adminLabel;
        private TextBlock _adminHint;
        private bool _adminHovered;

        private Border _rowExit;
        private ContentPresenter _exitIcon;
        private TextBlock _exitLabel;
        private bool _exitHovered;

        private const double CardW = 318.0;
        private const double RingSize = 62.0;

        public WpfPopupWindow(
            bool isAdmin,
            bool autoOptimize,
            bool autoStart,
            GlassTier glassTier,
            ThemePreference themePreference,
            Action onOptimizeClick,
            Action<bool> onAutoOptimizeChanged,
            Action<bool> onAutoStartChanged,
            Action onElevateClick,
            Action<GlassTier> onGlassTierChanged,
            Action<ThemePreference> onThemePreferenceChanged,
            Action onExitClick)
        {
            _isAdmin = isAdmin;
            _autoOptimize = autoOptimize;
            _autoStart = autoStart;
            _glassTier = glassTier;
            _themePreference = themePreference;
            _onOptimizeClick = onOptimizeClick;
            _onAutoOptimizeChanged = onAutoOptimizeChanged;
            _onAutoStartChanged = onAutoStartChanged;
            _onElevateClick = onElevateClick;
            _onGlassTierChanged = onGlassTierChanged;
            _onThemePreferenceChanged = onThemePreferenceChanged;
            _onExitClick = onExitClick;

            _isDarkMode = WpfTheme.ResolveDarkMode(_themePreference);
            _snapshot = MemoryOptimizer.GetSnapshot();
            _statusMessage = "点击右上角「立即优化」释放闲置内存";

            WpfTheme.ConfigureFloatingGlassWindow(this);
            Title = "RAM optimization";
            if (WpfTheme.AppWindowIcon != null) Icon = WpfTheme.AppWindowIcon;
            Width = CardW + WpfTheme.ShadowMargin * 2.0;
            SizeToContent = SizeToContent.Height;
            FontFamily = WpfTheme.UiFontFamily;

            Content = BuildWindowRoot();
            ApplyTheme();
            RefreshDataVisuals();

            Deactivated += delegate
            {
                _lastDeactivateUtc = DateTime.UtcNow;
                Hide();
                _glassSurface.SetBackdropImage(null);
                NativeMethods.TrimSelfWorkingSet();
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    Hide();
                    _glassSurface.SetBackdropImage(null);
                    e.Handled = true;
                }
            };
        }

        public bool WasRecentlyDeactivated()
        {
            return (DateTime.UtcNow - _lastDeactivateUtc).TotalMilliseconds < 220;
        }

        public void SyncOptions(bool autoOptimize, bool autoStart, GlassTier tier, ThemePreference themePref)
        {
            _autoOptimize = autoOptimize;
            _autoStart = autoStart;
            _glassTier = tier;
            _themePreference = themePref;

            _swAutoOpt.SetChecked(autoOptimize, IsVisible);
            _swAutoStart.SetChecked(autoStart, IsVisible);
            _segTheme.SetSelectedIndex((int)themePref, IsVisible);
            _segTier.SetSelectedIndex((int)tier, IsVisible);

            bool darkNow = WpfTheme.ResolveDarkMode(_themePreference);
            if (darkNow != _isDarkMode)
            {
                _isDarkMode = darkNow;
                ApplyTheme();
            }
            else
            {
                _glassSurface.ApplyAppearance(_isDarkMode, _glassTier);
            }
        }

        public void UpdateState(MemorySnapshot snapshot, bool isOptimizing, string statusMessage)
        {
            _snapshot = snapshot ?? MemoryOptimizer.GetSnapshot();
            _isOptimizing = isOptimizing;
            if (!string.IsNullOrEmpty(statusMessage))
            {
                _statusMessage = statusMessage;
            }
            RefreshDataVisuals();
        }

        public void ShowNearTaskbar()
        {
            bool darkNow = WpfTheme.ResolveDarkMode(_themePreference);
            if (darkNow != _isDarkMode)
            {
                _isDarkMode = darkNow;
                ApplyTheme();
            }

            double cardH = _glassSurface.ActualHeight > 100 ? _glassSurface.ActualHeight : 362.0;

            System.Drawing.Point cur = System.Windows.Forms.Cursor.Position;
            System.Windows.Forms.Screen scr = System.Windows.Forms.Screen.FromPoint(cur);
            System.Drawing.Rectangle waPx = scr.WorkingArea;

            double dpiX = 1.0;
            double dpiY = 1.0;
            PresentationSource ps = PresentationSource.FromVisual(this);
            if (ps != null && ps.CompositionTarget != null)
            {
                dpiX = ps.CompositionTarget.TransformToDevice.M11;
                dpiY = ps.CompositionTarget.TransformToDevice.M22;
            }
            else
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiX = g.DpiX / 96.0;
                    dpiY = g.DpiY / 96.0;
                }
            }

            double waRight = waPx.Right / dpiX;
            double waBottom = waPx.Bottom / dpiY;
            double waLeft = waPx.Left / dpiX;
            double waTop = waPx.Top / dpiY;

            double edgeGap = 14.0;
            double cardLeft = waRight - CardW - edgeGap;
            double cardTop = waBottom - cardH - edgeGap;
            if (cardLeft < waLeft + edgeGap) cardLeft = waLeft + edgeGap;
            if (cardTop < waTop + edgeGap) cardTop = waTop + edgeGap;

            BitmapSource backdrop = WpfTheme.CaptureOverscanDesktopPx(cardLeft, cardTop, CardW, cardH, dpiX, dpiY);
            _glassSurface.SetBackdropImage(backdrop);

            Left = cardLeft - WpfTheme.ShadowMargin;
            Top = cardTop - WpfTheme.ShadowMargin;

            PlayEntranceAnimation();
            Show();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetForegroundWindow(hwnd);
            Activate();
        }

        private void PlayEntranceAnimation()
        {
            _enterScale.ScaleX = 0.96;
            _enterScale.ScaleY = 0.96;
            _enterTranslate.Y = 8.0;
            _glassSurface.Opacity = 0.0;

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Duration dur = new Duration(TimeSpan.FromMilliseconds(190));
            _enterScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
            _enterScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
            _enterTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8.0, 0.0, dur) { EasingFunction = ease });
            _glassSurface.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(140))));
        }

        public static void RenderPreviewToFile(
            string outputPath,
            bool darkMode,
            GlassTier tier,
            MemorySnapshot sampleSnap,
            string statusMsg,
            string wallpaperPath)
        {
            ThemePreference previewPref = darkMode ? ThemePreference.Dark : ThemePreference.Light;
            WpfPopupWindow temp = new WpfPopupWindow(false, true, true, tier, previewPref, null, null, null, null, null, null, null);
            temp._isDarkMode = darkMode;
            temp._glassTier = tier;
            temp._themePreference = previewPref;
            temp._snapshot = sampleSnap;
            temp._statusMessage = statusMsg;
            temp._segTheme.SetSelectedIndex((int)previewPref, false);
            temp.ApplyTheme();
            temp.RefreshDataVisuals();

            Grid host = temp.Content as Grid;
            temp.Content = null;
            if (host != null) host.Children.Clear();
            temp._glassSurface.Margin = new Thickness(0);

            WpfTheme.SaveCompositePreviewPng(temp._glassSurface, CardW, darkMode, wallpaperPath, outputPath);
            temp.Close();
        }

        private UIElement BuildWindowRoot()
        {
            Grid wrapper = new Grid();
            wrapper.Background = Brushes.Transparent;

            _glassSurface = new LiquidGlassSurface(22.0);
            _glassSurface.Width = CardW;
            _glassSurface.Margin = new Thickness(WpfTheme.ShadowMargin);
            _glassSurface.RenderTransformOrigin = new Point(0.5, 0.94);

            TransformGroup tg = new TransformGroup();
            _enterScale = new ScaleTransform(1.0, 1.0);
            _enterTranslate = new TranslateTransform(0.0, 0.0);
            tg.Children.Add(_enterScale);
            tg.Children.Add(_enterTranslate);
            _glassSurface.RenderTransform = tg;

            _glassSurface.BodyContent = BuildNativePopoverBody();
            wrapper.Children.Add(_glassSurface);
            return wrapper;
        }

        // Pure macOS 27 Native Menu Bar Popover (ZERO nested boxes, restrained single accent!)
        private UIElement BuildNativePopoverBody()
        {
            StackPanel root = new StackPanel();
            root.Orientation = Orientation.Vertical;

            // 1. Clean Top Header Bar
            Grid header = new Grid();
            header.Margin = new Thickness(16, 14, 14, 6);

            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;
            titleRow.VerticalAlignment = VerticalAlignment.Center;

            _titleText = new TextBlock();
            _titleText.Text = "RAM optimization";
            _titleText.FontFamily = WpfTheme.UiFontFamily;
            _titleText.FontSize = 13.8;
            _titleText.FontWeight = FontWeights.SemiBold;
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(_titleText);

            _pressureDot = new Ellipse();
            _pressureDot.Width = 5.5;
            _pressureDot.Height = 5.5;
            _pressureDot.VerticalAlignment = VerticalAlignment.Center;
            _pressureDot.Margin = new Thickness(8, 1, 5, 0);
            titleRow.Children.Add(_pressureDot);

            _pressureText = new TextBlock();
            _pressureText.FontFamily = WpfTheme.UiFontFamily;
            _pressureText.FontSize = 11.5;
            _pressureText.FontWeight = FontWeights.Medium;
            _pressureText.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(_pressureText);

            header.Children.Add(titleRow);

            // Native macOS 27 Over-Glass Translucent Capsule Button (blends seamlessly with Liquid Glass!)
            _optimizePill = new Border();
            _optimizePill.Height = 26;
            _optimizePill.CornerRadius = new CornerRadius(13);
            _optimizePill.Padding = new Thickness(10, 0, 11, 0);
            _optimizePill.BorderThickness = new Thickness(0.75);
            _optimizePill.HorizontalAlignment = HorizontalAlignment.Right;
            _optimizePill.VerticalAlignment = VerticalAlignment.Center;
            _optimizePill.Cursor = Cursors.Hand;
            _optimizePill.RenderTransformOrigin = new Point(0.5, 0.5);
            _optScale = new ScaleTransform(1.0, 1.0);
            _optimizePill.RenderTransform = _optScale;

            _optShadow = new DropShadowEffect();
            _optShadow.Color = Colors.Black;
            _optShadow.Direction = 270;
            _optShadow.ShadowDepth = 1;
            _optShadow.BlurRadius = 5;
            _optimizePill.Effect = _optShadow;

            StackPanel optStack = new StackPanel();
            optStack.Orientation = Orientation.Horizontal;
            optStack.VerticalAlignment = VerticalAlignment.Center;

            _optIconHost = new ContentPresenter();
            _optIconHost.VerticalAlignment = VerticalAlignment.Center;
            _optIconHost.Margin = new Thickness(0, 0, 4.5, 0);
            optStack.Children.Add(_optIconHost);

            _optPillText = new TextBlock();
            _optPillText.Text = "立即优化";
            _optPillText.FontFamily = WpfTheme.UiFontFamily;
            _optPillText.FontSize = 11.5;
            _optPillText.FontWeight = FontWeights.Medium;
            _optPillText.VerticalAlignment = VerticalAlignment.Center;
            optStack.Children.Add(_optPillText);

            _optimizePill.Child = optStack;

            _optimizePill.MouseEnter += delegate { _optHovered = true; UpdateOptimizePillAppearance(); };
            _optimizePill.MouseLeave += delegate
            {
                _optHovered = false;
                if (_optPressed && !_optimizePill.IsMouseCaptured)
                {
                    _optPressed = false;
                    AnimateOptScale(1.0);
                }
                UpdateOptimizePillAppearance();
            };
            _optimizePill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_isOptimizing) return;
                _optPressed = true;
                _optimizePill.CaptureMouse();
                AnimateOptScale(0.94);
                UpdateOptimizePillAppearance();
                e.Handled = true;
            };
            _optimizePill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_optPressed) return;
                _optPressed = false;
                _optimizePill.ReleaseMouseCapture();
                AnimateOptScale(1.0);
                UpdateOptimizePillAppearance();
                Point pt = e.GetPosition(_optimizePill);
                if (!_isOptimizing && pt.X >= 0 && pt.X <= _optimizePill.ActualWidth && pt.Y >= 0 && pt.Y <= _optimizePill.ActualHeight)
                {
                    if (_onOptimizeClick != null) _onOptimizeClick();
                }
                e.Handled = true;
            };

            header.Children.Add(_optimizePill);
            root.Children.Add(header);

            // 2. Hero Telemetry (Pure Typography + Single Emblematic Ring, ZERO duplicate bar!)
            Grid hero = new Grid();
            hero.Margin = new Thickness(16, 4, 16, 12);
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RingSize + 4) });

            StackPanel heroLeft = new StackPanel();
            heroLeft.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(heroLeft, 0);

            StackPanel bigRow = new StackPanel();
            bigRow.Orientation = Orientation.Horizontal;

            _bigPctNum = new TextBlock();
            _bigPctNum.FontFamily = WpfTheme.UiFontFamily;
            _bigPctNum.FontSize = 38.0;
            _bigPctNum.FontWeight = FontWeights.SemiBold;
            _bigPctNum.LineHeight = 40.0;
            _bigPctNum.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            bigRow.Children.Add(_bigPctNum);

            _bigPctSign = new TextBlock();
            _bigPctSign.Text = "%";
            _bigPctSign.FontFamily = WpfTheme.UiFontFamily;
            _bigPctSign.FontSize = 16.0;
            _bigPctSign.FontWeight = FontWeights.Medium;
            _bigPctSign.VerticalAlignment = VerticalAlignment.Bottom;
            _bigPctSign.Margin = new Thickness(2, 0, 0, 5);
            bigRow.Children.Add(_bigPctSign);
            heroLeft.Children.Add(bigRow);

            _heroMetaLine = new TextBlock();
            _heroMetaLine.FontFamily = WpfTheme.UiFontFamily;
            _heroMetaLine.FontSize = 11.4;
            _heroMetaLine.Margin = new Thickness(0, 4, 0, 0);
            heroLeft.Children.Add(_heroMetaLine);

            _heroFeedbackLine = new TextBlock();
            _heroFeedbackLine.FontFamily = WpfTheme.UiFontFamily;
            _heroFeedbackLine.FontSize = 10.6;
            _heroFeedbackLine.Margin = new Thickness(0, 3, 0, 0);
            _heroFeedbackLine.TextTrimming = TextTrimming.CharacterEllipsis;
            heroLeft.Children.Add(_heroFeedbackLine);

            hero.Children.Add(heroLeft);

            UIElement ring = BuildEmblemRing();
            Grid.SetColumn(ring, 1);
            hero.Children.Add(ring);

            root.Children.Add(hero);

            // Hairline Divider 1
            _divTop = new Border();
            _divTop.Height = 0.75;
            _divTop.Margin = new Thickness(16, 0, 16, 6);
            root.Children.Add(_divTop);

            // 3. Clean Native macOS Menu-Bar Control Rows (NO nested box!)
            _rowIcons = new ContentPresenter[4];
            _rowLabels = new TextBlock[4];

            StackPanel autoOptLeft = new StackPanel();
            autoOptLeft.Orientation = Orientation.Horizontal;
            autoOptLeft.VerticalAlignment = VerticalAlignment.Center;
            _rowLabels[0] = CreateRowLabel("自动优化");
            autoOptLeft.Children.Add(_rowLabels[0]);
            _autoOptTag = new TextBlock();
            _autoOptTag.Text = "≥85%";
            _autoOptTag.FontFamily = WpfTheme.UiFontFamily;
            _autoOptTag.FontSize = 10.6;
            _autoOptTag.Margin = new Thickness(5, 1, 0, 0);
            _autoOptTag.VerticalAlignment = VerticalAlignment.Center;
            autoOptLeft.Children.Add(_autoOptTag);

            _swAutoOpt = new MacSwitchControl(_autoOptimize, _isDarkMode);
            _swAutoOpt.CheckedChanged += delegate(bool val)
            {
                _autoOptimize = val;
                if (_onAutoOptimizeChanged != null) _onAutoOptimizeChanged(val);
            };
            root.Children.Add(BuildControlRow(0, autoOptLeft, _swAutoOpt));

            _swAutoStart = new MacSwitchControl(_autoStart, _isDarkMode);
            _swAutoStart.CheckedChanged += delegate(bool val)
            {
                _autoStart = val;
                if (_onAutoStartChanged != null) _onAutoStartChanged(val);
            };
            _rowLabels[1] = CreateRowLabel("开机自启");
            root.Children.Add(BuildControlRow(1, _rowLabels[1], _swAutoStart));

            _segTheme = new MacSegmentedControl(new string[] { "自动", "浅色", "深色" }, (int)_themePreference, _isDarkMode);
            _segTheme.SelectionChanged += delegate(int idx)
            {
                _themePreference = (ThemePreference)idx;
                bool nextDark = WpfTheme.ResolveDarkMode(_themePreference);
                if (nextDark != _isDarkMode)
                {
                    _isDarkMode = nextDark;
                    ApplyTheme();
                }
                if (_onThemePreferenceChanged != null) _onThemePreferenceChanged(_themePreference);
            };
            _rowLabels[2] = CreateRowLabel("外观");
            root.Children.Add(BuildControlRow(2, _rowLabels[2], _segTheme));

            _segTier = new MacSegmentedControl(new string[] { "通透", "标准", "着色" }, (int)_glassTier, _isDarkMode);
            _segTier.SelectionChanged += delegate(int idx)
            {
                _glassTier = (GlassTier)idx;
                _glassSurface.ApplyAppearance(_isDarkMode, _glassTier);
                if (_onGlassTierChanged != null) _onGlassTierChanged(_glassTier);
            };
            _rowLabels[3] = CreateRowLabel("液态玻璃");
            root.Children.Add(BuildControlRow(3, _rowLabels[3], _segTier));

            // Hairline Divider 2
            _divBottom = new Border();
            _divBottom.Height = 0.75;
            _divBottom.Margin = new Thickness(16, 6, 16, 5);
            root.Children.Add(_divBottom);

            // 4. Native macOS Menu Footer Actions (same smooth hover pill as right-click menu!)
            StackPanel footerStack = new StackPanel();
            footerStack.Margin = new Thickness(7, 0, 7, 8);

            _rowAdmin = BuildMenuActionRow(
                _isAdmin ? "已启用管理员深度清理" : "管理员深度清理",
                _isAdmin ? "已提权" : "UAC",
                out _adminIcon,
                out _adminLabel,
                out _adminHint);
            if (!_isAdmin)
            {
                _rowAdmin.Cursor = Cursors.Hand;
                _rowAdmin.MouseEnter += delegate { _adminHovered = true; UpdateFooterRowVisuals(); };
                _rowAdmin.MouseLeave += delegate { _adminHovered = false; UpdateFooterRowVisuals(); };
                _rowAdmin.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    Hide();
                    if (_onElevateClick != null) _onElevateClick();
                    e.Handled = true;
                };
            }
            footerStack.Children.Add(_rowAdmin);

            TextBlock unusedHint;
            _rowExit = BuildMenuActionRow("退出 RAM optimization", "", out _exitIcon, out _exitLabel, out unusedHint);
            _rowExit.Cursor = Cursors.Hand;
            _rowExit.MouseEnter += delegate { _exitHovered = true; UpdateFooterRowVisuals(); };
            _rowExit.MouseLeave += delegate { _exitHovered = false; UpdateFooterRowVisuals(); };
            _rowExit.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                Hide();
                if (_onExitClick != null) _onExitClick();
                e.Handled = true;
            };
            footerStack.Children.Add(_rowExit);

            root.Children.Add(footerStack);
            return root;
        }

        private UIElement BuildEmblemRing()
        {
            _ringCanvas = new Canvas();
            _ringCanvas.Width = RingSize;
            _ringCanvas.Height = RingSize;
            _ringCanvas.HorizontalAlignment = HorizontalAlignment.Right;
            _ringCanvas.VerticalAlignment = VerticalAlignment.Center;

            double cx = RingSize / 2.0;
            double cy = RingSize / 2.0 - 1.0;
            double r = 25.0;

            _ringTrack = new Path();
            _ringTrack.StrokeThickness = 5.5;
            _ringTrack.StrokeStartLineCap = PenLineCap.Round;
            _ringTrack.StrokeEndLineCap = PenLineCap.Round;
            _ringTrack.Data = WpfTheme.BuildArcGeometry(cx, cy, r, 145.0, 250.0);
            _ringCanvas.Children.Add(_ringTrack);

            _ringGlow = new DropShadowEffect();
            _ringGlow.ShadowDepth = 0;
            _ringGlow.BlurRadius = 8;
            _ringGlow.Opacity = 0.35;

            _ringFill = new Path();
            _ringFill.StrokeThickness = 5.5;
            _ringFill.StrokeStartLineCap = PenLineCap.Round;
            _ringFill.StrokeEndLineCap = PenLineCap.Round;
            _ringFill.Effect = _ringGlow;
            _ringCanvas.Children.Add(_ringFill);

            // 4 Curved Bottom Indicator Dots (ordered left-to-right)
            double[] dotAngles = new double[] { 114.0, 98.0, 82.0, 66.0 };
            _ringDots = new Ellipse[4];
            for (int i = 0; i < 4; i++)
            {
                double rad = dotAngles[i] * Math.PI / 180.0;
                double dx = cx + r * Math.Cos(rad);
                double dy = cy + r * Math.Sin(rad);
                Ellipse dot = new Ellipse();
                dot.Width = 3.6;
                dot.Height = 3.6;
                Canvas.SetLeft(dot, dx - 1.8);
                Canvas.SetTop(dot, dy - 1.8);
                _ringDots[i] = dot;
                _ringCanvas.Children.Add(dot);
            }

            return _ringCanvas;
        }

        private TextBlock CreateRowLabel(string text)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontFamily = WpfTheme.UiFontFamily;
            tb.FontSize = 12.5;
            tb.FontWeight = FontWeights.Normal;
            tb.VerticalAlignment = VerticalAlignment.Center;
            return tb;
        }

        private Grid BuildControlRow(int idx, UIElement labelElement, UIElement rightControl)
        {
            Grid g = new Grid();
            g.Height = 34;
            g.Margin = new Thickness(16, 0, 14, 0);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            ContentPresenter iconHost = new ContentPresenter();
            iconHost.HorizontalAlignment = HorizontalAlignment.Left;
            iconHost.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(iconHost, 0);
            g.Children.Add(iconHost);
            _rowIcons[idx] = iconHost;

            Grid.SetColumn(labelElement, 1);
            g.Children.Add(labelElement);

            FrameworkElement fe = rightControl as FrameworkElement;
            if (fe != null)
            {
                fe.HorizontalAlignment = HorizontalAlignment.Right;
                fe.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(rightControl, 2);
            g.Children.Add(rightControl);

            return g;
        }

        private Border BuildMenuActionRow(
            string label,
            string hint,
            out ContentPresenter iconOut,
            out TextBlock labelOut,
            out TextBlock hintOut)
        {
            Border b = new Border();
            b.Height = 28;
            b.CornerRadius = new CornerRadius(8);
            b.Padding = new Thickness(9, 0, 9, 0);
            b.Background = Brushes.Transparent;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            iconOut = new ContentPresenter();
            iconOut.HorizontalAlignment = HorizontalAlignment.Left;
            iconOut.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(iconOut, 0);
            g.Children.Add(iconOut);

            labelOut = new TextBlock();
            labelOut.Text = label;
            labelOut.FontFamily = WpfTheme.UiFontFamily;
            labelOut.FontSize = 12.4;
            labelOut.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(labelOut, 1);
            g.Children.Add(labelOut);

            hintOut = new TextBlock();
            hintOut.Text = hint;
            hintOut.FontFamily = WpfTheme.UiFontFamily;
            hintOut.FontSize = 10.8;
            hintOut.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hintOut, 2);
            g.Children.Add(hintOut);

            b.Child = g;
            return b;
        }

        private void ApplyTheme()
        {
            _glassSurface.ApplyAppearance(_isDarkMode, _glassTier);

            Brush primaryFg = new SolidColorBrush(WpfTheme.GetPrimaryLabel(_isDarkMode));
            Brush secondaryFg = new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode));
            Brush tertiaryFg = new SolidColorBrush(WpfTheme.GetTertiaryLabel(_isDarkMode));
            Brush hairline = new SolidColorBrush(WpfTheme.GetHairline(_isDarkMode));

            _titleText.Foreground = primaryFg;
            _bigPctNum.Foreground = primaryFg;
            _bigPctSign.Foreground = secondaryFg;
            _heroMetaLine.Foreground = secondaryFg;

            _ringTrack.Stroke = new SolidColorBrush(_isDarkMode ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0));

            _divTop.Background = hairline;
            _divBottom.Background = hairline;

            string[] kinds = new string[] { "auto", "rocket", "appearance", "glass" };
            for (int i = 0; i < 4; i++)
            {
                _rowLabels[i].Foreground = primaryFg;
                _rowIcons[i].Content = WpfTheme.CreateSymbolIcon(kinds[i], 13.5, secondaryFg);
            }
            _autoOptTag.Foreground = tertiaryFg;

            _swAutoOpt.ApplyTheme(_isDarkMode);
            _swAutoStart.ApplyTheme(_isDarkMode);
            _segTheme.ApplyTheme(_isDarkMode);
            _segTier.ApplyTheme(_isDarkMode);

            UpdateOptimizePillAppearance();
            UpdateFooterRowVisuals();
            RefreshDataVisuals();
        }

        private void UpdateOptimizePillAppearance()
        {
            Color accent = WpfTheme.GetAccentBlue(_isDarkMode);
            if (_isDarkMode)
            {
                byte aTop = _isOptimizing ? (byte)28 : (_optPressed ? (byte)42 : (_optHovered ? (byte)76 : (byte)52));
                byte aBot = _isOptimizing ? (byte)18 : (_optPressed ? (byte)30 : (_optHovered ? (byte)54 : (byte)34));
                _optimizePill.Background = new LinearGradientBrush(
                    Color.FromArgb(aTop, 255, 255, 255),
                    Color.FromArgb(aBot, 255, 255, 255),
                    90.0);

                LinearGradientBrush rim = new LinearGradientBrush(
                    Color.FromArgb(_optHovered ? (byte)128 : (byte)86, 255, 255, 255),
                    Color.FromArgb(24, 255, 255, 255),
                    135.0);
                _optimizePill.BorderBrush = rim;
                _optShadow.Opacity = 0.22;
            }
            else
            {
                byte aTop = _isOptimizing ? (byte)160 : (_optPressed ? (byte)195 : (_optHovered ? (byte)252 : (byte)230));
                byte aBot = _isOptimizing ? (byte)140 : (_optPressed ? (byte)175 : (_optHovered ? (byte)242 : (byte)204));
                _optimizePill.Background = new LinearGradientBrush(
                    Color.FromArgb(aTop, 255, 255, 255),
                    Color.FromArgb(aBot, 246, 248, 252),
                    90.0);

                LinearGradientBrush rim = new LinearGradientBrush(
                    Color.FromArgb(235, 255, 255, 255),
                    Color.FromArgb(30, 0, 0, 0),
                    135.0);
                _optimizePill.BorderBrush = rim;
                _optShadow.Opacity = 0.10;
            }

            Brush labelFg = _isOptimizing
                ? new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode))
                : new SolidColorBrush(WpfTheme.GetPrimaryLabel(_isDarkMode));
            Brush iconFg = _isOptimizing
                ? new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode))
                : new SolidColorBrush(_isDarkMode ? WpfTheme.BlueCyanDark : accent);

            _optPillText.Foreground = labelFg;
            _optPillText.Text = _isOptimizing ? "优化中…" : "立即优化";
            _optIconHost.Content = WpfTheme.CreateSymbolIcon("bolt", 11.5, iconFg);
        }

        private void UpdateFooterRowVisuals()
        {
            // Admin row
            if (_adminHovered && !_isAdmin)
            {
                _rowAdmin.Background = new SolidColorBrush(WpfTheme.MenuSelectBlue);
                _adminLabel.Foreground = Brushes.White;
                _adminHint.Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                _adminIcon.Content = WpfTheme.CreateSymbolIcon("shield", 13.5, Brushes.White);
            }
            else
            {
                _rowAdmin.Background = Brushes.Transparent;
                Brush fg = _isAdmin
                    ? new SolidColorBrush(WpfTheme.GetGreen(_isDarkMode))
                    : new SolidColorBrush(WpfTheme.GetPrimaryLabel(_isDarkMode));
                Brush iconFg = _isAdmin ? fg : new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode));
                _adminLabel.Foreground = fg;
                _adminHint.Foreground = new SolidColorBrush(WpfTheme.GetTertiaryLabel(_isDarkMode));
                _adminIcon.Content = WpfTheme.CreateSymbolIcon("shield", 13.5, iconFg);
            }

            // Exit row (calm neutral at rest, Apple Red capsule only on hover!)
            if (_exitHovered)
            {
                _rowExit.Background = new SolidColorBrush(WpfTheme.GetRed(_isDarkMode));
                _exitLabel.Foreground = Brushes.White;
                _exitIcon.Content = WpfTheme.CreateSymbolIcon("power", 13.5, Brushes.White);
            }
            else
            {
                _rowExit.Background = Brushes.Transparent;
                Brush fg = new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode));
                _exitLabel.Foreground = fg;
                _exitIcon.Content = WpfTheme.CreateSymbolIcon("power", 13.5, fg);
            }
        }

        private void AnimateOptScale(double target)
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Duration dur = new Duration(TimeSpan.FromMilliseconds(100));
            _optScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(target, dur) { EasingFunction = ease });
            _optScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(target, dur) { EasingFunction = ease });
        }

        private void RefreshDataVisuals()
        {
            uint pct = _snapshot != null ? _snapshot.MemoryLoadPercent : 0u;
            double clamped = Math.Min(100.0, (double)pct);
            Color statusCol = WpfTheme.GetStatusColor(pct, _isOptimizing, _isDarkMode);
            Brush arcBrush = WpfTheme.CreateStatusArcBrush(pct, _isOptimizing, _isDarkMode);
            Brush statusSolid = new SolidColorBrush(statusCol);

            double cx = RingSize / 2.0;
            double cy = RingSize / 2.0 - 1.0;
            double r = 25.0;

            _ringFill.Stroke = arcBrush;
            _ringFill.Data = WpfTheme.BuildArcGeometry(cx, cy, r, 145.0, (clamped / 100.0) * 250.0);
            _ringGlow.Color = statusCol;
            _ringGlow.Opacity = _isDarkMode ? 0.38 : 0.22;

            int litDots = clamped >= 75 ? 4 : (clamped >= 50 ? 3 : (clamped >= 25 ? 2 : 1));
            Brush dimDot = new SolidColorBrush(_isDarkMode ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0));
            for (int i = 0; i < _ringDots.Length; i++)
            {
                _ringDots[i].Fill = (i < litDots) ? statusSolid : dimDot;
            }

            string pressureLabel;
            Color pressureColor;
            if (_isOptimizing)
            {
                pressureLabel = "正在优化";
                pressureColor = WpfTheme.GetAccentBlue(_isDarkMode);
            }
            else if (pct >= 85)
            {
                pressureLabel = "紧张";
                pressureColor = WpfTheme.GetRed(_isDarkMode);
            }
            else if (pct >= 70)
            {
                pressureLabel = "偏高";
                pressureColor = WpfTheme.GetOrange(_isDarkMode);
            }
            else
            {
                pressureLabel = "充裕";
                pressureColor = WpfTheme.GetGreen(_isDarkMode);
            }

            _pressureDot.Fill = new SolidColorBrush(pressureColor);
            _pressureText.Text = pressureLabel;
            _pressureText.Foreground = new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode));

            _bigPctNum.Text = _isOptimizing ? "…" : pct.ToString();
            _bigPctSign.Visibility = _isOptimizing ? Visibility.Collapsed : Visibility.Visible;

            if (_snapshot != null)
            {
                _heroMetaLine.Text = string.Format(
                    "已用 {0} · 可用 {1} / {2}",
                    MemoryOptimizer.FormatSize(_snapshot.UsedPhysicalBytes),
                    MemoryOptimizer.FormatSize(_snapshot.AvailablePhysicalBytes),
                    MemoryOptimizer.FormatSize(_snapshot.TotalPhysicalBytes));
            }

            _heroFeedbackLine.Text = _statusMessage;
            _heroFeedbackLine.Foreground = _isOptimizing
                ? statusSolid
                : new SolidColorBrush(WpfTheme.GetTertiaryLabel(_isDarkMode));

            UpdateOptimizePillAppearance();
        }
    }
}
