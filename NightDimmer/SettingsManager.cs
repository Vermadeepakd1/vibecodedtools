using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

namespace NightDimmer
{
    [DataContract]
    public class AppSettings
    {
        [DataMember]
        public int ExtraDimPercent { get; set; }

        [DataMember]
        public int PreferredNightDimPercent { get; set; }

        [DataMember]
        public bool SyncWithWindowsZero { get; set; }

        [DataMember]
        public long LearnedAsusDownEventId { get; set; }

        [DataMember]
        public long LearnedAsusUpEventId { get; set; }

        public AppSettings()
        {
            ExtraDimPercent = 0;
            PreferredNightDimPercent = 30;
            SyncWithWindowsZero = true;
            LearnedAsusDownEventId = -1;
            LearnedAsusUpEventId = -1;
        }
    }

    public static class SettingsManager
    {
        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegistryName = "NightDimmer";

        private static readonly string SettingsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NightDimmer");

        private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return new AppSettings();
                }

                using (FileStream fs = File.OpenRead(SettingsPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    var loaded = serializer.ReadObject(fs) as AppSettings;
                    if (loaded == null)
                    {
                        return new AppSettings();
                    }

                    loaded.ExtraDimPercent = Clamp(loaded.ExtraDimPercent, 0, 85);
                    loaded.PreferredNightDimPercent = Clamp(loaded.PreferredNightDimPercent, 10, 85);
                    return loaded;
                }
            }
            catch
            {
                return new AppSettings();
            }
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                using (FileStream fs = File.Create(SettingsPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    serializer.WriteObject(fs, settings);
                }
            }
            catch
            {
                // Ignore transient file I/O errors when persisting preferences.
            }
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    return key != null && key.GetValue(AppRegistryName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetStartupEnabled(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    if (enable)
                    {
                        key.SetValue(AppRegistryName, "\"" + exePath + "\" --minimized");
                    }
                    else
                    {
                        key.DeleteValue(AppRegistryName, false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
