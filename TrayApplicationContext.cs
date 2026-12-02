using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using GdiDrawing = System.Drawing;

namespace RamOptimization
{
    internal sealed class TrayApplicationController : IDisposable
    {
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "RAM optimization";
        private const string LegacyRunValueName = "MemoryOptimizerTray";
        private const uint AutoOptimizeThresholdPercent = 85;
        private static readonly TimeSpan AutoOptimizeCooldown = TimeSpan.FromMinutes(5);

        private readonly Forms.NotifyIcon _notifyIcon;
        private readonly DispatcherTimer _pollTimer;
        private readonly WpfPopupWindow _popupWindow;
        private readonly WpfContextMenuWindow _contextMenuWindow;
        private readonly bool _isAdmin;

        private GdiDrawing.Icon _currentIcon;
        private uint _lastRenderedPercent = 999;
        private bool _lastRenderedOptimizing;
        private bool _lastTaskbarLightTheme;
        private bool _isOptimizing;
        private bool _autoOptimizeEnabled;
        private GlassTier _glassTier;
        private ThemePreference _themePreference;
        private DateTime _lastAutoOptimizeUtc = DateTime.MinValue;
        private string _lastStatusText = "点击右上角「立即优化」释放闲置内存";

        public TrayApplicationController()
        {
            _isAdmin = MemoryOptimizer.IsRunningAsAdministrator();
            LoadSettings(out _autoOptimizeEnabled, out _glassTier, out _themePreference);
            _lastTaskbarLightTheme = TrayIconRenderer.DetectTaskbarLightTheme();

            _notifyIcon = new Forms.NotifyIcon();
            _notifyIcon.Visible = true;
            _notifyIcon.ContextMenuStrip = null;
            _notifyIcon.MouseUp += OnTrayMouseUp;
            _notifyIcon.DoubleClick += OnTrayDoubleClick;

            _popupWindow = new WpfPopupWindow(
                _isAdmin,
                _autoOptimizeEnabled,
                IsAutoStartEnabled(),
                _glassTier,
                _themePreference,
                delegate { StartOptimizeAsync(true); },
                delegate(bool enabled) { SetAutoOptimize(enabled); },
                delegate(bool enabled) { SetAutoStart(enabled); },
                delegate { RestartElevated(); },
                delegate(GlassTier tier) { SetGlassTier(tier); },
                delegate(ThemePreference pref) { SetThemePreference(pref); },
                delegate { ExitApplication(); });

            _contextMenuWindow = new WpfContextMenuWindow(
                delegate { StartOptimizeAsync(true); },
                delegate { TogglePopup(true); },
                delegate(bool enabled) { SetAutoOptimize(enabled); },
                delegate { RestartElevated(); },
                delegate(bool enabled) { SetAutoStart(enabled); },
                delegate { ExitApplication(); });

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromSeconds(2);
            _pollTimer.Tick += delegate { RefreshMemoryStatus(true); };
            _pollTimer.Start();

            RefreshMemoryStatus(false);

            // Trim idle working set shortly after startup so the tray app stays lightweight
            DispatcherTimer trimTimer = new DispatcherTimer();
            trimTimer.Interval = TimeSpan.FromSeconds(1.5);
            trimTimer.Tick += delegate
            {
                trimTimer.Stop();
                GC.Collect();
                NativeMethods.TrimSelfWorkingSet();
            };
            trimTimer.Start();
        }

        private void OnTrayMouseUp(object sender, Forms.MouseEventArgs e)
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                if (_contextMenuWindow.IsVisible)
                {
                    _contextMenuWindow.Hide();
                }

                if (_popupWindow.IsVisible)
                {
                    _popupWindow.Hide();
                    return;
                }

                if (_popupWindow.WasRecentlyDeactivated())
                {
                    return;
                }

