using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HeadsetAutoSwitch
{
    [DataContract]
    internal sealed class DefaultProfiles
    {
        [DataMember] public int Version = 0;
        [DataMember] public List<LearnedProfile> Profiles = null;

        public static List<LearnedProfile> Load()
        {
            return Load(AppDomain.CurrentDomain.BaseDirectory);
        }

        internal static List<LearnedProfile> Load(string applicationDirectory)
        {
            string path = Path.Combine(applicationDirectory, "config", "learned-profiles.json");
            if (!File.Exists(path))
                throw new FileNotFoundException("Default learned profiles are missing: " + path +
                    ". Restore the config folder beside the executable.", path);
            try
            {
                using (Stream stream = File.OpenRead(path)) return Read(stream);
            }
            catch (SerializationException ex)
            {
                throw new InvalidDataException("Invalid default learned profiles in " + path + ": " + ex.Message, ex);
            }
        }

        internal static List<LearnedProfile> Read(Stream stream)
        {
            var catalog = (DefaultProfiles)new DataContractJsonSerializer(typeof(DefaultProfiles)).ReadObject(stream);
            if (catalog == null || catalog.Version != 1 || catalog.Profiles == null)
                throw new SerializationException("Unsupported or incomplete default profile catalog.");
            var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LearnedProfile profile in catalog.Profiles)
            {
                if (profile == null) throw new SerializationException("A default profile is missing.");
                string error = profile.Validate();
                if (error != null) throw new SerializationException("Invalid default profile: " + error);
                if (!String.IsNullOrEmpty(profile.ReceiverPath))
                    throw new SerializationException("Default profiles must use UsbInterface, not a computer-specific ReceiverPath.");
                if (!identities.Add(profile.Identity))
                    throw new SerializationException("Duplicate default profile hardware/interface identity.");
            }
            return catalog.Profiles;
        }
    }
}
