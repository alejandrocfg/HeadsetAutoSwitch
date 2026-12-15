using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace HeadsetAutoSwitch
{
    [DataContract]
    internal sealed class AppSettings
    {
        [DataMember] public int Version = 1;
        [DataMember] public bool Enabled;
        [DataMember] public string ReceiverPath = "";
        [DataMember] public string OnEndpointId = "";
        [DataMember] public string OffEndpointId = "";
        [DataMember(EmitDefaultValue = false)] public string ChargingEndpointId = "";
        [DataMember(EmitDefaultValue = false)] public List<LearnedProfile> LearnedProfiles;

        public string Validate()
        {
            if (Version != 1) return "Unsupported settings version.";
            if (!String.IsNullOrEmpty(ChargingEndpointId) &&
                (ChargingEndpointId == OnEndpointId || ChargingEndpointId == OffEndpointId))
                return "Choose a USB charging output that differs from the headset on and off outputs.";
            if (LearnedProfiles != null)
            {
                if (LearnedProfiles.Count > 32) return "A maximum of 32 learned headset profiles is supported.";
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (LearnedProfile profile in LearnedProfiles)
                {
                    if (profile == null) return "A learned headset profile is missing.";
                    string error = profile.Validate();
                    if (error != null) return error;
                    if (!paths.Add(profile.Identity)) return "Duplicate learned receiver identities are invalid.";
                }
            }
            if (!Enabled) return null;
            if (String.IsNullOrWhiteSpace(ReceiverPath)) return "Select a supported headset receiver.";
            if (String.IsNullOrWhiteSpace(OnEndpointId) || String.IsNullOrWhiteSpace(OffEndpointId))
                return "Select both playback outputs.";
            if (OnEndpointId == OffEndpointId) return "Choose different outputs for headset on and off.";
            return null;
        }
    }

    internal sealed class SettingsStore
    {
        public static readonly string DataDirectory =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeadsetAutoSwitch");
        public readonly string FilePath;

        public SettingsStore(string directory) { FilePath = Path.Combine(directory, "settings.json"); }

        public AppSettings Load()
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            using (var stream = File.OpenRead(FilePath))
            {
                var settings = (AppSettings)new DataContractJsonSerializer(typeof(AppSettings)).ReadObject(stream);
                if (settings == null) throw new SerializationException("The settings file is empty.");
                string error = settings.Validate();
                if (error != null) throw new SerializationException(error);
                return settings;
            }
        }

        public void Save(AppSettings settings)
        {
            string error = settings.Validate();
            if (error != null) throw new ArgumentException(error);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temporary = FilePath + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(AppSettings)).WriteObject(stream, settings);
                    stream.Flush(true);
                }
                if (File.Exists(FilePath)) File.Replace(temporary, FilePath, FilePath + ".bak");
                else File.Move(temporary, FilePath);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }

    internal static class StartupRegistration
    {
        private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "HeadsetAutoSwitch";

        internal static string Command(string executable) { return "\"" + executable + "\" --tray"; }

        public static bool IsEnabled(string executable)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Key))
                return key != null && String.Equals(key.GetValue(Name) as string, Command(executable), StringComparison.OrdinalIgnoreCase);
        }

        public static void Set(bool enabled, string executable)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (enabled) key.SetValue(Name, Command(executable), RegistryValueKind.String);
                else key.DeleteValue(Name, false);
            }
        }
    }

    internal static class Log
    {
        private static readonly object Gate = new object();
        public static string Failure { get; private set; }
        public static string FilePath { get { return Path.Combine(SettingsStore.DataDirectory, "app.log"); } }

        public static void Write(string message)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(SettingsStore.DataDirectory);
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 1024 * 1024)
                    {
                        if (File.Exists(FilePath + ".old")) File.Delete(FilePath + ".old");
                        File.Move(FilePath, FilePath + ".old");
                    }
                    File.AppendAllText(FilePath, DateTimeOffset.Now.ToString("o") + " " + message + Environment.NewLine, Encoding.UTF8);
                    Failure = null;
                }
                catch (IOException ex) { ReportFailure(ex); }
                catch (UnauthorizedAccessException ex) { ReportFailure(ex); }
            }
        }

        private static void ReportFailure(Exception ex)
        {
            Failure = "Cannot write diagnostic log: " + ex.Message;
            System.Diagnostics.Trace.TraceError(Failure);
        }
    }
}
