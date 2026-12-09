using System;
using System.Management;
using System.Threading;

namespace NightDimmer
{
    public sealed class BrightnessController : IDisposable
    {
        private ManagementEventWatcher _watcher;
        private ManagementEventWatcher _asusWatcher;
        private Timer _pollTimer;
        private readonly object _wmiLock = new object();
        private DateTime _suppressExternalUntilUtc = DateTime.MinValue;
        private int _pendingTargetBrightness = -1;
        private int _workerScheduled;
        private int _lastReportedExternalValue = -1;
        private uint _lastAsusEventId;
        private DateTime _lastAsusEventUtc = DateTime.MinValue;
        private long _learnedAsusDownId = -1;
        private long _learnedAsusUpId = -1;
        private DateTime _lastAsusDownEmitUtc = DateTime.MinValue;
        private DateTime _lastAsusUpEmitUtc = DateTime.MinValue;
        private bool _disposed;

        public bool IsHardwareSupported { get; private set; }
        public int CurrentHardwareBrightness { get; private set; }

        public event Action<int> ExternalHardwareBrightnessChanged;
        public event Action HardwareBrightnessDownKeyPressed;
        public event Action HardwareBrightnessUpKeyPressed;
        public event Action<long, long> AsusEventIdsLearned;

        public BrightnessController(long learnedAsusDownId = -1, long learnedAsusUpId = -1)
        {
            _learnedAsusDownId = learnedAsusDownId;
            _learnedAsusUpId = learnedAsusUpId;
            _lastReportedExternalValue = RefreshHardwareBrightness();
            StartWatcher();
            StartAsusWatcher();
            _pollTimer = new Timer(OnPollTick, null, 1500, 1500);
        }

        public int RefreshHardwareBrightness()
        {
            // During active slider drags / rapid hotkeys, return our authoritative target so UI never flickers.
            if (DateTime.UtcNow < _suppressExternalUntilUtc && IsHardwareSupported)
            {
                return CurrentHardwareBrightness;
            }

            try
            {
                using (var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        byte level = Convert.ToByte(obj["CurrentBrightness"]);
                        IsHardwareSupported = true;
                        CurrentHardwareBrightness = level;
                        return level;
                    }
                }
            }
            catch
            {
                // WMI brightness may be unavailable on external monitors or restricted environments.
            }

            IsHardwareSupported = false;
            CurrentHardwareBrightness = 0;
            return 0;
        }

        public void SetHardwareBrightness(int percent)
        {
            int clamped = SettingsManager.Clamp(percent, 0, 100);
            CurrentHardwareBrightness = clamped;
            _lastReportedExternalValue = clamped;
            _suppressExternalUntilUtc = DateTime.UtcNow.AddMilliseconds(1200);

            lock (_wmiLock)
            {
                _pendingTargetBrightness = clamped;
            }

            if (Interlocked.CompareExchange(ref _workerScheduled, 1, 0) == 0)
            {
                ThreadPool.QueueUserWorkItem(ProcessPendingHardwareBrightness);
            }
        }

        private void ProcessPendingHardwareBrightness(object state)
        {
            try
            {
                while (!_disposed)
                {
                    int target;
                    lock (_wmiLock)
                    {
                        target = _pendingTargetBrightness;
                        _pendingTargetBrightness = -1;
                    }

                    if (target < 0)
                    {
                        break;
                    }

                    ApplyWmiBrightnessSync(target);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _workerScheduled, 0);
                // Re-check in case another target arrived right as we finished.
                bool hasMore;
                lock (_wmiLock)
                {
                    hasMore = _pendingTargetBrightness >= 0;
                }
                if (hasMore && !_disposed && Interlocked.CompareExchange(ref _workerScheduled, 1, 0) == 0)
                {
                    ThreadPool.QueueUserWorkItem(ProcessPendingHardwareBrightness);
                }
            }
        }

