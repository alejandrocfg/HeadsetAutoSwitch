using System;
using System.Collections.Generic;

namespace HeadsetAutoSwitch
{
    internal enum PowerState { Unknown, Off, On }

    internal interface IHeadsetProtocol
    {
        string Name { get; }
        bool Supports(HidDevice device);
        PowerState Decode(byte[] report, int count);
    }

    internal static class Protocols
    {
        private static readonly List<LearnedProfile> Defaults = DefaultProfiles.Load();
        public static int DefaultCount { get { return Defaults.Count; } }
        public static IHeadsetProtocol Find(HidDevice device, List<LearnedProfile> learned = null)
        {
            if (learned != null)
            {
                foreach (LearnedProfile profile in learned)
                    if (!String.IsNullOrEmpty(profile.ReceiverPath) && profile.Supports(device)) return profile;
                foreach (LearnedProfile profile in learned)
                    if (String.IsNullOrEmpty(profile.ReceiverPath) && profile.Supports(device)) return profile;
            }
            foreach (LearnedProfile profile in Defaults)
                if (profile.Supports(device)) return profile;
            return null;
        }
    }
}
