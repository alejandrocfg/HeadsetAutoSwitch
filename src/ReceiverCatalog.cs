using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HeadsetAutoSwitch
{
    internal sealed class ReceiverGroup
    {
        public string Id;
        public string Name;
        public readonly List<HidDevice> Interfaces = new List<HidDevice>();
        public override string ToString() { return Name; }
    }

    internal static class ReceiverCatalog
    {
        internal static bool IsPhysicalContainer(Guid id)
        {
            // Windows' computer container is shared by unrelated internal/virtual devices.
            return id != Guid.Empty && id != new Guid("00000000-0000-0000-ffff-ffffffffffff");
        }

        public static List<ReceiverGroup> Group(List<HidDevice> devices, HashSet<Guid> audioContainers,
            List<LearnedProfile> profiles, bool includeUnmatched = false, bool allInterfaces = false)
        {
            var groups = new Dictionary<string, ReceiverGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (HidDevice device in devices)
            {
                bool known = Protocols.Find(device, profiles) != null;
                bool audio = IsPhysicalContainer(device.ContainerId) && audioContainers.Contains(device.ContainerId);
                if (!known && !audio && !includeUnmatched) continue;
                string id = IsPhysicalContainer(device.ContainerId) ? device.ContainerId.ToString() : device.Path;
                ReceiverGroup group;
                if (!groups.TryGetValue(id, out group))
                {
                    group = new ReceiverGroup { Id = id, Name = device.Product };
                    groups.Add(id, group);
                }
                group.Interfaces.Add(device);
            }
            foreach (ReceiverGroup group in groups.Values)
            {
                var known = group.Interfaces.FindAll(d => Protocols.Find(d, profiles) != null);
                if (known.Count > 0 && !allInterfaces)
                {
                    group.Interfaces.Clear();
                    group.Interfaces.AddRange(known);
                    group.Name = known[0].Product;
                }
                group.Interfaces.Sort((a, b) => String.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
            }
            var result = new List<ReceiverGroup>(groups.Values);
            // Same model on two physical receivers must remain separately selectable.
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ReceiverGroup group in result)
            {
                if (!counts.ContainsKey(group.Name)) counts[group.Name] = 0;
                counts[group.Name]++;
            }
            foreach (ReceiverGroup group in result)
                if (counts[group.Name] > 1)
                    group.Name += " [" + group.Id + "]";
            result.Sort((a, b) => String.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        public static HashSet<Guid> AudioContainers()
        {
            Guid media = new Guid("4d36e96c-e325-11ce-bfc1-08002be10318");
            IntPtr set = HidDevices.Native.SetupDiGetClassDevs(ref media, null, IntPtr.Zero, 2);
            if (set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var containers = new HashSet<Guid>();
            try
            {
                for (uint index = 0; ; index++)
                {
                    var data = DeviceData.Create();
                    if (!SetupDiEnumDeviceInfo(set, index, ref data))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 259) break;
                        throw new Win32Exception(error);
                    }
                    Guid container = Container(set, ref data);
                    if (IsPhysicalContainer(container)) containers.Add(container);
                }
            }
            finally { HidDevices.Native.SetupDiDestroyDeviceInfoList(set); }
            return containers;
        }

        internal static Guid Container(IntPtr set, ref DeviceData data)
        {
            var key = new PropertyKey { Format = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), Id = 2 };
            byte[] buffer = new byte[16];
            uint type, required;
            if (!SetupDiGetDeviceProperty(set, ref data, ref key, out type, buffer, 16, out required, 0))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 1168 || error == 13) return Guid.Empty;
                throw new Win32Exception(error);
            }
            return type == 13 && required == 16 ? new Guid(buffer) : Guid.Empty;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct DeviceData
        {
            public int Size;
            public Guid Class;
            public uint Instance;
            public IntPtr Reserved;
            public static DeviceData Create() { return new DeviceData { Size = Marshal.SizeOf(typeof(DeviceData)) }; }
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid Format; public uint Id; }
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceData data);
        [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDevicePropertyW", SetLastError = true)]
        private static extern bool SetupDiGetDeviceProperty(IntPtr set, ref DeviceData data, ref PropertyKey key,
            out uint type, byte[] buffer, uint size, out uint required, uint flags);
    }
}