        private void ApplyWmiBrightnessSync(int clamped)
        {
            try
            {
                _suppressExternalUntilUtc = DateTime.UtcNow.AddMilliseconds(1200);
                using (var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)clamped });
                        IsHardwareSupported = true;
                    }
                }
            }
            catch
            {
                // Ignore if monitor driver rejects or does not support WMI brightness.
            }
        }

        private void StartWatcher()
        {
            try
            {
                var scope = new ManagementScope("root\\WMI");
                var query = new WqlEventQuery("SELECT * FROM WmiMonitorBrightnessEvent");
                _watcher = new ManagementEventWatcher(scope, query);
                _watcher.EventArrived += OnWmiBrightnessEventArrived;
                _watcher.Start();
            }
            catch
            {
                _watcher = null;
            }
        }

        private void StartAsusWatcher()
        {
            try
            {
                var scope = new ManagementScope("root\\WMI");
                var query = new WqlEventQuery("SELECT * FROM AsusAtkWmiEvent");
                _asusWatcher = new ManagementEventWatcher(scope, query);
                _asusWatcher.EventArrived += OnAsusEventArrived;
                _asusWatcher.Start();
            }
            catch
            {
                _asusWatcher = null;
            }
        }

        private void OnAsusEventArrived(object sender, EventArrivedEventArgs e)
        {
            if (_disposed) return;

            try
            {
                uint eventId = Convert.ToUInt32(e.NewEvent["EventID"]);
                _lastAsusEventId = eventId;
                _lastAsusEventUtc = DateTime.UtcNow;

                bool isDown = _learnedAsusDownId >= 0
                    ? eventId == (uint)_learnedAsusDownId
                    : (eventId >= 0x20 && eventId <= 0x2F);

                bool isUp = _learnedAsusUpId >= 0
                    ? eventId == (uint)_learnedAsusUpId
                    : (eventId >= 0x10 && eventId <= 0x1F);

                if (isDown && (DateTime.UtcNow - _lastAsusDownEmitUtc).TotalMilliseconds > 140)
                {
                    _lastAsusDownEmitUtc = DateTime.UtcNow;
                    var handler = HardwareBrightnessDownKeyPressed;
                    if (handler != null) handler();
                }
                else if (isUp && (DateTime.UtcNow - _lastAsusUpEmitUtc).TotalMilliseconds > 140)
                {
                    _lastAsusUpEmitUtc = DateTime.UtcNow;
                    var handler = HardwareBrightnessUpKeyPressed;
                    if (handler != null) handler();
                }
            }
            catch
            {
                // Ignore malformed ASUS WMI event payloads.
            }
        }

        private void TryLearnAsusEventDirection(int previousBrightness, int newBrightness)
        {
            if ((DateTime.UtcNow - _lastAsusEventUtc).TotalMilliseconds > 800)
            {
                return;
            }

            bool changed = false;
            if (newBrightness < previousBrightness && _learnedAsusDownId != _lastAsusEventId)
            {
                _learnedAsusDownId = _lastAsusEventId;
                changed = true;
            }
            else if (newBrightness > previousBrightness && _learnedAsusUpId != _lastAsusEventId)
            {
                _learnedAsusUpId = _lastAsusEventId;
                changed = true;
            }

            if (changed)
            {
                var handler = AsusEventIdsLearned;
                if (handler != null) handler(_learnedAsusDownId, _learnedAsusUpId);
            }
        }

        private void OnWmiBrightnessEventArrived(object sender, EventArrivedEventArgs e)
        {
            if (_disposed) return;

            try
            {
                if (DateTime.UtcNow < _suppressExternalUntilUtc)
                {
                    return;
                }

                byte brightness = Convert.ToByte(e.NewEvent["Brightness"]);
                int prev = _lastReportedExternalValue;
                IsHardwareSupported = true;
                CurrentHardwareBrightness = brightness;

                if (prev >= 0 && brightness != prev)
                {
                    TryLearnAsusEventDirection(prev, brightness);
                }

                _lastReportedExternalValue = brightness;
                var handler = ExternalHardwareBrightnessChanged;
                if (handler != null)
                {
                    handler(brightness);
                }
            }
            catch
            {
                // Ignore malformed WMI event payloads.
            }
        }

        private void OnPollTick(object state)
        {
            if (_disposed) return;
            if (DateTime.UtcNow < _suppressExternalUntilUtc) return;

            int latest = RefreshHardwareBrightness();
            if (!IsHardwareSupported) return;

            if (latest != _lastReportedExternalValue)
            {
                int prev = _lastReportedExternalValue;
                if (prev >= 0)
                {
                    TryLearnAsusEventDirection(prev, latest);
                }
                _lastReportedExternalValue = latest;
                var handler = ExternalHardwareBrightnessChanged;
                if (handler != null)
                {
                    handler(latest);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_pollTimer != null)
            {
                try { _pollTimer.Dispose(); } catch { }
                _pollTimer = null;
            }

            if (_asusWatcher != null)
            {
                try
                {
                    _asusWatcher.EventArrived -= OnAsusEventArrived;
                    _asusWatcher.Stop();
                    _asusWatcher.Dispose();
                }
                catch
                {
                }
                _asusWatcher = null;
            }

            if (_watcher != null)
            {
                try
                {
                    _watcher.EventArrived -= OnWmiBrightnessEventArrived;
                    _watcher.Stop();
                    _watcher.Dispose();
                }
                catch
                {
                }
                _watcher = null;
            }
        }
    }
}
