using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HeadsetAutoSwitch
{
    internal sealed class HidDevice
    {
        public string Path;
        public string Product;
        public Guid ContainerId;
        public ushort VendorId, ProductId, UsagePage, Usage, InputLength;
        public bool Supported { get { return Protocols.Find(this) != null; } }
        public string Description
        {
            get
            {
                string usbInterface = "";
                int start = Path.IndexOf("&mi_", StringComparison.OrdinalIgnoreCase);
                if (start >= 0)
                {
                    int end = Path.IndexOf('#', start);
                    usbInterface = ", " + Path.Substring(start + 1, (end < 0 ? Path.Length : end) - start - 1);
                }
                return String.Format("{0} [VID {1:X4}, PID {2:X4}, usage {3:X4}:{4:X4}{5}]",
                    Product, VendorId, ProductId, UsagePage, Usage, usbInterface);
            }
        }
        public override string ToString()
        {
            return Description + (Supported ? " - configured" : " - not set up");
        }
    }

    internal static class HidDevices
    {
        public static List<HidDevice> Enumerate(bool includeOtherVendors = false)
        {
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var result = new List<HidDevice>();
            try
            {
                for (uint index = 0; ; index++)
                {
                    var data = new Native.InterfaceData();
                    data.Size = Marshal.SizeOf(typeof(Native.InterfaceData));
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 259) break;
                        throw new Win32Exception(error);
                    }
                    uint required;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
                    IntPtr detail = Marshal.AllocHGlobal((int)required);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        var deviceData = ReceiverCatalog.DeviceData.Create();
                        if (!Native.SetupDiGetDeviceInterfaceDetailWithDevice(set, ref data, detail, required, out required, ref deviceData))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (!includeOtherVendors && path.IndexOf("vid_046d", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        using (SafeFileHandle handle = Open(path, false))
                        {
                            if (handle.IsInvalid)
                            {
                                Log.Write("HID metadata unavailable: " + new Win32Exception(Marshal.GetLastWin32Error()).Message + " " + path);
                                continue;
                            }
                            var attributes = new Native.Attributes();
                            attributes.Size = Marshal.SizeOf(typeof(Native.Attributes));
                            if (!Native.HidD_GetAttributes(handle, ref attributes))
                            {
                                Log.Write("HID attributes unavailable: " + path);
                                continue;
                            }
                            IntPtr preparsed;
                            if (!Native.HidD_GetPreparsedData(handle, out preparsed))
                            {
                                Log.Write("HID descriptor unavailable: " + path);
                                continue;
                            }
                            try
                            {
                                Native.Caps caps;
                                int status = Native.HidP_GetCaps(preparsed, out caps);
                                if (status != 0x110000)
                                    throw new IOException("HidP_GetCaps failed: 0x" + status.ToString("X8"));
                                if (caps.UsagePage < 0xFF00 && !(includeOtherVendors && caps.UsagePage == 0x000C)) continue;
                                var product = new StringBuilder(128);
                                if (!Native.HidD_GetProductString(handle, product, product.Capacity * 2))
                                    product.Append("HID device");
                                result.Add(new HidDevice { Path = path, Product = product.ToString(),
                                    ContainerId = ReceiverCatalog.Container(set, ref deviceData),
                                    VendorId = attributes.VendorId, ProductId = attributes.ProductId,
                                    UsagePage = caps.UsagePage, Usage = caps.Usage, InputLength = caps.InputLength });
                            }
                            finally { Native.HidD_FreePreparsedData(preparsed); }
                        }
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return result;
        }

        public static SafeFileHandle Open(string path, bool read)
        {
            return Native.CreateFile(path, read ? 0x80000000u : 0u, 3, IntPtr.Zero, 3, read ? 0x40000000u : 0u, IntPtr.Zero);
        }

        internal static class Native
        {
            [StructLayout(LayoutKind.Sequential)]
            internal struct InterfaceData { public int Size; public Guid ClassGuid; public int Flags; public IntPtr Reserved; }
            [StructLayout(LayoutKind.Sequential)]
            internal struct Attributes { public int Size; public ushort VendorId, ProductId, Version; }
            [StructLayout(LayoutKind.Sequential)]
            internal struct Caps
            {
                public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
                public ushort LinkNodes, InputButtons, InputValues, InputIndices, OutputButtons, OutputValues, OutputIndices,
                    FeatureButtons, FeatureValues, FeatureIndices;
            }
            [DllImport("hid.dll")] internal static extern void HidD_GetHidGuid(out Guid guid);
            [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_GetAttributes(SafeFileHandle device, ref Attributes attributes);
            [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);
            [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_FreePreparsedData(IntPtr data);
            [DllImport("hid.dll")] internal static extern int HidP_GetCaps(IntPtr data, out Caps caps);
            [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_GetProductString(SafeFileHandle device, StringBuilder buffer, int length);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, uint flags);
            [DllImport("setupapi.dll", SetLastError = true)]
            internal static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, ref Guid guid, uint index, ref InterfaceData data);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, uint size,
                out uint required, IntPtr device);
            [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern bool SetupDiGetDeviceInterfaceDetailWithDevice(IntPtr set, ref InterfaceData data, IntPtr detail, uint size,
                out uint required, ref ReceiverCatalog.DeviceData device);
            [DllImport("setupapi.dll")] internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition,
                uint flags, IntPtr template);
            [DllImport("kernel32.dll", SetLastError = true)]
            internal static extern bool ReadFile(SafeFileHandle handle, IntPtr buffer, int count, out int read, IntPtr overlapped);
            [DllImport("kernel32.dll", SetLastError = true)]
            internal static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);
            [DllImport("kernel32.dll", SetLastError = true)]
            internal static extern bool GetOverlappedResult(SafeFileHandle handle, IntPtr overlapped, out int read, bool wait);
        }
    }
}
