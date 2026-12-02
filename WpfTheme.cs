using System;
using System.IO;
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
    internal enum GlassTier
    {
        Clear = 0,
        Regular = 1,
        Tinted = 2
    }

    internal enum ThemePreference
    {
        Auto = 0,
        Light = 1,
        Dark = 2
    }

    internal static class WpfTheme
    {
        // Official Apple macOS 27 UI Kit Color Swatches
        public static readonly Color BlueDark = Color.FromRgb(10, 148, 255);
        public static readonly Color BlueLight = Color.FromRgb(0, 136, 255);
        public static readonly Color BlueCyanDark = Color.FromRgb(80, 200, 255);
        public static readonly Color BlueCyanLight = Color.FromRgb(50, 173, 230);
        public static readonly Color MenuSelectBlue = Color.FromRgb(0, 105, 249);

        public static readonly Color GreenDark = Color.FromRgb(48, 209, 88);
        public static readonly Color GreenLight = Color.FromRgb(40, 188, 78);
        public static readonly Color OrangeDark = Color.FromRgb(255, 168, 38);
        public static readonly Color OrangeLight = Color.FromRgb(242, 132, 24);
        public static readonly Color RedDark = Color.FromRgb(255, 82, 74);
        public static readonly Color RedLight = Color.FromRgb(235, 52, 56);

        public const double ShadowMargin = 28.0;
        public const double BlurOverscan = 48.0; // Eliminates WPF BlurEffect dark edge halo completely!

        private static FontFamily _uiFontFamily;
        private static ImageSource _appWindowIcon;

        public static ImageSource AppWindowIcon
        {
            get
            {
                if (_appWindowIcon == null)
                {
                    try
                    {
                        string icoFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "ram_optimization.ico");
                        if (File.Exists(icoFile))
                        {
                            BitmapFrame frame = BitmapFrame.Create(new Uri(icoFile, UriKind.Absolute));
                            frame.Freeze();
                            _appWindowIcon = frame;
                        }
                    }
                    catch
                    {
                    }
                }
                return _appWindowIcon;
            }
        }

        public static FontFamily UiFontFamily
        {
            get
            {
                if (_uiFontFamily == null)
                {
                    try
                    {
                        string assetsDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets");
                        string sfFile = System.IO.Path.Combine(assetsDir, "SF-Pro.ttf");
                        if (File.Exists(sfFile))
                        {
                            Uri baseUri = new Uri(assetsDir + "\\", UriKind.Absolute);
                            _uiFontFamily = new FontFamily(baseUri, "./#SF Pro, Noto Sans SC, Microsoft YaHei UI");
                        }
                        else
                        {
                            _uiFontFamily = new FontFamily("Noto Sans SC, Segoe UI Variable Display, Microsoft YaHei UI");
                        }
                    }
                    catch
                    {
                        _uiFontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI");
                    }
                }
                return _uiFontFamily;
            }
        }

        public static bool ResolveDarkMode(ThemePreference pref)
        {
            if (pref == ThemePreference.Light) return false;
            if (pref == ThemePreference.Dark) return true;
            return TrayIconRenderer.DetectAppsDarkMode();
        }

        public static Color GetAccentBlue(bool dark) { return dark ? BlueDark : BlueLight; }
        public static Color GetGreen(bool dark) { return dark ? GreenDark : GreenLight; }
        public static Color GetOrange(bool dark) { return dark ? OrangeDark : OrangeLight; }
        public static Color GetRed(bool dark) { return dark ? RedDark : RedLight; }

        public static Color GetPrimaryLabel(bool dark)
        {
            return dark ? Color.FromArgb(248, 255, 255, 255) : Color.FromArgb(236, 18, 18, 22);
        }

        public static Color GetSecondaryLabel(bool dark)
        {
            return dark ? Color.FromArgb(172, 236, 239, 246) : Color.FromArgb(148, 36, 38, 46);
        }

        public static Color GetTertiaryLabel(bool dark)
        {
            return dark ? Color.FromArgb(118, 232, 236, 244) : Color.FromArgb(108, 42, 44, 52);
        }

        public static Color GetHairline(bool dark)
        {
            return dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0);
        }

        public static Color GetStatusColor(uint percent, bool isOptimizing, bool dark)
        {
            if (isOptimizing) return GetAccentBlue(dark);
            if (percent >= 85) return GetRed(dark);
            if (percent >= 70) return GetOrange(dark);
            return GetAccentBlue(dark);
        }

        public static Brush CreateStatusArcBrush(uint percent, bool isOptimizing, bool dark)
        {
            if (isOptimizing)
            {
                return new LinearGradientBrush(
                    dark ? BlueCyanDark : BlueCyanLight,
                    GetAccentBlue(dark),
                    45.0);
            }
            if (percent >= 85)
            {
                return new LinearGradientBrush(
                    dark ? Color.FromRgb(255, 112, 104) : Color.FromRgb(255, 92, 92),
                    GetRed(dark),
                    45.0);
            }
            if (percent >= 70)
            {
                return new LinearGradientBrush(
                    dark ? Color.FromRgb(255, 198, 72) : Color.FromRgb(255, 168, 46),
                    GetOrange(dark),
                    45.0);
            }
            return new LinearGradientBrush(
                dark ? BlueCyanDark : BlueCyanLight,
                GetAccentBlue(dark),
                45.0);
        }

        public static void ConfigureFloatingGlassWindow(Window w)
        {
            w.WindowStyle = WindowStyle.None;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = false;
            w.Topmost = true;
            w.SnapsToDevicePixels = true;
            w.UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
        }

        // Captures the live desktop pixels expanded by +BlurOverscan on all 4 sides
        // so the GPU Gaussian blur kernel NEVER samples black/transparent outside edges!
        public static BitmapSource CaptureOverscanDesktopPx(
            double cardLeftDip,
            double cardTopDip,
            double cardWDip,
            double cardHDip,
            double dpiX,
            double dpiY)
        {
            int xPx = (int)Math.Round((cardLeftDip - BlurOverscan) * dpiX);
            int yPx = (int)Math.Round((cardTopDip - BlurOverscan) * dpiY);
            int wPx = (int)Math.Round((cardWDip + BlurOverscan * 2.0) * dpiX);
            int hPx = (int)Math.Round((cardHDip + BlurOverscan * 2.0) * dpiY);
            return CaptureScreenRegionPx(xPx, yPx, wPx, hPx);
        }

        public static BitmapSource CaptureScreenRegionPx(int xPx, int yPx, int wPx, int hPx)
        {
            if (wPx <= 2 || hPx <= 2) return null;

            IntPtr screenDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBmp = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                // Clamp capture origin inside virtual screen to avoid black off-screen strips
                System.Drawing.Rectangle vs = System.Windows.Forms.SystemInformation.VirtualScreen;
                int srcX = Math.Max(vs.Left, Math.Min(xPx, vs.Right - 2));
                int srcY = Math.Max(vs.Top, Math.Min(yPx, vs.Bottom - 2));
                int srcW = Math.Min(wPx, vs.Right - srcX);
                int srcH = Math.Min(hPx, vs.Bottom - srcY);
                if (srcW <= 2 || srcH <= 2) return null;

                screenDc = NativeMethods.GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) return null;

                memDc = NativeMethods.CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) return null;

                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = srcW;
                bmi.bmiHeader.biHeight = -srcH; // top-down
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                IntPtr bits;
                hBmp = NativeMethods.CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
                if (hBmp == IntPtr.Zero) return null;

                oldObj = NativeMethods.SelectObject(memDc, hBmp);
                bool ok = NativeMethods.BitBlt(memDc, 0, 0, srcW, srcH, screenDc, srcX, srcY, NativeMethods.SRCCOPY);
                if (!ok) return null;

                BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                    hBmp,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) NativeMethods.SelectObject(memDc, oldObj);
                if (hBmp != IntPtr.Zero) NativeMethods.DeleteObject(hBmp);
                if (memDc != IntPtr.Zero) NativeMethods.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public static Geometry BuildArcGeometry(double cx, double cy, double radius, double startDeg, double sweepDeg)
        {
            if (sweepDeg <= 0.2) return Geometry.Empty;
            if (sweepDeg >= 359.9) sweepDeg = 359.9;

            double startRad = startDeg * Math.PI / 180.0;
            double endRad = (startDeg + sweepDeg) * Math.PI / 180.0;

            Point p0 = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
            Point p1 = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

            StreamGeometry geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(
                    p1,
                    new Size(radius, radius),
                    0.0,
                    sweepDeg > 180.0,
                    SweepDirection.Clockwise,
                    true,
                    false);
            }
            geom.Freeze();
            return geom;
        }

        // Crisp SF-Symbols-inspired vector glyphs (16x16 coordinate space)
        public static UIElement CreateSymbolIcon(string kind, double size, Brush strokeBrush)
        {
            Canvas c = new Canvas();
            c.Width = size;
            c.Height = size;
            double s = size / 16.0;

            if (kind == "bolt")
            {
                System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
                p.Fill = strokeBrush;
                p.Data = Geometry.Parse("M 9.4,1.2 L 3.4,8.9 L 7.5,8.9 L 6.4,14.8 L 12.6,7.1 L 8.5,7.1 Z");
                p.RenderTransform = new ScaleTransform(s, s);
                c.Children.Add(p);
                return c;
            }
            if (kind == "auto")
            {
                c.Children.Add(MakeStrokePath("M 3.2,8 A 4.8,4.8 0 1 1 8,12.8", strokeBrush, 1.65, s));
                c.Children.Add(MakeStrokePath("M 1.4,6.4 L 3.2,8.4 L 5.1,6.5", strokeBrush, 1.65, s));
                return c;
            }
            if (kind == "power")
            {
                c.Children.Add(MakeStrokePath("M 5.1,3.7 A 5.2,5.2 0 1 0 10.9,3.7", strokeBrush, 1.65, s));
                c.Children.Add(MakeStrokePath("M 8,1.8 L 8,7.6", strokeBrush, 1.65, s));
                return c;
            }
            if (kind == "rocket")
            {
                c.Children.Add(MakeStrokePath("M 8,2.2 L 8,10.5", strokeBrush, 1.65, s));
                c.Children.Add(MakeStrokePath("M 4.6,5.5 L 8,2.1 L 11.4,5.5", strokeBrush, 1.65, s));
                c.Children.Add(MakeStrokePath("M 3.2,12.8 L 12.8,12.8", strokeBrush, 1.65, s));
                return c;
            }
            if (kind == "shield")
            {
                c.Children.Add(MakeStrokePath("M 8,1.8 L 13.0,3.8 L 13.0,7.8 C 13.0,11.1 10.6,13.4 8,14.5 C 5.4,13.4 3.0,11.1 3.0,7.8 L 3.0,3.8 Z", strokeBrush, 1.6, s));
                return c;
            }
            if (kind == "gauge")
            {
                c.Children.Add(MakeStrokePath("M 2.8,11.8 A 6,6 0 1 1 13.2,11.8", strokeBrush, 1.65, s));
                c.Children.Add(MakeStrokePath("M 8,9.2 L 10.8,5.6", strokeBrush, 1.65, s));
                return c;
            }
            if (kind == "appearance")
            {
                Ellipse ring = new Ellipse();
                ring.Width = 11.0 * s;
                ring.Height = 11.0 * s;
                ring.Stroke = strokeBrush;
                ring.StrokeThickness = 1.55 * s;
                Canvas.SetLeft(ring, 2.5 * s);
                Canvas.SetTop(ring, 2.5 * s);
                c.Children.Add(ring);

                System.Windows.Shapes.Path half = new System.Windows.Shapes.Path();
                half.Fill = strokeBrush;
                half.Data = Geometry.Parse("M 8,3.2 A 4.8,4.8 0 0 1 8,12.8 Z");
                half.RenderTransform = new ScaleTransform(s, s);
                c.Children.Add(half);
                return c;
            }
            if (kind == "glass")
            {
                c.Children.Add(MakeStrokePath("M 4.2,3.2 L 11.8,3.2 A 1.8,1.8 0 0 1 13.6,5.0 L 13.6,11.0 A 1.8,1.8 0 0 1 11.8,12.8 L 4.2,12.8 A 1.8,1.8 0 0 1 2.4,11.0 L 2.4,5.0 A 1.8,1.8 0 0 1 4.2,3.2 Z", strokeBrush, 1.5, s));
                c.Children.Add(MakeStrokePath("M 5.4,6.0 L 7.6,6.0 M 5.4,8.4 L 6.4,8.4", strokeBrush, 1.45, s));
                return c;
            }

            return c;
        }

        private static System.Windows.Shapes.Path MakeStrokePath(string data, Brush stroke, double thickness, double scale)
        {
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse(data);
            p.Stroke = stroke;
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.RenderTransform = new ScaleTransform(scale, scale);
            return p;
        }

        // High-DPI 2x Retina preview compositor over real macOS 27 wallpapers (with +BlurOverscan!)
        public static void SaveCompositePreviewPng(
            LiquidGlassSurface glassSurface,
            double cardW,
            bool darkMode,
            string wallpaperPath,
            string outputPath)
        {
            Grid measureHost = new Grid();
            measureHost.Children.Add(glassSurface);
            measureHost.Measure(new Size(cardW, double.PositiveInfinity));
            measureHost.UpdateLayout();
            double cardH = glassSurface.DesiredSize.Height;
            measureHost.Children.Clear();
            if (cardH < 40) cardH = 300;

            const double padX = 52.0; // >= BlurOverscan (48) so overscan crop fits cleanly!
            const double padY = 52.0;
            double totalW = cardW + padX * 2.0;
            double totalH = cardH + padY * 2.0;

            Grid root = new Grid();
            root.Width = totalW;
            root.Height = totalH;
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.ClearType);

            BitmapSource wpCrop = null;
            if (!string.IsNullOrEmpty(wallpaperPath) && File.Exists(wallpaperPath))
            {
                BitmapImage wp = new BitmapImage();
                wp.BeginInit();
                wp.CacheOption = BitmapCacheOption.OnLoad;
                wp.UriSource = new Uri(wallpaperPath, UriKind.Absolute);
                wp.EndInit();
                wp.Freeze();

                Image bgImg = new Image();
                bgImg.Source = wp;
                bgImg.Stretch = Stretch.UniformToFill;
                bgImg.Width = totalW;
                bgImg.Height = totalH;
                root.Children.Add(bgImg);

                // Pre-render the overscanned wallpaper slice (+BlurOverscan around the card)
                // so the Gaussian blur kernel has 0% dark edge bleed!
                int bgPxW = (int)Math.Ceiling(totalW * 2.0);
                int bgPxH = (int)Math.Ceiling(totalH * 2.0);
                RenderTargetBitmap bgRtb = new RenderTargetBitmap(bgPxW, bgPxH, 192, 192, PixelFormats.Pbgra32);
                Image tempImg = new Image();
                tempImg.Source = wp;
                tempImg.Stretch = Stretch.UniformToFill;
                tempImg.Width = totalW;
                tempImg.Height = totalH;
                tempImg.Measure(new Size(totalW, totalH));
                tempImg.Arrange(new Rect(0, 0, totalW, totalH));
                bgRtb.Render(tempImg);

                double cropLeftDip = Math.Max(0.0, padX - BlurOverscan);
                double cropTopDip = Math.Max(0.0, padY - BlurOverscan);
                double cropWDip = cardW + BlurOverscan * 2.0;
                double cropHDip = cardH + BlurOverscan * 2.0;

                int cropX = Math.Max(0, (int)Math.Round(cropLeftDip * 2.0));
                int cropY = Math.Max(0, (int)Math.Round(cropTopDip * 2.0));
                int cropW = Math.Max(1, Math.Min((int)Math.Round(cropWDip * 2.0), bgRtb.PixelWidth - cropX));
                int cropH = Math.Max(1, Math.Min((int)Math.Round(cropHDip * 2.0), bgRtb.PixelHeight - cropY));
                CroppedBitmap cropped = new CroppedBitmap(bgRtb, new Int32Rect(cropX, cropY, cropW, cropH));
                cropped.Freeze();
                wpCrop = cropped;
            }
            else
            {
                Border fallbackBg = new Border();
                fallbackBg.Background = new LinearGradientBrush(
                    darkMode ? Color.FromRgb(18, 22, 36) : Color.FromRgb(236, 240, 246),
                    darkMode ? Color.FromRgb(32, 24, 48) : Color.FromRgb(220, 226, 236),
                    135.0);
                root.Children.Add(fallbackBg);
            }

            glassSurface.SetBackdropImage(wpCrop);
            glassSurface.HorizontalAlignment = HorizontalAlignment.Center;
            glassSurface.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(glassSurface);

            root.Measure(new Size(totalW, totalH));
            root.Arrange(new Rect(0, 0, totalW, totalH));
            root.UpdateLayout();

            const double dpi = 192.0;
            int pxW = (int)Math.Ceiling(totalW * dpi / 96.0);
            int pxH = (int)Math.Ceiling(totalH * dpi / 96.0);

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            rtb.Render(root);

            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = File.Create(outputPath))
            {
                encoder.Save(fs);
            }
        }
    }

    // Crystal-Clear macOS 27 Liquid Glass Surface:
    // - Overscanned (-48px) Gaussian Blur -> ZERO dark edge vignette / halo!
    // - True 22px / 16px continuous corners with inverse-clipped floating shadow
    // - High-contrast adaptive Dark obsidian / Light frosted material tiers
    // - Multi-stop 135° directional specular rim catchlight
    internal sealed class LiquidGlassSurface : Grid
    {
        private readonly double _cornerRadius;
        private readonly Grid _shadowClipHost;
        private readonly Border _shadowBody;
        private readonly DropShadowEffect _elevationShadow;
        private readonly Grid _glassClipHost;
        private readonly Border _fallbackAmbientBg;
        private readonly Border _coreBlurLayer;
        private readonly BlurEffect _coreBlurEffect;
        private readonly Border _lensRimLayer;
        private readonly BlurEffect _lensBlurEffect;
        private readonly Border _tintOverlay;
        private readonly Border _topSheenOverlay;
        private readonly Border _contentHost;
        private readonly Border _specularRim;
        private readonly Border _outerHairline;

        private bool _isDarkMode;
        private GlassTier _glassTier = GlassTier.Regular;

        public LiquidGlassSurface(double cornerRadius)
        {
            _cornerRadius = cornerRadius;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            // 1. Inverse-clipped floating elevation shadow (ONLY outside the glass perimeter)
            _shadowClipHost = new Grid();
            _shadowClipHost.IsHitTestVisible = false;

            _elevationShadow = new DropShadowEffect();
            _elevationShadow.Color = Colors.Black;
            _elevationShadow.Direction = 270;
            _elevationShadow.ShadowDepth = 11;
            _elevationShadow.BlurRadius = 32;
            _elevationShadow.Opacity = 0.36;

            _shadowBody = new Border();
            _shadowBody.CornerRadius = new CornerRadius(cornerRadius);
            _shadowBody.Background = Brushes.Black;
            _shadowBody.Effect = _elevationShadow;
            _shadowClipHost.Children.Add(_shadowBody);
            Children.Add(_shadowClipHost);

            // 2. Clipped optical glass stack
            _glassClipHost = new Grid();

            _fallbackAmbientBg = new Border();
            _glassClipHost.Children.Add(_fallbackAmbientBg);

            // Overscanned (-48px) Gaussian Blur layer -> ZERO black edge bleed!
            _coreBlurEffect = new BlurEffect();
            _coreBlurEffect.Radius = 36;
            _coreBlurEffect.KernelType = KernelType.Gaussian;
            _coreBlurEffect.RenderingBias = RenderingBias.Quality;

            _coreBlurLayer = new Border();
            _coreBlurLayer.Margin = new Thickness(-WpfTheme.BlurOverscan);
            _coreBlurLayer.Effect = _coreBlurEffect;
            _coreBlurLayer.IsHitTestVisible = false;
            _coreBlurLayer.Visibility = Visibility.Collapsed;
            _glassClipHost.Children.Add(_coreBlurLayer);

            // Subtle curved-edge glass lens bevel (also overscanned so zero dark halo!)
            _lensBlurEffect = new BlurEffect();
            _lensBlurEffect.Radius = 14;
            _lensBlurEffect.KernelType = KernelType.Gaussian;
            _lensBlurEffect.RenderingBias = RenderingBias.Quality;

            _lensRimLayer = new Border();
            _lensRimLayer.Margin = new Thickness(-WpfTheme.BlurOverscan);
            _lensRimLayer.RenderTransformOrigin = new Point(0.5, 0.5);
            _lensRimLayer.RenderTransform = new ScaleTransform(1.045, 1.045);
            _lensRimLayer.Effect = _lensBlurEffect;
            _lensRimLayer.Opacity = 0.36;
            _lensRimLayer.IsHitTestVisible = false;
            _lensRimLayer.Visibility = Visibility.Collapsed;
            _glassClipHost.Children.Add(_lensRimLayer);

            _tintOverlay = new Border();
            _tintOverlay.IsHitTestVisible = false;
            _glassClipHost.Children.Add(_tintOverlay);

            _topSheenOverlay = new Border();
            _topSheenOverlay.Height = 36;
            _topSheenOverlay.VerticalAlignment = VerticalAlignment.Top;
            _topSheenOverlay.IsHitTestVisible = false;
            _glassClipHost.Children.Add(_topSheenOverlay);

            _contentHost = new Border();
            _contentHost.Background = Brushes.Transparent;
            _glassClipHost.Children.Add(_contentHost);

            // Directional 135° optical specular glass catchlight
            _specularRim = new Border();
            _specularRim.CornerRadius = new CornerRadius(cornerRadius);
            _specularRim.BorderThickness = new Thickness(1.1);
            _specularRim.IsHitTestVisible = false;
            _glassClipHost.Children.Add(_specularRim);

            // Ultra-delicate outer edge definition
            _outerHairline = new Border();
            _outerHairline.CornerRadius = new CornerRadius(cornerRadius);
            _outerHairline.BorderThickness = new Thickness(0.55);
            _outerHairline.IsHitTestVisible = false;
            _glassClipHost.Children.Add(_outerHairline);

            Children.Add(_glassClipHost);

            SizeChanged += delegate { UpdateClipGeometries(); };
        }

        public UIElement BodyContent
        {
            get { return _contentHost.Child; }
            set { _contentHost.Child = value; }
        }

        public void SetBackdropImage(BitmapSource source)
        {
            if (source != null)
            {
                ImageBrush ib = new ImageBrush(source);
                ib.Stretch = Stretch.Fill;
                ib.Freeze();
                _coreBlurLayer.Background = ib;
                _lensRimLayer.Background = ib;
                _coreBlurLayer.Visibility = Visibility.Visible;
                _lensRimLayer.Visibility = Visibility.Visible;
            }
            else
            {
                _coreBlurLayer.Background = null;
                _lensRimLayer.Background = null;
                _coreBlurLayer.Visibility = Visibility.Collapsed;
                _lensRimLayer.Visibility = Visibility.Collapsed;
            }
        }

        public void ApplyAppearance(bool darkMode, GlassTier tier)
        {
            _isDarkMode = darkMode;
            _glassTier = tier;

            _elevationShadow.Opacity = darkMode ? 0.42 : 0.20;
            _elevationShadow.BlurRadius = darkMode ? 34 : 28;
            _elevationShadow.ShadowDepth = darkMode ? 11 : 9;

            if (tier == GlassTier.Clear)
            {
                _coreBlurEffect.Radius = 24;
                _lensBlurEffect.Radius = 10;
                _lensRimLayer.Opacity = 0.46;
            }
            else if (tier == GlassTier.Tinted)
            {
                _coreBlurEffect.Radius = 46;
                _lensBlurEffect.Radius = 18;
                _lensRimLayer.Opacity = 0.22;
            }
            else
            {
                _coreBlurEffect.Radius = 36;
                _lensBlurEffect.Radius = 14;
                _lensRimLayer.Opacity = 0.34;
            }

            _fallbackAmbientBg.Background = new LinearGradientBrush(
                darkMode ? Color.FromRgb(24, 25, 30) : Color.FromRgb(244, 246, 250),
                darkMode ? Color.FromRgb(18, 19, 24) : Color.FromRgb(234, 238, 244),
                135.0);

            // Tuned so Dark mode stays crisp obsidian glass even over pure white wallpapers,
            // and Light mode stays luminous frosted crystal over any wallpaper!
            byte topA;
            byte botA;
            if (tier == GlassTier.Clear)
            {
                topA = darkMode ? (byte)140 : (byte)150;
                botA = darkMode ? (byte)158 : (byte)166;
            }
            else if (tier == GlassTier.Tinted)
            {
                topA = darkMode ? (byte)216 : (byte)222;
                botA = darkMode ? (byte)228 : (byte)234;
            }
            else
            {
                // Regular macOS 27 Liquid Glass
                topA = darkMode ? (byte)176 : (byte)188;
                botA = darkMode ? (byte)194 : (byte)204;
            }

            Color cTop = darkMode ? Color.FromArgb(topA, 22, 23, 28) : Color.FromArgb(topA, 255, 255, 255);
            Color cBot = darkMode ? Color.FromArgb(botA, 16, 17, 22) : Color.FromArgb(botA, 248, 250, 254);
            _tintOverlay.Background = new LinearGradientBrush(cTop, cBot, 130.0);

            _topSheenOverlay.Background = new LinearGradientBrush(
                darkMode ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(92, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                90.0);

            LinearGradientBrush rim = new LinearGradientBrush();
            rim.StartPoint = new Point(0.05, 0.0);
            rim.EndPoint = new Point(0.95, 1.0);
            if (darkMode)
            {
                byte hi = tier == GlassTier.Clear ? (byte)145 : (byte)118;
                byte lo = tier == GlassTier.Clear ? (byte)78 : (byte)58;
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(hi, 255, 255, 255), 0.0));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(24, 255, 255, 255), 0.36));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(14, 255, 255, 255), 0.68));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(lo, 255, 255, 255), 1.0));
            }
            else
            {
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(245, 255, 255, 255), 0.0));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(135, 255, 255, 255), 0.42));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(80, 255, 255, 255), 0.72));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(220, 255, 255, 255), 1.0));
            }
            _specularRim.BorderBrush = rim;

            _outerHairline.BorderBrush = new SolidColorBrush(
                darkMode ? Color.FromArgb(62, 0, 0, 0) : Color.FromArgb(30, 0, 0, 0));
        }

        private void UpdateClipGeometries()
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 2 || h <= 2) return;

            RectangleGeometry innerGeo = new RectangleGeometry(new Rect(0, 0, w, h), _cornerRadius, _cornerRadius);
            innerGeo.Freeze();
            _glassClipHost.Clip = innerGeo;

            // Inverse clip for shadow so shadow NEVER bleeds into the translucent glass interior
            double pad = WpfTheme.ShadowMargin + 16.0;
            RectangleGeometry outerBounds = new RectangleGeometry(new Rect(-pad, -pad, w + pad * 2, h + pad * 2));
            outerBounds.Freeze();
            CombinedGeometry shadowMask = new CombinedGeometry(GeometryCombineMode.Exclude, outerBounds, innerGeo);
            shadowMask.Freeze();
            _shadowClipHost.Clip = shadowMask;

            // Subtle curved-edge glass bevel lens strip (5px outer perimeter in overscanned coords!)
            double ox = WpfTheme.BlurOverscan;
            double inset = 5.0;
            if (w > inset * 2 + 8 && h > inset * 2 + 8)
            {
                RectangleGeometry outerRing = new RectangleGeometry(new Rect(ox, ox, w, h), _cornerRadius, _cornerRadius);
                double innerR = Math.Max(4.0, _cornerRadius - inset * 0.85);
                RectangleGeometry holeGeo = new RectangleGeometry(
                    new Rect(ox + inset, ox + inset, w - inset * 2, h - inset * 2),
                    innerR,
                    innerR);
                outerRing.Freeze();
                holeGeo.Freeze();
                CombinedGeometry ringGeo = new CombinedGeometry(GeometryCombineMode.Exclude, outerRing, holeGeo);
                ringGeo.Freeze();
                _lensRimLayer.Clip = ringGeo;
            }
        }
    }

    // Authentic macOS 27 Glass Switch (knob expands & morphs to clear refractive glass on press)
    internal sealed class MacSwitchControl : Grid
    {
        private readonly Border _track;
        private readonly Border _knob;
        private readonly TranslateTransform _knobTranslate;
        private readonly ScaleTransform _knobScale;
        private bool _isChecked;
        private bool _darkMode;
        private bool _isPressed;

        public event Action<bool> CheckedChanged;

        public MacSwitchControl(bool initialChecked, bool darkMode)
        {
            _isChecked = initialChecked;
            _darkMode = darkMode;

            Width = 42;
            Height = 22;
            Cursor = Cursors.Hand;
            ClipToBounds = false;

            _track = new Border();
            _track.Width = 42;
            _track.Height = 22;
            _track.CornerRadius = new CornerRadius(11);
            _track.BorderThickness = new Thickness(0.6);
            Children.Add(_track);

            TransformGroup tg = new TransformGroup();
            _knobScale = new ScaleTransform(1.0, 1.0);
            _knobTranslate = new TranslateTransform(initialChecked ? 14.0 : 0.0, 0.0);
            tg.Children.Add(_knobScale);
            tg.Children.Add(_knobTranslate);

            _knob = new Border();
            _knob.Width = 24;
            _knob.Height = 18;
            _knob.CornerRadius = new CornerRadius(9);
            _knob.HorizontalAlignment = HorizontalAlignment.Left;
            _knob.VerticalAlignment = VerticalAlignment.Center;
            _knob.Margin = new Thickness(2, 0, 0, 0);
            _knob.RenderTransformOrigin = new Point(0.5, 0.5);
            _knob.RenderTransform = tg;
            _knob.Background = Brushes.White;
            DropShadowEffect dse = new DropShadowEffect();
            dse.Color = Colors.Black;
            dse.ShadowDepth = 1.2;
            dse.BlurRadius = 4;
            dse.Opacity = 0.22;
            _knob.Effect = dse;
            Children.Add(_knob);

            UpdateVisuals(false);

            MouseLeftButtonDown += OnPressDown;
            MouseLeftButtonUp += OnPressUp;
            MouseLeave += OnLeave;
        }

        public void ApplyTheme(bool darkMode)
        {
            _darkMode = darkMode;
            UpdateVisuals(false);
        }

        public void SetChecked(bool value, bool animate)
        {
            _isChecked = value;
            UpdateVisuals(animate);
        }

        private void OnPressDown(object sender, MouseButtonEventArgs e)
        {
            _isPressed = true;
            CaptureMouse();
            AnimatePress(true);
            e.Handled = true;
        }

        private void OnPressUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isPressed) return;
            _isPressed = false;
            ReleaseMouseCapture();
            AnimatePress(false);

            Point pt = e.GetPosition(this);
            if (pt.X >= -6 && pt.X <= Width + 6 && pt.Y >= -6 && pt.Y <= Height + 6)
            {
                _isChecked = !_isChecked;
                UpdateVisuals(true);
                if (CheckedChanged != null) CheckedChanged(_isChecked);
            }
            e.Handled = true;
        }

        private void OnLeave(object sender, MouseEventArgs e)
        {
            if (_isPressed && !IsMouseCaptured)
            {
                _isPressed = false;
                AnimatePress(false);
            }
        }

        private void AnimatePress(bool pressed)
        {
            Duration dur = new Duration(TimeSpan.FromMilliseconds(130));
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _knobScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(pressed ? 1.22 : 1.0, dur) { EasingFunction = ease });
            _knobScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(pressed ? 1.20 : 1.0, dur) { EasingFunction = ease });

            if (pressed)
            {
                _knob.Background = new LinearGradientBrush(Color.FromArgb(190, 255, 255, 255), Color.FromArgb(130, 225, 238, 255), 60.0);
                _knob.BorderBrush = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255));
                _knob.BorderThickness = new Thickness(1.1);
            }
            else
            {
                _knob.Background = Brushes.White;
                _knob.BorderThickness = new Thickness(0);
            }
        }

        private void UpdateVisuals(bool animate)
        {
            Color onCol = WpfTheme.GetAccentBlue(_darkMode);
            Color offCol = _darkMode ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0);
            _track.Background = new SolidColorBrush(_isChecked ? onCol : offCol);
            _track.BorderBrush = new SolidColorBrush(_darkMode ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(14, 0, 0, 0));

            double targetX = _isChecked ? 14.0 : 0.0;
            if (animate)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _knobTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetX, new Duration(TimeSpan.FromMilliseconds(170))) { EasingFunction = ease });
            }
            else
            {
                _knobTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                _knobTranslate.X = targetX;
            }
        }
    }

    // Restrained Neutral Frosted macOS 27 Segmented Control (keeps the popover calm & cohesive!)
    internal sealed class MacSegmentedControl : Border
    {
        private readonly string[] _labels;
        private readonly TextBlock[] _textBlocks;
        private readonly Border _activePill;
        private readonly TranslateTransform _pillTranslate;
        private int _selectedIndex;
        private bool _darkMode;
        private const double SegWidth = 44.0;

        public event Action<int> SelectionChanged;

        public MacSegmentedControl(string[] labels, int initialIndex, bool darkMode)
        {
            _labels = labels;
            _selectedIndex = Math.Max(0, Math.Min(labels.Length - 1, initialIndex));
            _darkMode = darkMode;

            Height = 25;
            Width = SegWidth * labels.Length + 4;
            CornerRadius = new CornerRadius(12.5);
            Padding = new Thickness(2);
            BorderThickness = new Thickness(0.55);

            Grid inner = new Grid();
            _pillTranslate = new TranslateTransform(_selectedIndex * SegWidth, 0);

            _activePill = new Border();
            _activePill.Width = SegWidth;
            _activePill.Height = 19.5;
            _activePill.CornerRadius = new CornerRadius(9.75);
            _activePill.HorizontalAlignment = HorizontalAlignment.Left;
            _activePill.VerticalAlignment = VerticalAlignment.Center;
            _activePill.BorderThickness = new Thickness(0.65);
            _activePill.RenderTransform = _pillTranslate;
            inner.Children.Add(_activePill);

            Grid cols = new Grid();
            _textBlocks = new TextBlock[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SegWidth) });

                Border hit = new Border();
                hit.Background = Brushes.Transparent;
                hit.Cursor = Cursors.Hand;
                Grid.SetColumn(hit, i);

                TextBlock tb = new TextBlock();
                tb.Text = labels[i];
                tb.FontFamily = WpfTheme.UiFontFamily;
                tb.FontSize = 11.0;
                tb.HorizontalAlignment = HorizontalAlignment.Center;
                tb.VerticalAlignment = VerticalAlignment.Center;
                hit.Child = tb;
                _textBlocks[i] = tb;

                int captured = i;
                hit.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    if (_selectedIndex != captured)
                    {
                        SetSelectedIndex(captured, true);
                        if (SelectionChanged != null) SelectionChanged(captured);
                    }
                    e.Handled = true;
                };

                cols.Children.Add(hit);
            }
            inner.Children.Add(cols);
            Child = inner;

            ApplyTheme(darkMode);
        }

        public void SetSelectedIndex(int idx, bool animate)
        {
            _selectedIndex = Math.Max(0, Math.Min(_labels.Length - 1, idx));
            double targetX = _selectedIndex * SegWidth;
            if (animate)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _pillTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetX, new Duration(TimeSpan.FromMilliseconds(170))) { EasingFunction = ease });
            }
            else
            {
                _pillTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                _pillTranslate.X = targetX;
            }
            UpdateTextStyles();
        }

        public void ApplyTheme(bool darkMode)
        {
            _darkMode = darkMode;
            Background = new SolidColorBrush(darkMode ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0));
            BorderBrush = new SolidColorBrush(darkMode ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0));

            // Neutral elevated frosted glass pill (calm, Apple-authentic, zero color clash!)
            if (darkMode)
            {
                _activePill.Background = new LinearGradientBrush(Color.FromArgb(72, 255, 255, 255), Color.FromArgb(50, 255, 255, 255), 90.0);
                _activePill.BorderBrush = new SolidColorBrush(Color.FromArgb(76, 255, 255, 255));
            }
            else
            {
                _activePill.Background = new LinearGradientBrush(Color.FromArgb(250, 255, 255, 255), Color.FromArgb(236, 250, 252, 255), 90.0);
                _activePill.BorderBrush = new SolidColorBrush(Color.FromArgb(28, 0, 0, 0));
            }

            DropShadowEffect dse = new DropShadowEffect();
            dse.Color = Colors.Black;
            dse.ShadowDepth = 1;
            dse.BlurRadius = 4;
            dse.Opacity = darkMode ? 0.24 : 0.12;
            _activePill.Effect = dse;

            UpdateTextStyles();
        }

        private void UpdateTextStyles()
        {
            Brush activeFg = new SolidColorBrush(WpfTheme.GetPrimaryLabel(_darkMode));
            Brush inactiveFg = new SolidColorBrush(WpfTheme.GetSecondaryLabel(_darkMode));
            for (int i = 0; i < _textBlocks.Length; i++)
            {
                bool active = i == _selectedIndex;
                _textBlocks[i].Foreground = active ? activeFg : inactiveFg;
                _textBlocks[i].FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }
}
