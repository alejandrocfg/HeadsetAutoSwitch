using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace HeadsetAutoSwitch
{
    [DataContract]
    internal sealed class LearnedProfile : IHeadsetProtocol
    {
        [DataMember] public string DisplayName;
        [DataMember] public string ReceiverPath;
        [DataMember(EmitDefaultValue = false)] public string UsbInterface = null;
        [DataMember] public ushort VendorId, ProductId, UsagePage, Usage;
        [DataMember] public List<byte[]> OnReports;
        [DataMember] public List<byte[]> OffReports;

        public string Name { get { return DisplayName + (String.IsNullOrEmpty(ReceiverPath) ? " (default learned)" : " (learned)"); } }

        public string Identity
        {
            get
            {
                return !String.IsNullOrEmpty(ReceiverPath) ? ReceiverPath :
                    String.Format("{0:X4}:{1:X4}:{2:X4}:{3:X4}:{4}", VendorId, ProductId, UsagePage, Usage, UsbInterface);
            }
        }

        public string Validate()
        {
            if (String.IsNullOrWhiteSpace(DisplayName) || DisplayName.Length > 64)
                return "A learned headset needs a name of 1-64 characters.";
            if (String.IsNullOrEmpty(ReceiverPath) ? !ValidInterface(UsbInterface) :
                String.IsNullOrWhiteSpace(ReceiverPath) || ReceiverPath.Length > 2048)
                return "A learned headset needs a receiver path, or a portable UsbInterface such as mi_05&col03.";
            if (UsagePage < 0xFF00 && UsagePage != 0x000C)
                return "Only vendor or consumer-control HID interfaces can be learned.";
            if (!ValidReports(OnReports) || !ValidReports(OffReports))
                return "A learned headset needs 1-8 complete reports per state (2-4096 bytes each).";
            var on = Keys(OnReports);
            if (on.Count != OnReports.Count || Keys(OffReports).Count != OffReports.Count)
                return "Duplicate learned reports are invalid.";
            on.IntersectWith(Keys(OffReports));
            if (on.Count != 0) return "A learned report cannot mean both on and off.";
            return null;
        }

        private static bool ValidReports(List<byte[]> reports)
        {
            return reports != null && reports.Count > 0 && reports.Count <= 8 &&
                reports.TrueForAll(r => r != null && r.Length >= 2 && r.Length <= 4096);
        }

        internal static HashSet<string> Keys(IEnumerable<byte[]> reports)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (byte[] report in reports) result.Add(Convert.ToBase64String(report));
            return result;
        }

        public bool Supports(HidDevice device)
        {
            if (device.VendorId != VendorId || device.ProductId != ProductId ||
                device.UsagePage != UsagePage || device.Usage != Usage) return false;
            return String.IsNullOrEmpty(ReceiverPath)
                ? String.Equals(InterfaceFromPath(device.Path), UsbInterface, StringComparison.OrdinalIgnoreCase)
                : String.Equals(device.Path, ReceiverPath, StringComparison.OrdinalIgnoreCase);
        }

        internal static string InterfaceFromPath(string path)
        {
            if (String.IsNullOrEmpty(path)) return null;
            var match = System.Text.RegularExpressions.Regex.Match(path,
                @"&(?<interface>mi_[0-9a-f]{2}(?:&col[0-9a-f]{2})?)(?=#)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return match.Success ? match.Groups["interface"].Value.ToLowerInvariant() : null;
        }

        private static bool ValidInterface(string value)
        {
            return value != null && System.Text.RegularExpressions.Regex.IsMatch(value,
                @"\Ami_[0-9a-f]{2}(?:&col[0-9a-f]{2})?\z",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public PowerState Decode(byte[] report, int count)
        {
            if (report == null || count < 2 || count > report.Length) return PowerState.Unknown;
            if (Matches(OnReports, report, count)) return PowerState.On;
            if (Matches(OffReports, report, count)) return PowerState.Off;
            return PowerState.Unknown;
        }

        private static bool Matches(List<byte[]> patterns, byte[] report, int count)
        {
            foreach (byte[] pattern in patterns)
            {
                if (pattern.Length != count) continue;
                bool equal = true;
                for (int i = 0; i < count && equal; i++) equal = pattern[i] == report[i];
                if (equal) return true;
            }
            return false;
        }
    }

    internal static class ProfileLearner
    {
        public static LearnedProfile Train(HidDevice device, string name, List<byte[]> baseline,
            List<byte[]> offFirst, List<byte[]> onFirst, List<byte[]> offSecond, List<byte[]> onSecond)
        {
            HashSet<string> off = LearnedProfile.Keys(offFirst);
            off.IntersectWith(LearnedProfile.Keys(offSecond));
            off.ExceptWith(LearnedProfile.Keys(baseline));
            off.ExceptWith(LearnedProfile.Keys(onFirst));
            off.ExceptWith(LearnedProfile.Keys(onSecond));
            HashSet<string> on = LearnedProfile.Keys(onFirst);
            on.IntersectWith(LearnedProfile.Keys(onSecond));
            on.ExceptWith(LearnedProfile.Keys(baseline));
            on.ExceptWith(LearnedProfile.Keys(offFirst));
            on.ExceptWith(LearnedProfile.Keys(offSecond));
            int onCount = on.Count, offCount = off.Count;
            if (onCount > 8 || offCount > 8)
                KeepStatePairs(on, off);
            var profile = new LearnedProfile { DisplayName = name.Trim(), ReceiverPath = device.Path,
                VendorId = device.VendorId, ProductId = device.ProductId, UsagePage = device.UsagePage, Usage = device.Usage,
                OnReports = Decode(on), OffReports = Decode(off) };
            string error = profile.Validate();
            if (error != null)
                throw new InvalidOperationException("No reliable, repeatable on/off signal was found on this interface. " +
                    "Repeated exclusive reports: " + onCount + " on, " + offCount + " off. " +
                    "Devices with changing/encrypted reports or no HID power events cannot be learned. " + error);
            return profile;
        }

        private static void KeepStatePairs(HashSet<string> on, HashSet<string> off)
        {
            var pairedOn = new HashSet<string>(StringComparer.Ordinal);
            var pairedOff = new HashSet<string>(StringComparer.Ordinal);
            List<byte[]> onReports = Decode(on), offReports = Decode(off);
            // Startup can repeat hundreds of status packets. Keep exact state counterparts,
            // not a masked/generalized pattern, and never pair different HID report IDs.
            foreach (byte[] onReport in onReports)
                foreach (byte[] offReport in offReports)
                {
                    if (onReport.Length != offReport.Length || onReport[0] != offReport[0]) continue;
                    int differences = 0;
                    for (int i = 1; i < onReport.Length && differences <= 1; i++)
                        if (onReport[i] != offReport[i]) differences++;
                    if (differences != 1) continue;
                    pairedOn.Add(Convert.ToBase64String(onReport));
                    pairedOff.Add(Convert.ToBase64String(offReport));
                }
            on.IntersectWith(pairedOn);
            off.IntersectWith(pairedOff);
        }

        // Prefers vendor-specific collections over consumer controls, then the smallest signal set.
        public static LearnedProfile Best(List<LearnedProfile> profiles)
        {
            LearnedProfile best = null;
            foreach (LearnedProfile p in profiles)
            {
                if (best == null) { best = p; continue; }
                bool vendor = p.UsagePage >= 0xFF00, bestVendor = best.UsagePage >= 0xFF00;
                if (vendor != bestVendor) { if (vendor) best = p; continue; }
                if (p.OnReports.Count + p.OffReports.Count < best.OnReports.Count + best.OffReports.Count) best = p;
            }
            return best;
        }

        private static List<byte[]> Decode(HashSet<string> reports)
        {
            var keys = new List<string>(reports);
            keys.Sort(StringComparer.Ordinal);
            return keys.ConvertAll(Convert.FromBase64String);
        }

        public static void Verify(LearnedProfile profile, List<byte[]> reports, PowerState expected)
        {
            if (expected == PowerState.Unknown) throw new ArgumentException("Choose an on/off verification state.");
            var seen = LearnedProfile.Keys(reports);
            List<byte[]> required = expected == PowerState.On ? profile.OnReports : profile.OffReports;
            foreach (byte[] pattern in required)
                if (!seen.Contains(Convert.ToBase64String(pattern)))
                    throw new InvalidOperationException("Verification did not repeat every learned " + expected.ToString().ToLowerInvariant() +
                        " signal. Nothing has been saved. Retry setup or choose another interface.");
            foreach (byte[] report in reports)
            {
                PowerState decoded = profile.Decode(report, report.Length);
                if (decoded != PowerState.Unknown && decoded != expected)
                    throw new InvalidOperationException("Verification also saw the opposite power signal. Nothing has been saved.");
            }
        }
    }
}
