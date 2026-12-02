using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using GdiDrawing = System.Drawing;
using Gdi2D = System.Drawing.Drawing2D;
using WpfMedia = System.Windows.Media;
using WpfImaging = System.Windows.Media.Imaging;

namespace RamOptimization
{
    internal static class TrayIconRenderer
    {
        public static bool DetectTaskbarLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 1;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool DetectAppsDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return true;
        }

        private static WpfMedia.Brush CreateTrayArcBrush(uint percent, bool isOptimizing, bool lightTaskbar)
        {
            bool darkSurface = !lightTaskbar;
            if (isOptimizing)
            {
                return new WpfMedia.LinearGradientBrush(
                    darkSurface ? WpfMedia.Color.FromRgb(108, 224, 255) : WpfMedia.Color.FromRgb(32, 162, 255),
                    WpfTheme.GetAccentBlue(darkSurface),
                    45.0);
            }
            if (percent >= 85)
            {
                return new WpfMedia.LinearGradientBrush(
                    darkSurface ? WpfMedia.Color.FromRgb(255, 114, 106) : WpfMedia.Color.FromRgb(255, 88, 88),
                    WpfTheme.GetRed(darkSurface),
                    45.0);
            }
            if (percent >= 70)
            {
                return new WpfMedia.LinearGradientBrush(
                    darkSurface ? WpfMedia.Color.FromRgb(255, 202, 76) : WpfMedia.Color.FromRgb(255, 166, 44),
                    WpfTheme.GetOrange(darkSurface),
                    45.0);
            }
            WpfMedia.Color neutral = lightTaskbar ? WpfMedia.Color.FromRgb(28, 28, 32) : WpfMedia.Colors.White;
            return new WpfMedia.SolidColorBrush(neutral);
        }

