using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NightDimmer
{
    public enum HotkeyAction
    {
        StepDown = 1,
        StepUp = 2,
        ToggleNightDim = 3,
        Reset = 4
    }

    public sealed class HotkeyManager : NativeWindow, IDisposable
    {
        private const int WmHotkey = 0x0312;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModNoRepeat = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public event Action<HotkeyAction> HotkeyPressed;
        private bool _disposed;

        public HotkeyManager()
        {
            CreateHandle(new CreateParams());
            uint mods = ModControl | ModAlt | ModNoRepeat;
            RegisterHotKey(Handle, (int)HotkeyAction.StepDown, mods, (uint)Keys.Down);
            RegisterHotKey(Handle, (int)HotkeyAction.StepUp, mods, (uint)Keys.Up);
            RegisterHotKey(Handle, (int)HotkeyAction.ToggleNightDim, mods, (uint)Keys.N);
            RegisterHotKey(Handle, (int)HotkeyAction.Reset, mods, (uint)Keys.D0);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey)
            {
                int id = m.WParam.ToInt32();
                var handler = HotkeyPressed;
                if (handler != null && Enum.IsDefined(typeof(HotkeyAction), id))
                {
                    handler((HotkeyAction)id);
                }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (Handle != IntPtr.Zero)
            {
                UnregisterHotKey(Handle, (int)HotkeyAction.StepDown);
                UnregisterHotKey(Handle, (int)HotkeyAction.StepUp);
                UnregisterHotKey(Handle, (int)HotkeyAction.ToggleNightDim);
                UnregisterHotKey(Handle, (int)HotkeyAction.Reset);
                DestroyHandle();
            }
        }
    }
}
