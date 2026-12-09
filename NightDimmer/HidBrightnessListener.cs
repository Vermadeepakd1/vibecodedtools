using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NightDimmer
{
    public sealed class HidBrightnessListener : NativeWindow, IDisposable
    {
        private const int WmInput = 0x00FF;
        private const uint RidevInputSink = 0x00000100;
        private const uint RidInput = 0x10000003;
        private const uint RimTypeHid = 2;
        private const uint RidiPreparsedData = 0x20000005;
        private const ushort UsagePageConsumer = 0x0C;
        private const ushort UsageConsumerControl = 0x01;
        private const ushort UsageBrightnessUp = 0x006F;
        private const ushort UsageBrightnessDown = 0x0070;
        private const int HidpInput = 0;
        private const uint HidpStatusSuccess = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputDevice
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputHeader
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(
            RawInputDevice[] pRawInputDevices,
            uint uiNumDevices,
            int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputData(
            IntPtr hRawInput,
            uint uiCommand,
            IntPtr pData,
            ref uint pcbSize,
            int cbSizeHeader);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputDeviceInfo(
            IntPtr hDevice,
            uint uiCommand,
            IntPtr pData,
            ref uint pcbSize);

        [DllImport("hid.dll")]
        private static extern uint HidP_GetUsages(
            int reportType,
            ushort usagePage,
            ushort linkCollection,
            [Out] ushort[] usageList,
            ref uint usageLength,
            IntPtr preparsedData,
            [In] byte[] report,
            uint reportLength);

        private DateTime _lastDownTriggerUtc = DateTime.MinValue;
        private DateTime _lastUpTriggerUtc = DateTime.MinValue;
        private bool _disposed;

        public event Action BrightnessDownPressed;
        public event Action BrightnessUpPressed;

        public HidBrightnessListener()
        {
            CreateHandle(new CreateParams());

            var devices = new[]
            {
                new RawInputDevice
                {
                    usUsagePage = UsagePageConsumer,
                    usUsage = UsageConsumerControl,
                    dwFlags = RidevInputSink,
                    hwndTarget = Handle
                }
            };

            RegisterRawInputDevices(devices, (uint)devices.Length, Marshal.SizeOf(typeof(RawInputDevice)));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmInput && !_disposed)
            {
                ProcessRawInput(m.LParam);
            }
            base.WndProc(ref m);
        }

        private void ProcessRawInput(IntPtr hRawInput)
        {
            uint size = 0;
            int headerSize = Marshal.SizeOf(typeof(RawInputHeader));

            if (GetRawInputData(hRawInput, RidInput, IntPtr.Zero, ref size, headerSize) != 0 || size == 0)
            {
                return;
            }

            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetRawInputData(hRawInput, RidInput, buffer, ref size, headerSize) != size)
                {
                    return;
                }

                var header = (RawInputHeader)Marshal.PtrToStructure(buffer, typeof(RawInputHeader));
                if (header.dwType != RimTypeHid)
                {
                    return;
                }

                int dwSizeHid = Marshal.ReadInt32(buffer, headerSize);
                int dwCount = Marshal.ReadInt32(buffer, headerSize + 4);
                if (dwSizeHid <= 0 || dwCount <= 0)
                {
                    return;
                }

                uint preparsedSize = 0;
                GetRawInputDeviceInfo(header.hDevice, RidiPreparsedData, IntPtr.Zero, ref preparsedSize);
                if (preparsedSize == 0)
                {
                    return;
                }

                IntPtr preparsedData = Marshal.AllocHGlobal((int)preparsedSize);
                try
                {
                    if (GetRawInputDeviceInfo(header.hDevice, RidiPreparsedData, preparsedData, ref preparsedSize) == uint.MaxValue)
                    {
                        return;
                    }

                    byte[] report = new byte[dwSizeHid];
                    ushort[] usages = new ushort[32];

                    for (int i = 0; i < dwCount; i++)
                    {
                        IntPtr reportPtr = IntPtr.Add(buffer, headerSize + 8 + i * dwSizeHid);
                        Marshal.Copy(reportPtr, report, 0, dwSizeHid);

                        uint usageCount = (uint)usages.Length;
                        uint status = HidP_GetUsages(
                            HidpInput,
                            UsagePageConsumer,
                            0,
                            usages,
                            ref usageCount,
                            preparsedData,
                            report,
                            (uint)dwSizeHid);

                        if (status != HidpStatusSuccess)
                        {
                            continue;
                        }

                        for (uint u = 0; u < usageCount; u++)
                        {
                            if (usages[u] == UsageBrightnessDown)
                            {
                                if ((DateTime.UtcNow - _lastDownTriggerUtc).TotalMilliseconds > 140)
                                {
                                    _lastDownTriggerUtc = DateTime.UtcNow;
                                    var handler = BrightnessDownPressed;
                                    if (handler != null) handler();
                                }
                            }
                            else if (usages[u] == UsageBrightnessUp)
                            {
                                if ((DateTime.UtcNow - _lastUpTriggerUtc).TotalMilliseconds > 140)
                                {
                                    _lastUpTriggerUtc = DateTime.UtcNow;
                                    var handler = BrightnessUpPressed;
                                    if (handler != null) handler();
                                }
                            }
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(preparsedData);
                }
            }
            catch
            {
                // Ignore malformed HID packets.
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