        // 2x Supersampled GPU DirectX + DirectWrite SF Pro tray icon renderer
        public static GdiDrawing.Bitmap RenderTrayBitmap(uint percent, bool isOptimizing, int pixelSize, bool lightTaskbar)
        {
            if (pixelSize < 16) pixelSize = 32;
            int ss = Math.Min(256, pixelSize * 2);

            WpfMedia.DrawingVisual dv = new WpfMedia.DrawingVisual();
            WpfMedia.RenderOptions.SetEdgeMode(dv, WpfMedia.EdgeMode.Unspecified);

            using (WpfMedia.DrawingContext dc = dv.RenderOpen())
            {
                WpfMedia.Color fg = lightTaskbar ? WpfMedia.Color.FromRgb(24, 24, 28) : WpfMedia.Colors.White;
                WpfMedia.Color track = lightTaskbar
                    ? WpfMedia.Color.FromArgb(46, 24, 24, 28)
                    : WpfMedia.Color.FromArgb(58, 255, 255, 255);
                WpfMedia.Brush activeBrush = CreateTrayArcBrush(percent, isOptimizing, lightTaskbar);
                WpfMedia.SolidColorBrush fgBrush = new WpfMedia.SolidColorBrush(fg);

                double size = ss;
                // Slender, airy proportions closely matching the reference silhouette
                double stroke = Math.Max(3.2, size * 0.084);
                double margin = stroke * 0.62 + size * 0.035;
                double cx = size / 2.0;
                double cy = size / 2.0 - size * 0.01;
                double radius = (size - margin * 2.0) / 2.0;

                // Open-bottom 244° rounded-cap track arc (leaves clean breathing room above bottom dots)
                WpfMedia.Pen trackPen = new WpfMedia.Pen(new WpfMedia.SolidColorBrush(track), stroke);
                trackPen.StartLineCap = WpfMedia.PenLineCap.Round;
                trackPen.EndLineCap = WpfMedia.PenLineCap.Round;
                dc.DrawGeometry(null, trackPen, WpfTheme.BuildArcGeometry(cx, cy, radius, 148.0, 244.0));

                // Active progress arc
                double clamped = Math.Min(100u, percent);
                double activeSweep = isOptimizing ? 244.0 * 0.66 : (clamped / 100.0) * 244.0;
                if (activeSweep > 1.0)
                {
                    WpfMedia.Pen activePen = new WpfMedia.Pen(activeBrush, stroke);
                    activePen.StartLineCap = WpfMedia.PenLineCap.Round;
                    activePen.EndLineCap = WpfMedia.PenLineCap.Round;
                    dc.DrawGeometry(null, activePen, WpfTheme.BuildArcGeometry(cx, cy, radius, 148.0, activeSweep));
                }

                // 4 crisp, delicate, evenly-spaced bottom dots (left-to-right)
                double dotR = Math.Max(1.6, size * 0.043);
                double[] dotAngles = new double[] { 121.5, 100.5, 79.5, 58.5 };
                for (int i = 0; i < dotAngles.Length; i++)
                {
                    double rad = dotAngles[i] * Math.PI / 180.0;
                    double dx = cx + radius * Math.Cos(rad);
                    double dy = cy + radius * Math.Sin(rad);
                    dc.DrawEllipse(fgBrush, null, new Point(dx, dy), dotR, dotR);
                }

                if (isOptimizing)
                {
                    // Crisp miniature lightning bolt inside ring during optimization
                    double s = size / 32.0;
                    WpfMedia.StreamGeometry bolt = new WpfMedia.StreamGeometry();
                    using (WpfMedia.StreamGeometryContext bctx = bolt.Open())
                    {
                        bctx.BeginFigure(new Point(17.4 * s, 9.8 * s), true, true);
                        bctx.LineTo(new Point(12.2 * s, 16.6 * s), true, false);
                        bctx.LineTo(new Point(15.7 * s, 16.6 * s), true, false);
                        bctx.LineTo(new Point(14.5 * s, 21.8 * s), true, false);
                        bctx.LineTo(new Point(19.8 * s, 15.0 * s), true, false);
                        bctx.LineTo(new Point(16.3 * s, 15.0 * s), true, false);
                    }
                    bolt.Freeze();
                    dc.DrawGeometry(activeBrush, null, bolt);
                }
                else
                {
                    // Razor-sharp DirectWrite SF Pro SemiBold percentage readout
                    string text = Math.Min(99u, percent).ToString(CultureInfo.InvariantCulture);
                    WpfMedia.Typeface tf = new WpfMedia.Typeface(WpfTheme.UiFontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                    double fontSize = size * 0.375;
                    #pragma warning disable 0618
                    WpfMedia.FormattedText ft = new WpfMedia.FormattedText(
                        text,
                        CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        tf,
                        fontSize,
                        fgBrush);
                    #pragma warning restore 0618
                    double tx = cx - ft.Width / 2.0;
                    double ty = cy - ft.Height / 2.0 - size * 0.015;
                    dc.DrawText(ft, new Point(tx, ty));
                }
            }

            WpfImaging.RenderTargetBitmap rtb = new WpfImaging.RenderTargetBitmap(ss, ss, 96.0, 96.0, WpfMedia.PixelFormats.Pbgra32);
            rtb.Render(dv);

            WpfImaging.PngBitmapEncoder enc = new WpfImaging.PngBitmapEncoder();
            enc.Frames.Add(WpfImaging.BitmapFrame.Create(rtb));
            using (MemoryStream ms = new MemoryStream())
            {
                enc.Save(ms);
                ms.Position = 0;
                using (GdiDrawing.Bitmap hiRes = new GdiDrawing.Bitmap(ms))
                {
                    GdiDrawing.Bitmap finalBmp = new GdiDrawing.Bitmap(pixelSize, pixelSize, GdiDrawing.Imaging.PixelFormat.Format32bppArgb);
                    using (GdiDrawing.Graphics g = GdiDrawing.Graphics.FromImage(finalBmp))
                    {
                        g.InterpolationMode = Gdi2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = Gdi2D.PixelOffsetMode.HighQuality;
                        g.SmoothingMode = Gdi2D.SmoothingMode.HighQuality;
                        g.CompositingQuality = Gdi2D.CompositingQuality.HighQuality;
                        g.DrawImage(hiRes, 0, 0, pixelSize, pixelSize);
                    }
                    return finalBmp;
                }
            }
        }

        public static GdiDrawing.Icon RenderTrayIcon(uint percent, bool isOptimizing, int pixelSize)
        {
            bool lightTaskbar = DetectTaskbarLightTheme();
            using (GdiDrawing.Bitmap bmp = RenderTrayBitmap(percent, isOptimizing, pixelSize, lightTaskbar))
            {
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (GdiDrawing.Icon temp = GdiDrawing.Icon.FromHandle(hIcon))
                    {
                        return (GdiDrawing.Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }
    }
}
