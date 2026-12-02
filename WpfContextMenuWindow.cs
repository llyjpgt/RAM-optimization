using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace RamOptimization
{
    internal sealed class WpfContextMenuWindow : Window
    {
        private enum MenuAction
        {
            OptimizeNow,
            OpenPanel,
            ToggleAutoOptimize,
            ElevateAdmin,
            ToggleAutoStart,
            ExitApp
        }

        private sealed class RowUi
        {
            public MenuAction Action;
            public string SymbolKind;
            public Border Container;
            public Path CheckPath;
            public ContentPresenter IconHost;
            public TextBlock Label;
            public TextBlock Hint;
            public bool Enabled;
            public bool Checked;
            public bool IsAccent;
            public bool IsDestructive;
            public bool IsAdminConfirmed;
        }

        private readonly Action _onOptimize;
        private readonly Action _onOpenPanel;
        private readonly Action<bool> _onToggleAutoOptimize;
        private readonly Action _onElevate;
        private readonly Action<bool> _onToggleAutoStart;
        private readonly Action _onExit;

        private LiquidGlassSurface _glassSurface;
        private ScaleTransform _enterScale;
        private TextBlock _headerText;
        private Border _headerDivider;
        private Border[] _sectionDividers;
        private RowUi[] _rows;

        private bool _isDarkMode;
        private GlassTier _glassTier = GlassTier.Regular;
        private ThemePreference _themePreference = ThemePreference.Auto;
        private int _hoveredIndex = -1;
        private DateTime _lastDeactivateUtc = DateTime.MinValue;
        private bool _autoOptimize;
        private bool _autoStart;

        private const double MenuW = 236.0;
        private const double MenuShadowPad = 24.0;

        public WpfContextMenuWindow(
            Action onOptimize,
            Action onOpenPanel,
            Action<bool> onToggleAutoOptimize,
            Action onElevate,
            Action<bool> onToggleAutoStart,
            Action onExit)
        {
            _onOptimize = onOptimize;
            _onOpenPanel = onOpenPanel;
            _onToggleAutoOptimize = onToggleAutoOptimize;
            _onElevate = onElevate;
            _onToggleAutoStart = onToggleAutoStart;
            _onExit = onExit;

            _isDarkMode = WpfTheme.ResolveDarkMode(_themePreference);

            WpfTheme.ConfigureFloatingGlassWindow(this);
            Title = "RAM optimization";
            if (WpfTheme.AppWindowIcon != null) Icon = WpfTheme.AppWindowIcon;
            Width = MenuW + MenuShadowPad * 2.0;
            SizeToContent = SizeToContent.Height;
            FontFamily = WpfTheme.UiFontFamily;

            Content = BuildWindowRoot();
            ApplyTheme();

            Deactivated += delegate
            {
                _lastDeactivateUtc = DateTime.UtcNow;
                SetHoveredIndex(-1);
                Hide();
                _glassSurface.SetBackdropImage(null);
                NativeMethods.TrimSelfWorkingSet();
            };
            PreviewKeyDown += OnMenuKeyDown;
        }

        public bool WasRecentlyDeactivated()
        {
            return (DateTime.UtcNow - _lastDeactivateUtc).TotalMilliseconds < 220;
        }

        public void SetGlassTier(GlassTier tier)
        {
            _glassTier = tier;
            _glassSurface.ApplyAppearance(_isDarkMode, _glassTier);
        }

        public void SetThemePreference(ThemePreference themePref)
        {
            _themePreference = themePref;
            _isDarkMode = WpfTheme.ResolveDarkMode(_themePreference);
            ApplyTheme();
        }

        public void ShowAtCursor(
            System.Drawing.Point screenPx,
            MemorySnapshot snapshot,
            bool isOptimizing,
            bool autoOptimize,
            bool autoStart,
            bool isAdmin,
            GlassTier tier,
            ThemePreference themePref)
        {
            _themePreference = themePref;
            _isDarkMode = WpfTheme.ResolveDarkMode(_themePreference);
            _glassTier = tier;

            PrepareState(snapshot, isOptimizing, autoOptimize, autoStart, isAdmin);
            ApplyTheme();

            double menuH = _glassSurface.ActualHeight > 80 ? _glassSurface.ActualHeight : 219.0;

            System.Windows.Forms.Screen scr = System.Windows.Forms.Screen.FromPoint(screenPx);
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

            double curX = screenPx.X / dpiX;
            double curY = screenPx.Y / dpiY;
            double waLeft = waPx.Left / dpiX;
            double waTop = waPx.Top / dpiY;
            double waRight = waPx.Right / dpiX;
            double waBottom = waPx.Bottom / dpiY;
            double margin = 10.0;

            double menuLeft = curX - MenuW + 12.0;
            double menuTop = curY - menuH - 8.0;
            if (menuLeft + MenuW > waRight - margin) menuLeft = waRight - MenuW - margin;
            if (menuLeft < waLeft + margin) menuLeft = waLeft + margin;
            if (menuTop < waTop + margin) menuTop = curY + 8.0;
            if (menuTop + menuH > waBottom - margin) menuTop = waBottom - menuH - margin;

            BitmapSource backdrop = WpfTheme.CaptureOverscanDesktopPx(menuLeft, menuTop, MenuW, menuH, dpiX, dpiY);
            _glassSurface.SetBackdropImage(backdrop);

            Left = menuLeft - MenuShadowPad;
            Top = menuTop - MenuShadowPad;

            _enterScale.ScaleX = 0.96;
            _enterScale.ScaleY = 0.96;
            _glassSurface.Opacity = 0.0;
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Duration dur = new Duration(TimeSpan.FromMilliseconds(150));
            _enterScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
            _enterScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
            _glassSurface.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(120))));

            Show();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetForegroundWindow(hwnd);
            Activate();
        }

        public static void RenderPreviewToFile(
            string outputPath,
            bool darkMode,
            GlassTier tier,
            MemorySnapshot sampleSnap,
            int hoveredIdx,
            string wallpaperPath)
        {
            WpfContextMenuWindow temp = new WpfContextMenuWindow(null, null, null, null, null, null);
            temp._isDarkMode = darkMode;
            temp._glassTier = tier;
            temp.PrepareState(sampleSnap, false, true, true, false);
            temp.ApplyTheme();
            temp.SetHoveredIndex(hoveredIdx);

            Grid host = temp.Content as Grid;
            temp.Content = null;
            if (host != null) host.Children.Clear();
            temp._glassSurface.Margin = new Thickness(0);

            WpfTheme.SaveCompositePreviewPng(temp._glassSurface, MenuW, darkMode, wallpaperPath, outputPath);
            temp.Close();
        }

        private UIElement BuildWindowRoot()
        {
            Grid wrapper = new Grid();
            wrapper.Background = Brushes.Transparent;

            _glassSurface = new LiquidGlassSurface(16.0);
            _glassSurface.Width = MenuW;
            _glassSurface.Margin = new Thickness(MenuShadowPad);
            _glassSurface.RenderTransformOrigin = new Point(0.85, 0.95);
            _enterScale = new ScaleTransform(1.0, 1.0);
            _glassSurface.RenderTransform = _enterScale;

            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            stack.Margin = new Thickness(6, 7, 6, 7);

            _headerText = new TextBlock();
            _headerText.FontFamily = WpfTheme.UiFontFamily;
            _headerText.FontSize = 11.0;
            _headerText.FontWeight = FontWeights.SemiBold;
            _headerText.Margin = new Thickness(10, 2, 10, 5);
            stack.Children.Add(_headerText);

            _headerDivider = CreateSeparator(0, 4);
            stack.Children.Add(_headerDivider);

            _rows = new RowUi[6];
            _sectionDividers = new Border[2];

            _rows[0] = BuildRow(0, MenuAction.OptimizeNow, "bolt", "立即优化内存", "双击");
            _rows[1] = BuildRow(1, MenuAction.OpenPanel, "gauge", "打开内存面板", "左键");
            stack.Children.Add(_rows[0].Container);
            stack.Children.Add(_rows[1].Container);

            _sectionDividers[0] = CreateSeparator(4, 4);
            stack.Children.Add(_sectionDividers[0]);

            _rows[2] = BuildRow(2, MenuAction.ToggleAutoOptimize, "auto", "自动优化", "≥85%");
            _rows[3] = BuildRow(3, MenuAction.ElevateAdmin, "shield", "管理员深度清理", "UAC");
            _rows[4] = BuildRow(4, MenuAction.ToggleAutoStart, "rocket", "开机自启动", "");
            stack.Children.Add(_rows[2].Container);
            stack.Children.Add(_rows[3].Container);
            stack.Children.Add(_rows[4].Container);

            _sectionDividers[1] = CreateSeparator(4, 4);
            stack.Children.Add(_sectionDividers[1]);

            _rows[5] = BuildRow(5, MenuAction.ExitApp, "power", "退出 RAM optimization", "");
            stack.Children.Add(_rows[5].Container);

            _glassSurface.BodyContent = stack;
            wrapper.Children.Add(_glassSurface);
            return wrapper;
        }

        private RowUi BuildRow(int index, MenuAction action, string symbolKind, string label, string hint)
        {
            RowUi row = new RowUi();
            row.Action = action;
            row.SymbolKind = symbolKind;

            Border b = new Border();
            b.Height = 27;
            b.CornerRadius = new CornerRadius(8);
            b.Padding = new Thickness(6, 0, 9, 0);
            b.Background = Brushes.Transparent;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Path chk = new Path();
            chk.StrokeThickness = 1.65;
            chk.StrokeStartLineCap = PenLineCap.Round;
            chk.StrokeEndLineCap = PenLineCap.Round;
            chk.StrokeLineJoin = PenLineJoin.Round;
            chk.Data = Geometry.Parse("M 1,5.5 L 4,8.5 L 9.5,2");
            chk.HorizontalAlignment = HorizontalAlignment.Center;
            chk.VerticalAlignment = VerticalAlignment.Center;
            chk.Visibility = Visibility.Hidden;
            Grid.SetColumn(chk, 0);
            g.Children.Add(chk);

            ContentPresenter iconHost = new ContentPresenter();
            iconHost.HorizontalAlignment = HorizontalAlignment.Center;
            iconHost.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(iconHost, 1);
            g.Children.Add(iconHost);

            TextBlock lbl = new TextBlock();
            lbl.Text = label;
            lbl.FontFamily = WpfTheme.UiFontFamily;
            lbl.FontSize = 12.4;
            lbl.Margin = new Thickness(4, 0, 6, 0);
            lbl.VerticalAlignment = VerticalAlignment.Center;
            lbl.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(lbl, 2);
            g.Children.Add(lbl);

            TextBlock hnt = new TextBlock();
            hnt.Text = hint;
            hnt.FontFamily = WpfTheme.UiFontFamily;
            hnt.FontSize = 10.8;
            hnt.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hnt, 3);
            g.Children.Add(hnt);

            b.Child = g;

            int captured = index;
            b.MouseEnter += delegate { SetHoveredIndex(captured); };
            b.MouseLeave += delegate { if (_hoveredIndex == captured) SetHoveredIndex(-1); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                InvokeAction(captured);
                e.Handled = true;
            };

            row.Container = b;
            row.CheckPath = chk;
            row.IconHost = iconHost;
            row.Label = lbl;
            row.Hint = hnt;
            return row;
        }

        private Border CreateSeparator(double topMargin, double bottomMargin)
        {
            Border b = new Border();
            b.Height = 0.75;
            b.Margin = new Thickness(10, topMargin, 10, bottomMargin);
            return b;
        }

        private void PrepareState(MemorySnapshot snap, bool isOptimizing, bool autoOptimize, bool autoStart, bool isAdmin)
        {
            _autoOptimize = autoOptimize;
            _autoStart = autoStart;
            _hoveredIndex = -1;

            if (snap != null)
            {
                _headerText.Text = string.Format(
                    "内存 {0}% · 可用 {1}",
                    snap.MemoryLoadPercent,
                    MemoryOptimizer.FormatSize(snap.AvailablePhysicalBytes));
            }
            else
            {
                _headerText.Text = "RAM optimization";
            }

            _rows[0].Label.Text = isOptimizing ? "正在优化内存…" : "立即优化内存";
            _rows[0].Hint.Text = isOptimizing ? "" : "双击";
            _rows[0].Enabled = !isOptimizing;
            _rows[0].IsAccent = true;
            _rows[0].Checked = false;

            _rows[1].Enabled = true;
            _rows[1].Checked = false;

            _rows[2].Enabled = true;
            _rows[2].Checked = autoOptimize;

            _rows[3].Label.Text = isAdmin ? "已以管理员运行" : "管理员深度清理";
            _rows[3].Hint.Text = isAdmin ? "已提权" : "UAC";
            _rows[3].Enabled = !isAdmin;
            _rows[3].Checked = isAdmin;
            _rows[3].IsAdminConfirmed = isAdmin;

            _rows[4].Enabled = true;
            _rows[4].Checked = autoStart;

            _rows[5].Enabled = true;
            _rows[5].IsDestructive = true;
            _rows[5].Checked = false;
        }

        private void ApplyTheme()
        {
            _glassSurface.ApplyAppearance(_isDarkMode, _glassTier);
            _headerText.Foreground = new SolidColorBrush(WpfTheme.GetSecondaryLabel(_isDarkMode));
            Brush sepBrush = new SolidColorBrush(WpfTheme.GetHairline(_isDarkMode));
            _headerDivider.Background = sepBrush;
            for (int i = 0; i < _sectionDividers.Length; i++)
            {
                _sectionDividers[i].Background = sepBrush;
            }
            RefreshAllRowVisuals();
        }

        private void SetHoveredIndex(int index)
        {
            if (index >= 0 && index < _rows.Length && !_rows[index].Enabled)
            {
                index = -1;
            }
            if (_hoveredIndex == index) return;
            _hoveredIndex = index;
            RefreshAllRowVisuals();
        }

        private void RefreshAllRowVisuals()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                RefreshRowVisual(_rows[i], i == _hoveredIndex);
            }
        }

        private void RefreshRowVisual(RowUi row, bool selected)
        {
            if (selected && row.Enabled)
            {
                Color bgCol = row.IsDestructive ? WpfTheme.GetRed(_isDarkMode) : WpfTheme.MenuSelectBlue;
                row.Container.Background = new SolidColorBrush(bgCol);
            }
            else
            {
                row.Container.Background = Brushes.Transparent;
            }

            row.Container.Cursor = row.Enabled ? Cursors.Hand : Cursors.Arrow;

            Color fg;
            Color hintFg;
            if (selected && row.Enabled)
            {
                fg = Colors.White;
                hintFg = Color.FromArgb(220, 255, 255, 255);
            }
            else if (!row.Enabled)
            {
                fg = row.IsAdminConfirmed
                    ? WpfTheme.GetGreen(_isDarkMode)
                    : (_isDarkMode ? Color.FromArgb(100, 255, 255, 255) : Color.FromArgb(100, 0, 0, 0));
                hintFg = _isDarkMode ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(80, 0, 0, 0);
            }
            else if (row.IsDestructive)
            {
                fg = WpfTheme.GetRed(_isDarkMode);
                hintFg = Color.FromArgb(150, fg.R, fg.G, fg.B);
            }
            else if (row.IsAccent)
            {
                fg = WpfTheme.GetAccentBlue(_isDarkMode);
                hintFg = WpfTheme.GetSecondaryLabel(_isDarkMode);
            }
            else
            {
                fg = WpfTheme.GetPrimaryLabel(_isDarkMode);
                hintFg = WpfTheme.GetSecondaryLabel(_isDarkMode);
            }

            Brush fgBrush = new SolidColorBrush(fg);
            row.Label.Foreground = fgBrush;
            row.Label.FontWeight = row.IsAccent ? FontWeights.SemiBold : FontWeights.Normal;
            row.Hint.Foreground = new SolidColorBrush(hintFg);

            row.CheckPath.Visibility = row.Checked ? Visibility.Visible : Visibility.Hidden;
            row.CheckPath.Stroke = fgBrush;
            row.IconHost.Content = WpfTheme.CreateSymbolIcon(row.SymbolKind, 13.0, fgBrush);
        }

        private void OnMenuKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                int dir = e.Key == Key.Down ? 1 : -1;
                int start = _hoveredIndex < 0 ? (dir > 0 ? -1 : _rows.Length) : _hoveredIndex;
                for (int step = 1; step <= _rows.Length; step++)
                {
                    int candidate = (start + dir * step + _rows.Length) % _rows.Length;
                    if (_rows[candidate].Enabled)
                    {
                        SetHoveredIndex(candidate);
                        break;
                    }
                }
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && _hoveredIndex >= 0 && _rows[_hoveredIndex].Enabled)
            {
                InvokeAction(_hoveredIndex);
                e.Handled = true;
            }
        }

        private void InvokeAction(int index)
        {
            RowUi row = _rows[index];
            if (!row.Enabled) return;

            switch (row.Action)
            {
                case MenuAction.OptimizeNow:
                    Hide();
                    if (_onOptimize != null) _onOptimize();
                    break;
                case MenuAction.OpenPanel:
                    Hide();
                    if (_onOpenPanel != null) _onOpenPanel();
                    break;
                case MenuAction.ToggleAutoOptimize:
                    _autoOptimize = !_autoOptimize;
                    row.Checked = _autoOptimize;
                    RefreshAllRowVisuals();
                    if (_onToggleAutoOptimize != null) _onToggleAutoOptimize(_autoOptimize);
                    break;
                case MenuAction.ElevateAdmin:
                    Hide();
                    if (_onElevate != null) _onElevate();
                    break;
                case MenuAction.ToggleAutoStart:
                    _autoStart = !_autoStart;
                    row.Checked = _autoStart;
                    RefreshAllRowVisuals();
                    if (_onToggleAutoStart != null) _onToggleAutoStart(_autoStart);
                    break;
                case MenuAction.ExitApp:
                    Hide();
                    if (_onExit != null) _onExit();
                    break;
            }
        }
    }
}