                TogglePopup(false);
            }
            else if (e.Button == Forms.MouseButtons.Right)
            {
                if (_popupWindow.IsVisible)
                {
                    _popupWindow.Hide();
                }

                if (_contextMenuWindow.IsVisible)
                {
                    _contextMenuWindow.Hide();
                    return;
                }

                if (_contextMenuWindow.WasRecentlyDeactivated())
                {
                    return;
                }

                _contextMenuWindow.ShowAtCursor(
                    Forms.Cursor.Position,
                    MemoryOptimizer.GetSnapshot(),
                    _isOptimizing,
                    _autoOptimizeEnabled,
                    IsAutoStartEnabled(),
                    _isAdmin,
                    _glassTier,
                    _themePreference);
            }
        }

        private void OnTrayDoubleClick(object sender, EventArgs e)
        {
            if (_contextMenuWindow.IsVisible)
            {
                _contextMenuWindow.Hide();
            }
            StartOptimizeAsync(true);
        }

        private void TogglePopup(bool forceShow)
        {
            if (_popupWindow.IsVisible && !forceShow)
            {
                _popupWindow.Hide();
                return;
            }

            MemorySnapshot snap = MemoryOptimizer.GetSnapshot();
            _popupWindow.SyncOptions(_autoOptimizeEnabled, IsAutoStartEnabled(), _glassTier, _themePreference);
            _popupWindow.UpdateState(snap, _isOptimizing, _lastStatusText);
            _popupWindow.ShowNearTaskbar();
        }

        private void RefreshMemoryStatus(bool allowAutoOptimize)
        {
            MemorySnapshot snap = MemoryOptimizer.GetSnapshot();
            UpdateTrayIcon(snap);

            if (_popupWindow.IsVisible)
            {
                _popupWindow.UpdateState(snap, _isOptimizing, _lastStatusText);
            }

            if (allowAutoOptimize &&
                _autoOptimizeEnabled &&
                !_isOptimizing &&
                snap.MemoryLoadPercent >= AutoOptimizeThresholdPercent &&
                (DateTime.UtcNow - _lastAutoOptimizeUtc) >= AutoOptimizeCooldown)
            {
                _lastAutoOptimizeUtc = DateTime.UtcNow;
                StartOptimizeAsync(false);
            }
        }

        private void UpdateTrayIcon(MemorySnapshot snap)
        {
            uint pct = snap.MemoryLoadPercent;
            bool lightTaskbar = TrayIconRenderer.DetectTaskbarLightTheme();
            if (pct != _lastRenderedPercent ||
                _isOptimizing != _lastRenderedOptimizing ||
                lightTaskbar != _lastTaskbarLightTheme ||
                _currentIcon == null)
            {
                int iconSize = Math.Max(32, Forms.SystemInformation.SmallIconSize.Width * 2);
                GdiDrawing.Icon nextIcon = TrayIconRenderer.RenderTrayIcon(pct, _isOptimizing, iconSize);
                GdiDrawing.Icon prevIcon = _currentIcon;
                _currentIcon = nextIcon;
                _notifyIcon.Icon = _currentIcon;
                _lastRenderedPercent = pct;
                _lastRenderedOptimizing = _isOptimizing;
                _lastTaskbarLightTheme = lightTaskbar;

                if (prevIcon != null)
                {
                    prevIcon.Dispose();
                }
            }

            string tip = string.Format(
                "RAM optimization · {0}%\n已用 {1} / {2}\n可用 {3}",
                snap.MemoryLoadPercent,
                MemoryOptimizer.FormatSize(snap.UsedPhysicalBytes),
                MemoryOptimizer.FormatSize(snap.TotalPhysicalBytes),
                MemoryOptimizer.FormatSize(snap.AvailablePhysicalBytes));

            if (tip.Length > 63)
            {
                tip = string.Format(
                    "RAM optimization · {0}% ({1}/{2})",
                    snap.MemoryLoadPercent,
                    MemoryOptimizer.FormatSize(snap.UsedPhysicalBytes),
                    MemoryOptimizer.FormatSize(snap.TotalPhysicalBytes));
            }
            _notifyIcon.Text = tip;
        }

        private async void StartOptimizeAsync(bool showBalloon)
        {
            if (_isOptimizing)
            {
                return;
            }

            _isOptimizing = true;
            _lastStatusText = "正在检查内存使用情况…";
            RefreshMemoryStatus(false);

            OptimizationResult result = null;
            try
            {
                result = await Task.Run(delegate
                {
                    return MemoryOptimizer.Optimize(delegate(string stepText)
                    {
                        _lastStatusText = stepText;
                        Application app = Application.Current;
                        if (app != null && app.Dispatcher != null)
                        {
                            app.Dispatcher.BeginInvoke((Action)delegate
                            {
                                _popupWindow.UpdateState(MemoryOptimizer.GetSnapshot(), true, stepText);
                            });
                        }
                    });
                });
            }
            finally
            {
                _isOptimizing = false;
            }

            if (result != null)
            {
                string wsFreed = MemoryOptimizer.FormatSize(result.WorkingSetCleanedBytes);
                string physFreed = MemoryOptimizer.FormatSize(result.PhysicalFreedBytes);
                _lastStatusText = string.Format(
                    "已释放 {0} · {1}% → {2}%（{3} 个进程）",
                    physFreed != "0 MB" ? physFreed : wsFreed,
                    result.BeforeSnapshot.MemoryLoadPercent,
                    result.AfterSnapshot.MemoryLoadPercent,
                    result.CleanedProcessCount);

                RefreshMemoryStatus(false);

                if (showBalloon)
                {
                    string balloonMsg = string.Format(
                        "已释放工作集 {0}（物理释放 {1}）\n内存占用: {2}% → {3}%，可用 {4}",
                        wsFreed,
                        physFreed,
                        result.BeforeSnapshot.MemoryLoadPercent,
                        result.AfterSnapshot.MemoryLoadPercent,
                        MemoryOptimizer.FormatSize(result.AfterSnapshot.AvailablePhysicalBytes));
                    _notifyIcon.ShowBalloonTip(2500, "RAM optimization", balloonMsg, Forms.ToolTipIcon.Info);
                }
            }
        }

        private void SetAutoOptimize(bool enabled)
        {
            _autoOptimizeEnabled = enabled;
            _popupWindow.SyncOptions(_autoOptimizeEnabled, IsAutoStartEnabled(), _glassTier, _themePreference);
            SaveSettings(_autoOptimizeEnabled, _glassTier, _themePreference);
        }

        private void SetGlassTier(GlassTier tier)
        {
            _glassTier = tier;
            _contextMenuWindow.SetGlassTier(_glassTier);
            SaveSettings(_autoOptimizeEnabled, _glassTier, _themePreference);
        }

        private void SetThemePreference(ThemePreference themePref)
        {
            _themePreference = themePref;
            _contextMenuWindow.SetThemePreference(_themePreference);
            SaveSettings(_autoOptimizeEnabled, _glassTier, _themePreference);
        }

        private static string GetSettingsPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RAM optimization");
            return Path.Combine(dir, "settings.txt");
        }

        private static void LoadSettings(out bool autoOptimize, out GlassTier glassTier, out ThemePreference themePref)
        {
            autoOptimize = false;
            glassTier = GlassTier.Regular;
            themePref = ThemePreference.Auto;
            try
            {
                string path = GetSettingsPath();
                if (!File.Exists(path)) return;

                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0) continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (string.Equals(k, "autoOptimize", StringComparison.OrdinalIgnoreCase))
                    {
                        autoOptimize = string.Equals(v, "1", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (string.Equals(k, "glassTier", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(v, "clear", StringComparison.OrdinalIgnoreCase)) glassTier = GlassTier.Clear;
                        else if (string.Equals(v, "tinted", StringComparison.OrdinalIgnoreCase)) glassTier = GlassTier.Tinted;
                        else glassTier = GlassTier.Regular;
                    }
                    else if (string.Equals(k, "theme", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(v, "light", StringComparison.OrdinalIgnoreCase)) themePref = ThemePreference.Light;
                        else if (string.Equals(v, "dark", StringComparison.OrdinalIgnoreCase)) themePref = ThemePreference.Dark;
                        else themePref = ThemePreference.Auto;
                    }
                }
            }
            catch
            {
            }
        }

        private static void SaveSettings(bool autoOptimize, GlassTier glassTier, ThemePreference themePref)
        {
            try
            {
                string path = GetSettingsPath();
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string tierStr = glassTier == GlassTier.Clear ? "clear" : (glassTier == GlassTier.Tinted ? "tinted" : "regular");
                string themeStr = themePref == ThemePreference.Light ? "light" : (themePref == ThemePreference.Dark ? "dark" : "auto");
                File.WriteAllText(
                    path,
                    string.Format(
                        "autoOptimize={0}{1}glassTier={2}{1}theme={3}{1}",
                        autoOptimize ? "1" : "0",
                        Environment.NewLine,
                        tierStr,
                        themeStr));
            }
            catch
            {
            }
        }

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(RunValueName);
                        return val != null && !string.IsNullOrEmpty(val.ToString());
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key != null)
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        key.DeleteValue(LegacyRunValueName, false);
                        if (enabled) key.SetValue(RunValueName, "\"" + exePath + "\"");
                        else key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch
            {
            }

            _popupWindow.SyncOptions(_autoOptimizeEnabled, IsAutoStartEnabled(), _glassTier, _themePreference);
        }

        private void RestartElevated()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                ExitApplication();
            }
            catch
            {
            }
        }

        public void ExitApplication()
        {
            Dispose();
            Application app = Application.Current;
            if (app != null)
            {
                app.Shutdown();
            }
        }

        public void Dispose()
        {
            _pollTimer.Stop();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            if (_currentIcon != null)
            {
                _currentIcon.Dispose();
                _currentIcon = null;
            }
            try { _popupWindow.Close(); } catch { }
            try { _contextMenuWindow.Close(); } catch { }
        }
    }
}
