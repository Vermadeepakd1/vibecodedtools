using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using Application = System.Windows.Application;

namespace NightDimmer
{
    internal static class Program
    {
        private const string MutexName = "Local\\NightDimmer_SingleInstance_Mutex";
        private const string ShowEventName = "Local\\NightDimmer_ShowFlyout_Event";

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

        private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new IntPtr(-4);

        [STAThread]
        private static void Main(string[] args)
        {
            EnablePerMonitorDpi();

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExistingInstance();
                    return;
                }

                bool startMinimized = args != null && args.Any(a =>
                    string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

                RunApplication(startMinimized);
            }
        }

        private static void EnablePerMonitorDpi()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    ev.Set();
                }
            }
            catch
            {
                // Existing instance may be shutting down.
            }
        }

        private static void RunApplication(bool startMinimized)
        {
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };

            using (var controller = new NightDimmerController(app, startMinimized))
            {
                app.Run();
            }
        }
    }

    internal sealed class NightDimmerController : IDisposable
    {
        private const string ShowEventName = "Local\\NightDimmer_ShowFlyout_Event";

        private readonly Application _app;
        private readonly AppSettings _settings;
        private readonly BrightnessController _brightness;
        private readonly OverlayManager _overlay;
        private readonly HotkeyManager _hotkeys;
        private readonly HidBrightnessListener _hidListener;
        private readonly FlyoutWindow _flyout;
        private readonly OsdWindow _osd;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _appIcon;
        private readonly ToolStripMenuItem _startupMenuItem;
        private readonly EventWaitHandle _showEvent;
        private readonly RegisteredWaitHandle _showWaitHandle;
        private DateTime _lastZeroTransitionUtc = DateTime.MinValue;
        private DateTime _lastHidUpStepUtc = DateTime.MinValue;
        private bool _disposed;

        public NightDimmerController(Application app, bool startMinimized)
        {
            _app = app;
            _settings = SettingsManager.Load();
            if (startMinimized)
            {
                // Avoid booting into a heavily dimmed screen the next morning.
                _settings.ExtraDimPercent = 0;
            }

            _brightness = new BrightnessController(_settings.LearnedAsusDownEventId, _settings.LearnedAsusUpEventId);
            _overlay = new OverlayManager();
            _hotkeys = new HotkeyManager();
            _hidListener = new HidBrightnessListener();
            _flyout = new FlyoutWindow();
            _osd = new OsdWindow();
            _appIcon = CreateMoonIcon();

            _overlay.AddProtectedWindow(_flyout.GetHandle());
            _overlay.AddProtectedWindow(_osd.GetHandle());
            _osd.OsdShown += () => _overlay.EnsureProtectedWindowsAbove();

            var menu = new ContextMenuStrip();
            var openItem = new ToolStripMenuItem("Open Brightness Control");
            openItem.Click += (s, e) => ShowFlyout();

            var toggleItem = new ToolStripMenuItem("Toggle Night Dim (Ctrl+Alt+N)");
            toggleItem.Click += (s, e) => ToggleNightDim(showOsd: false);

            var resetItem = new ToolStripMenuItem("Reset to Normal (Ctrl+Alt+0)");
            resetItem.Click += (s, e) => ResetExtraDim(showOsd: false);

            _startupMenuItem = new ToolStripMenuItem("Start with Windows")
            {
                Checked = SettingsManager.IsStartupEnabled(),
                CheckOnClick = true
            };
            _startupMenuItem.Click += (s, e) => ToggleStartup(_startupMenuItem.Checked);

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => _app.Shutdown();

            menu.Items.Add(openItem);
            menu.Items.Add(toggleItem);
            menu.Items.Add(resetItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_startupMenuItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _appIcon,
                Visible = true,
                ContextMenuStrip = menu
            };
            _trayIcon.MouseClick += OnTrayMouseClick;

            _flyout.UnifiedLevelChanged += level => ApplyUnifiedLevel(level, showOsd: false, updateFlyout: false);
            _flyout.PresetExtraDimSelected += extraDim =>
            {
                if (extraDim == 0)
                {
                    ResetExtraDim(showOsd: false);
                }
                else
                {
                    ApplyUnifiedLevel(-extraDim, showOsd: false, updateFlyout: true);
                }
            };
            _flyout.SyncZeroToggled += enabled =>
            {
                _settings.SyncWithWindowsZero = enabled;
                SettingsManager.Save(_settings);
            };
            _flyout.StartupToggled += ToggleStartup;

            _hotkeys.HotkeyPressed += action => _app.Dispatcher.BeginInvoke(new Action(() => HandleHotkey(action)));
            _hidListener.BrightnessDownPressed += () => _app.Dispatcher.BeginInvoke(new Action(HandleHidBrightnessDown));
            _hidListener.BrightnessUpPressed += () => _app.Dispatcher.BeginInvoke(new Action(HandleHidBrightnessUp));
            _brightness.HardwareBrightnessDownKeyPressed += () => _app.Dispatcher.BeginInvoke(new Action(HandleHidBrightnessDown));
            _brightness.HardwareBrightnessUpKeyPressed += () => _app.Dispatcher.BeginInvoke(new Action(HandleHidBrightnessUp));
            _brightness.AsusEventIdsLearned += (downId, upId) => _app.Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.LearnedAsusDownEventId = downId;
                _settings.LearnedAsusUpEventId = upId;
                SettingsManager.Save(_settings);
            }));
            _brightness.ExternalHardwareBrightnessChanged += hw =>
                _app.Dispatcher.BeginInvoke(new Action(() => HandleExternalHardwareChange(hw)));

            bool createdEvent;
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out createdEvent);
            _showWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _showEvent,
                (state, timedOut) => _app.Dispatcher.BeginInvoke(new Action(ShowFlyout)),
                null,
                -1,
                false);

            _overlay.SetDimPercent(_settings.ExtraDimPercent);
            SyncUiState();

            if (!startMinimized)
            {
                ShowFlyout();
            }
        }

        private void OnTrayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            if (_flyout.IsVisible || (DateTime.UtcNow - _flyout.LastDeactivatedUtc).TotalMilliseconds < 250)
            {
                _flyout.Hide();
                return;
            }

            // Defer slightly so the Windows tray overflow popup finishes closing before we activate the flyout.
            _app.Dispatcher.BeginInvoke(new Action(ShowFlyout));
        }

        private void ShowFlyout()
        {
            if (!_flyout.IsUserDragging)
            {
                _brightness.RefreshHardwareBrightness();
                SyncUiState();
            }
            _flyout.PositionAndShow();
            _overlay.EnsureProtectedWindowsAbove();
        }

        private int GetUnifiedLevel()
        {
            if (_settings.ExtraDimPercent > 0)
            {
                return -_settings.ExtraDimPercent;
            }
            return _brightness.IsHardwareSupported ? _brightness.CurrentHardwareBrightness : 0;
        }

        private void ApplyUnifiedLevel(int level, bool showOsd, bool updateFlyout)
        {
            if (level < 0)
            {
                int extraDim = SettingsManager.Clamp(-level, 1, 85);
                _settings.ExtraDimPercent = extraDim;
                _settings.PreferredNightDimPercent = extraDim;

                if (_brightness.IsHardwareSupported && _brightness.CurrentHardwareBrightness > 0)
                {
                    _brightness.SetHardwareBrightness(0);
                }
                _overlay.SetDimPercent(extraDim);
            }
            else
            {
                _settings.ExtraDimPercent = 0;
                _overlay.SetDimPercent(0);
                if (_brightness.IsHardwareSupported)
                {
                    _brightness.SetHardwareBrightness(SettingsManager.Clamp(level, 0, 100));
                }
            }

            SettingsManager.Save(_settings);
            UpdateTrayTooltip();

            if (updateFlyout)
            {
                SyncUiState();
            }

            if (showOsd)
            {
                _osd.ShowStatus(GetUnifiedLevel(), _brightness.IsHardwareSupported);
            }
        }

        private void HandleHotkey(HotkeyAction action)
        {
            int current = GetUnifiedLevel();

            switch (action)
            {
                case HotkeyAction.StepDown:
                    {
                        int next;
                        if (current > 0)
                        {
                            int rem = current % 10;
                            next = rem == 0 ? current - 10 : current - rem;
                        }
                        else
                        {
                            int rem = (-current) % 10;
                            int step = (current == -80 || rem != 0) ? 5 : 10;
                            if (current > -80 && rem != 0)
                            {
                                next = -(((-current) / 10 + 1) * 10);
                            }
                            else
                            {
                                next = Math.Max(-85, current - step);
                            }
                        }
                        ApplyUnifiedLevel(next, showOsd: true, updateFlyout: true);
                        break;
                    }

                case HotkeyAction.StepUp:
                    {
                        int maxVal = _brightness.IsHardwareSupported ? 100 : 0;
                        int next;
                        if (current < 0)
                        {
                            if (current == -85)
                            {
                                next = -80;
                            }
                            else
                            {
                                int rem = (-current) % 10;
                                next = rem == 0 ? current + 10 : -(((-current) / 10) * 10);
                            }
                        }
                        else
                        {
                            int rem = current % 10;
                            next = rem == 0 ? current + 10 : ((current / 10) + 1) * 10;
                            next = Math.Min(maxVal, next);
                        }
                        ApplyUnifiedLevel(next, showOsd: true, updateFlyout: true);
                        break;
                    }

                case HotkeyAction.ToggleNightDim:
                    ToggleNightDim(showOsd: true);
                    break;

                case HotkeyAction.Reset:
                    ResetExtraDim(showOsd: true);
                    break;
            }
        }

        private void ToggleNightDim(bool showOsd)
        {
            if (_settings.ExtraDimPercent > 0)
            {
                ResetExtraDim(showOsd);
            }
            else
            {
                int target = SettingsManager.Clamp(_settings.PreferredNightDimPercent, 10, 85);
                ApplyUnifiedLevel(-target, showOsd: showOsd, updateFlyout: true);
            }
        }

        private void ResetExtraDim(bool showOsd)
        {
            int hw = _brightness.IsHardwareSupported ? _brightness.CurrentHardwareBrightness : 0;
            ApplyUnifiedLevel(hw, showOsd: showOsd, updateFlyout: true);
        }

        private void HandleHidBrightnessDown()
        {
            _brightness.RefreshHardwareBrightness();
            if (_brightness.IsHardwareSupported && _brightness.CurrentHardwareBrightness > 0 && _settings.ExtraDimPercent == 0)
            {
                return;
            }

            if ((DateTime.UtcNow - _lastZeroTransitionUtc).TotalMilliseconds < 450)
            {
                return;
            }

            int nextDim = _settings.ExtraDimPercent == 0
                ? SettingsManager.Clamp(_settings.PreferredNightDimPercent, 15, 85)
                : Math.Min(85, _settings.ExtraDimPercent + 15);

            _lastZeroTransitionUtc = DateTime.UtcNow;
            ApplyUnifiedLevel(-nextDim, showOsd: true, updateFlyout: true);
        }

        private void HandleHidBrightnessUp()
        {
            if (_settings.ExtraDimPercent <= 0)
            {
                return;
            }

            _lastHidUpStepUtc = DateTime.UtcNow;
            int nextDim = Math.Max(0, _settings.ExtraDimPercent - 15);
            if (nextDim > 0)
            {
                ApplyUnifiedLevel(-nextDim, showOsd: true, updateFlyout: true);
            }
            else
            {
                _settings.ExtraDimPercent = 0;
                _overlay.SetDimPercent(0);
                SettingsManager.Save(_settings);
                SyncUiState();
                _osd.ShowStatus(GetUnifiedLevel(), _brightness.IsHardwareSupported);
            }
        }

        private void HandleExternalHardwareChange(int hwBrightness)
        {
            if (_flyout.IsUserDragging)
            {
                return;
            }

            if (hwBrightness > 0 && _settings.ExtraDimPercent > 0 && (DateTime.UtcNow - _lastHidUpStepUtc).TotalMilliseconds < 650)
            {
                // Keep hardware at 0% while stepping back up through extra night dimming via Brightness Up key.
                _brightness.SetHardwareBrightness(0);
                SyncUiState();
                return;
            }

            if (_settings.SyncWithWindowsZero)
            {
                if (hwBrightness == 0)
                {
                    if (_settings.ExtraDimPercent == 0)
                    {
                        _lastZeroTransitionUtc = DateTime.UtcNow;
                        _settings.ExtraDimPercent = SettingsManager.Clamp(_settings.PreferredNightDimPercent, 15, 85);
                        _overlay.SetDimPercent(_settings.ExtraDimPercent);
                        SettingsManager.Save(_settings);
                        _osd.ShowStatus(-_settings.ExtraDimPercent, _brightness.IsHardwareSupported);
                    }
                    else if ((DateTime.UtcNow - _lastZeroTransitionUtc).TotalMilliseconds > 250)
                    {
                        _lastZeroTransitionUtc = DateTime.UtcNow;
                        int nextDim = Math.Min(85, _settings.ExtraDimPercent + 15);
                        _settings.ExtraDimPercent = nextDim;
                        _settings.PreferredNightDimPercent = nextDim;
                        _overlay.SetDimPercent(nextDim);
                        SettingsManager.Save(_settings);
                        _osd.ShowStatus(-nextDim, _brightness.IsHardwareSupported);
                    }
                }
                else if (hwBrightness > 0 && _settings.ExtraDimPercent > 0)
                {
                    _settings.ExtraDimPercent = 0;
                    _overlay.SetDimPercent(0);
                    SettingsManager.Save(_settings);
                    _osd.ShowStatus(hwBrightness, _brightness.IsHardwareSupported);
                }
            }

            SyncUiState();
        }

        private void ToggleStartup(bool enable)
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            SettingsManager.SetStartupEnabled(enable, exePath);
            bool actual = SettingsManager.IsStartupEnabled();
            _startupMenuItem.Checked = actual;
            SyncUiState();
        }

        private void SyncUiState()
        {
            UpdateTrayTooltip();
            _startupMenuItem.Checked = SettingsManager.IsStartupEnabled();
            _flyout.UpdateState(
                GetUnifiedLevel(),
                _brightness.IsHardwareSupported,
                _settings.SyncWithWindowsZero,
                _startupMenuItem.Checked);
        }

        private void UpdateTrayTooltip()
        {
            string text;
            if (_settings.ExtraDimPercent > 0)
            {
                text = string.Format("Night Dimmer: Night -{0}%", _settings.ExtraDimPercent);
            }
            else if (_brightness.IsHardwareSupported)
            {
                text = string.Format("Night Dimmer: {0}%", _brightness.CurrentHardwareBrightness);
            }
            else
            {
                text = "Night Dimmer: Off";
            }

            _trayIcon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static Icon CreateMoonIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var moonBrush = new SolidBrush(Color.FromArgb(255, 214, 107)))
                using (var starBrush = new SolidBrush(Color.FromArgb(255, 245, 195)))
                {
                    g.FillEllipse(moonBrush, 3, 3, 24, 24);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.FillEllipse(Brushes.Transparent, 11, 1, 21, 21);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.FillEllipse(starBrush, 22, 5, 4, 4);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_showWaitHandle != null) _showWaitHandle.Unregister(null);
            if (_showEvent != null) _showEvent.Dispose();

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _appIcon.Dispose();
            _hidListener.Dispose();
            _hotkeys.Dispose();
            _brightness.Dispose();
            _overlay.Dispose();
            _osd.Close();
            _flyout.Close();
        }
    }
}
