using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NightDimmer
{
    public sealed class OverlayManager : IDisposable
    {
        private const int MaxDimPercent = 85;
        private readonly List<DimOverlayForm> _overlays = new List<DimOverlayForm>();
        private readonly List<IntPtr> _protectedHandles = new List<IntPtr>();
        private readonly Timer _topmostKeepAliveTimer;
        private int _dimPercent;
        private bool _disposed;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        private static readonly IntPtr HwndTopMost = new IntPtr(-1);
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpShowWindow = 0x0040;
        private const int SwShowNoActivate = 4;

        public OverlayManager()
        {
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            _topmostKeepAliveTimer = new Timer();
            _topmostKeepAliveTimer.Interval = 1500;
            _topmostKeepAliveTimer.Tick += OnKeepAliveTick;

            RebuildOverlays();
        }

        public void AddProtectedWindow(IntPtr handle)
        {
            if (handle != IntPtr.Zero && !_protectedHandles.Contains(handle))
            {
                _protectedHandles.Add(handle);
            }
            EnsureProtectedWindowsAbove();
        }

        public void EnsureProtectedWindowsAbove()
        {
            for (int i = 0; i < _protectedHandles.Count; i++)
            {
                IntPtr hwnd = _protectedHandles[i];
                if (hwnd != IntPtr.Zero && IsWindowVisible(hwnd))
                {
                    SetWindowPos(
                        hwnd,
                        HwndTopMost,
                        0, 0, 0, 0,
                        SwpNoMove | SwpNoSize | SwpNoActivate);
                }
            }
        }

        public void SetDimPercent(int percent)
        {
            _dimPercent = SettingsManager.Clamp(percent, 0, MaxDimPercent);
            ApplyDim();
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_disposed) return;
            RebuildOverlays();
            ApplyDim();
        }

        private void OnKeepAliveTick(object sender, EventArgs e)
        {
            if (_disposed || _dimPercent <= 0) return;

            for (int i = 0; i < _overlays.Count; i++)
            {
                DimOverlayForm form = _overlays[i];
                if (!form.IsDisposed && form.Visible)
                {
                    SetWindowPos(
                        form.Handle,
                        HwndTopMost,
                        0, 0, 0, 0,
                        SwpNoMove | SwpNoSize | SwpNoActivate);
                }
            }

            EnsureProtectedWindowsAbove();
        }

        private void RebuildOverlays()
        {
            foreach (DimOverlayForm form in _overlays)
            {
                if (!form.IsDisposed)
                {
                    form.Close();
                    form.Dispose();
                }
            }
            _overlays.Clear();

            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var overlay = new DimOverlayForm(screens[i].Bounds);
                // Force handle creation now so crossing 0% later never causes a focus glitch.
                IntPtr unused = overlay.Handle;
                _overlays.Add(overlay);
            }
        }

        private void ApplyDim()
        {
            if (_dimPercent <= 0)
            {
                _topmostKeepAliveTimer.Stop();
                for (int i = 0; i < _overlays.Count; i++)
                {
                    if (!_overlays[i].IsDisposed && _overlays[i].Visible)
                    {
                        _overlays[i].Hide();
                    }
                }
                return;
            }

            if (_overlays.Count != Screen.AllScreens.Length)
            {
                RebuildOverlays();
            }

            double opacity = _dimPercent / 100.0;
            Screen[] screens = Screen.AllScreens;

            for (int i = 0; i < _overlays.Count; i++)
            {
                DimOverlayForm form = _overlays[i];
                Rectangle bounds = i < screens.Length ? screens[i].Bounds : form.Bounds;
                form.Opacity = opacity;

                if (!form.Visible)
                {
                    ShowWindow(form.Handle, SwShowNoActivate);
                }

                SetWindowPos(
                    form.Handle,
                    HwndTopMost,
                    bounds.X,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height,
                    SwpNoActivate | SwpShowWindow);
            }

            _topmostKeepAliveTimer.Start();
            EnsureProtectedWindowsAbove();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _topmostKeepAliveTimer.Stop();
            _topmostKeepAliveTimer.Dispose();

            foreach (DimOverlayForm form in _overlays)
            {
                if (!form.IsDisposed)
                {
                    form.Close();
                    form.Dispose();
                }
            }
            _overlays.Clear();
        }

        private sealed class DimOverlayForm : Form
        {
            private const int WsExTransparent = 0x00000020;
            private const int WsExLayered = 0x00080000;
            private const int WsExToolWindow = 0x00000080;
            private const int WsExNoActivate = 0x08000000;
            private const int WsExTopMost = 0x00000008;

            public DimOverlayForm(Rectangle bounds)
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Bounds = bounds;
                BackColor = Color.Black;
                TopMost = true;
                Enabled = false;
                Opacity = 0.0;
            }

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExTopMost;
                    return cp;
                }
            }
        }
    }
}
