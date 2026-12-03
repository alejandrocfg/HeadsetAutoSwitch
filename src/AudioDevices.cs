using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HeadsetAutoSwitch
{
    internal sealed class AudioEndpoint
    {
        public string Id;
        public string Name;
        public override string ToString() { return Name; }
    }

    internal static class AudioDevices
    {
        public static List<AudioEndpoint> Enumerate()
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection collection = null;
            var result = new List<AudioEndpoint>();
            try
            {
                Check(enumerator.EnumAudioEndpoints(0, 1, out collection));
                uint count;
                Check(collection.GetCount(out count));
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    IPropertyStore properties = null;
                    try
                    {
                        Check(collection.Item(i, out device));
                        string id;
                        Check(device.GetId(out id));
                        Check(device.OpenPropertyStore(0, out properties));
                        var key = new PropertyKey { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 14 };
                        PropVariant value;
                        Check(properties.GetValue(ref key, out value));
                        try
                        {
                            if (value.Type != 31) throw new InvalidOperationException("Unexpected audio endpoint name type.");
                            result.Add(new AudioEndpoint { Id = id, Name = Marshal.PtrToStringUni(value.Pointer) });
                        }
                        finally { PropVariantClear(ref value); }
                    }
                    finally
                    {
                        Release(properties);
                        Release(device);
                    }
                }
                result.Sort((a, b) => String.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
                return result;
            }
            finally { Release(collection); Release(enumerator); }
        }

        public static string DefaultId(int role)
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice device = null;
            try
            {
                Check(enumerator.GetDefaultAudioEndpoint(0, role, out device));
                string id;
                Check(device.GetId(out id));
                return id;
            }
            finally { Release(device); Release(enumerator); }
        }

        public static void SetDefault(string endpointId)
        {
            bool active = Enumerate().Exists(endpoint => endpoint.Id == endpointId);
            if (!active) throw new InvalidOperationException("The selected playback output is unavailable. Reconnect it or select another output.");
            var policy = (IPolicyConfig)new PolicyConfig();
            try
            {
                // This Windows API is undocumented; verify all three roles instead of assuming success.
                for (int role = 0; role < 3; role++) Check(policy.SetDefaultEndpoint(endpointId, role));
                for (int role = 0; role < 3; role++)
                    if (DefaultId(role) != endpointId)
                        throw new InvalidOperationException("Windows did not apply the output to all default playback roles.");
            }
            finally { Release(policy); }
        }

        public static void ProbeSwitchingApi()
        {
            var policy = (IPolicyConfig)new PolicyConfig();
            Release(policy);
        }

        private static void Check(int result) { Marshal.ThrowExceptionForHR(result); }
        private static void Release(object value) { if (value != null) Marshal.ReleaseComObject(value); }

        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PropertyKey { public Guid FormatId; public uint PropertyId; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Pointer;
        }
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IMMDeviceCollection collection);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr callback);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr callback);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object value);
            [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore properties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out uint state);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] private class PolicyConfig { }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat(IntPtr id, IntPtr format);
            [PreserveSig] int GetDeviceFormat(IntPtr id, int defaults, IntPtr format);
            [PreserveSig] int ResetDeviceFormat(IntPtr id);
            [PreserveSig] int SetDeviceFormat(IntPtr id, IntPtr endpointFormat, IntPtr mixFormat);
            [PreserveSig] int GetProcessingPeriod(IntPtr id, int defaults, IntPtr period, IntPtr minimum);
            [PreserveSig] int SetProcessingPeriod(IntPtr id, IntPtr period);
            [PreserveSig] int GetShareMode(IntPtr id, IntPtr mode);
            [PreserveSig] int SetShareMode(IntPtr id, IntPtr mode);
            [PreserveSig] int GetPropertyValue(IntPtr id, IntPtr key, IntPtr value);
            [PreserveSig] int SetPropertyValue(IntPtr id, IntPtr key, IntPtr value);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            [PreserveSig] int SetEndpointVisibility(IntPtr id, int visible);
        }
    }
}
