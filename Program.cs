using System;
using System.IO;
using System.Threading;
using System.Windows;
using GdiDrawing = System.Drawing;
using GdiImaging = System.Drawing.Imaging;

namespace RamOptimization
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0 &&
                string.Equals(args[0], "--test-optimize", StringComparison.OrdinalIgnoreCase))
            {
                if (!Console.IsOutputRedirected)
                {
                    NativeMethods.AttachConsole(-1);
                }

                OptimizationResult result = MemoryOptimizer.Optimize(delegate(string msg)
                {
                    Console.WriteLine("[Step] " + msg);
                });

                Console.WriteLine(string.Format("IsAdmin={0}", MemoryOptimizer.IsRunningAsAdministrator()));
                Console.WriteLine(string.Format("BeforeLoad={0}%", result.BeforeSnapshot.MemoryLoadPercent));
                Console.WriteLine(string.Format("AfterLoad={0}%", result.AfterSnapshot.MemoryLoadPercent));
                Console.WriteLine(string.Format("BeforeAvailable={0}", MemoryOptimizer.FormatSize(result.BeforeSnapshot.AvailablePhysicalBytes)));
                Console.WriteLine(string.Format("AfterAvailable={0}", MemoryOptimizer.FormatSize(result.AfterSnapshot.AvailablePhysicalBytes)));
                Console.WriteLine(string.Format("WorkingSetCleanedBytes={0}", result.WorkingSetCleanedBytes));
                Console.WriteLine(string.Format("WorkingSetCleanedFormatted={0}", MemoryOptimizer.FormatSize(result.WorkingSetCleanedBytes)));
                Console.WriteLine(string.Format("PhysicalFreedBytes={0}", result.PhysicalFreedBytes));
                Console.WriteLine(string.Format("PhysicalFreedFormatted={0}", MemoryOptimizer.FormatSize(result.PhysicalFreedBytes)));
                Console.WriteLine(string.Format("CleanedProcessCount={0}", result.CleanedProcessCount));
                Console.WriteLine(string.Format("SkippedProcessCount={0}", result.SkippedProcessCount));
                Console.WriteLine(string.Format("DurationMs={0}", result.DurationMs));
                return;
            }

            if (args != null && args.Length >= 2 &&
                string.Equals(args[0], "--render-preview", StringComparison.OrdinalIgnoreCase))
            {
                NativeMethods.EnablePerMonitorDpiAwareness();
                try
                {
                    RenderPreviewImages(args[1]);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(args[1], "render_err.txt"), ex.GetType().FullName + ": " + ex.Message + "\r\n" + ex.StackTrace);
                    Environment.ExitCode = 1;
                }
                return;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\RAM_optimization_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                NativeMethods.EnablePerMonitorDpiAwareness();
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                using (TrayApplicationController controller = new TrayApplicationController())
                {
                    app.Run();
                }
            }
        }

        private static void RenderPreviewImages(string outputDir)
        {
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            string wpDark = Path.Combine(outputDir, "macos27_wp_dark.png");
            string wpLight = Path.Combine(outputDir, "macos27_wp_light.png");

            // 1. Render tray icons preview sheet (DirectWrite SF Pro)
            using (GdiDrawing.Bitmap sheet = new GdiDrawing.Bitmap(520, 260))
            using (GdiDrawing.Graphics g = GdiDrawing.Graphics.FromImage(sheet))
            {
                g.SmoothingMode = GdiDrawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = GdiDrawing.Text.TextRenderingHint.ClearTypeGridFit;
                using (GdiDrawing.SolidBrush darkStrip = new GdiDrawing.SolidBrush(GdiDrawing.Color.FromArgb(28, 28, 30)))
                using (GdiDrawing.SolidBrush lightStrip = new GdiDrawing.SolidBrush(GdiDrawing.Color.FromArgb(240, 240, 244)))
                using (GdiDrawing.Font lblFont = new GdiDrawing.Font("Segoe UI", 12.0f, GdiDrawing.FontStyle.Bold, GdiDrawing.GraphicsUnit.Pixel))
                using (GdiDrawing.SolidBrush darkText = new GdiDrawing.SolidBrush(GdiDrawing.Color.FromArgb(28, 28, 30)))
                using (GdiDrawing.SolidBrush lightText = new GdiDrawing.SolidBrush(GdiDrawing.Color.White))
                {
                    g.FillRectangle(darkStrip, 0, 0, 520, 130);
                    g.FillRectangle(lightStrip, 0, 130, 520, 130);
                    g.DrawString("Dark Taskbar", lblFont, lightText, 16, 12);
                    g.DrawString("Light Taskbar", lblFont, darkText, 16, 142);

                    uint[] pcts = new uint[] { 42, 76, 91, 50 };
                    bool[] opts = new bool[] { false, false, false, true };
                    string[] labels = new string[] { "42%", "76%", "91%", "Opt" };

                    for (int i = 0; i < 4; i++)
                    {
                        int x = 32 + i * 120;
                        using (GdiDrawing.Bitmap bDark32 = TrayIconRenderer.RenderTrayBitmap(pcts[i], opts[i], 32, false))
                        using (GdiDrawing.Bitmap bDark64 = TrayIconRenderer.RenderTrayBitmap(pcts[i], opts[i], 64, false))
                        using (GdiDrawing.Bitmap bLight32 = TrayIconRenderer.RenderTrayBitmap(pcts[i], opts[i], 32, true))
                        using (GdiDrawing.Bitmap bLight64 = TrayIconRenderer.RenderTrayBitmap(pcts[i], opts[i], 64, true))
                        {
                            g.DrawImage(bDark32, x, 58, 32, 32);
                            g.DrawImage(bDark64, x + 42, 42, 64, 64);
                            g.DrawString(labels[i], lblFont, lightText, x + 2, 108);

                            g.DrawImage(bLight32, x, 188, 32, 32);
                            g.DrawImage(bLight64, x + 42, 172, 64, 64);
                            g.DrawString(labels[i], lblFont, darkText, x + 2, 238);
                        }
                    }
                }
                sheet.Save(Path.Combine(outputDir, "preview_tray_icons.png"), GdiImaging.ImageFormat.Png);
            }

            // 2. Render 2x HiDPI WPF Popover & Context Menu over official macOS 27 wallpapers
            MemorySnapshot sampleSnap = new MemorySnapshot();
            sampleSnap.TotalPhysicalBytes = 16UL * 1024UL * 1024UL * 1024UL;
            sampleSnap.AvailablePhysicalBytes = 4194304000UL;
            sampleSnap.MemoryLoadPercent = 74;

            WpfPopupWindow.RenderPreviewToFile(
                Path.Combine(outputDir, "preview_popup_dark.png"),
                true,
                GlassTier.Regular,
                sampleSnap,
                "已释放 1.54 GB · 84% → 74%（141 个进程）",
                File.Exists(wpDark) ? wpDark : null);

            WpfPopupWindow.RenderPreviewToFile(
                Path.Combine(outputDir, "preview_popup_light.png"),
                false,
                GlassTier.Regular,
                sampleSnap,
                "已释放 1.54 GB · 84% → 74%（141 个进程）",
                File.Exists(wpLight) ? wpLight : null);

            WpfContextMenuWindow.RenderPreviewToFile(
                Path.Combine(outputDir, "preview_context_menu_dark.png"),
                true,
                GlassTier.Regular,
                sampleSnap,
                1,
                File.Exists(wpDark) ? wpDark : null);

            WpfContextMenuWindow.RenderPreviewToFile(
                Path.Combine(outputDir, "preview_context_menu_light.png"),
                false,
                GlassTier.Regular,
                sampleSnap,
                1,
                File.Exists(wpLight) ? wpLight : null);
        }
    }
}
