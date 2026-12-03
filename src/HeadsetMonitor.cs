using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace HeadsetAutoSwitch
{
    internal sealed class MonitorUpdate
    {
        public PowerState State;
        public string Message;
        public bool Error;
    }

    internal sealed class HeadsetMonitor : IDisposable
    {
        private readonly string path;
        private readonly Action<MonitorUpdate> notify;
        private readonly List<LearnedProfile> learned;
        private readonly ManualResetEvent stopping = new ManualResetEvent(false);
        private readonly Thread worker;
        private bool disposed;
        private string lastMessage;

        public HeadsetMonitor(string path, Action<MonitorUpdate> notify, List<LearnedProfile> learned = null)
        {
            this.path = path;
            this.notify = notify;
            this.learned = learned;
            worker = new Thread(Run) { IsBackground = true, Name = "Passive headset HID reader" };
            worker.Start();
        }

        private void Publish(PowerState state, string message, bool error)
        {
            if (stopping.WaitOne(0)) return;
            if (lastMessage == message) return;
            Log.Write(message);
            lastMessage = message;
            notify(new MonitorUpdate { State = state, Message = message, Error = error });
        }

        private void Run()
        {
            while (!stopping.WaitOne(0))
            {
                try
                {
                    HidDevice device = HidDevices.Enumerate(true)
                        .Find(d => String.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));
                    if (device == null)
                    {
                        Publish(PowerState.Unknown, "Receiver disconnected. Waiting for the selected receiver; power unknown.", false);
                    }
                    else
                    {
                        IHeadsetProtocol protocol = Protocols.Find(device, learned);
                        if (protocol == null)
                        {
                            Publish(PowerState.Unknown, "No profile for this receiver - use Discover / add a headset. Audio outputs are unchanged.", false);
                            return;
                        }
                        using (SafeFileHandle opened = HidDevices.Open(path, true))
                        {
                            if (opened.IsInvalid) throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                            if (stopping.WaitOne(0)) break;
                            Publish(PowerState.Unknown, "Receiver connected. Power unknown - turn the headset off/on to detect state.", false);
                            byte[] buffer = new byte[Math.Max(64, (int)device.InputLength)];
                            while (!stopping.WaitOne(0))
                            {
                                int count = Read(opened, buffer, stopping);
                                if (count < 0) break;
                                if (count == 0) throw new IOException("The receiver closed its input stream.");
                                PowerState state = protocol.Decode(buffer, count);
                                if (state != PowerState.Unknown)
                                    Publish(state, "Headset " + (state == PowerState.On ? "on" : "off") + ".", false);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is Win32Exception || ex is IOException || ex is NotSupportedException || ex is UnauthorizedAccessException))
                        throw;
                    Publish(PowerState.Unknown, "Receiver error: " + ex.Message + " Retrying; power unknown.", true);
                }
                if (stopping.WaitOne(2000)) break;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stopping.Set();
            if (worker.Join(3000)) stopping.Dispose();
            else Log.Write("HID reader did not stop in time; generation guard prevents stale switching.");
        }

        internal static int Read(SafeFileHandle handle, byte[] buffer, WaitHandle stop)
        {
            using (var completed = new ManualResetEvent(false))
            {
                IntPtr memory = Marshal.AllocHGlobal(buffer.Length);
                IntPtr overlapped = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(OverlappedData)));
                try
                {
                    // The low bit keeps completion off any IO completion port associated with the handle.
                    IntPtr eventHandle = new IntPtr(completed.SafeWaitHandle.DangerousGetHandle().ToInt64() | 1);
                    Marshal.StructureToPtr(new OverlappedData { Event = eventHandle }, overlapped, false);
                    int count;
                    if (!HidDevices.Native.ReadFile(handle, memory, buffer.Length, out count, overlapped))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != 997) throw new Win32Exception(error);
                        int signaled = WaitHandle.WaitAny(new WaitHandle[] { completed, stop });
                        if (signaled == 1) HidDevices.Native.CancelIoEx(handle, overlapped);
                        bool succeeded = HidDevices.Native.GetOverlappedResult(handle, overlapped, out count, true);
                        error = Marshal.GetLastWin32Error();
                        if (signaled == 1) return -1;
                        if (!succeeded) throw new Win32Exception(error);
                    }
                    Marshal.Copy(memory, buffer, 0, count);
                    return count;
                }
                finally { Marshal.FreeHGlobal(overlapped); Marshal.FreeHGlobal(memory); }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct OverlappedData
        {
            public IntPtr Internal, InternalHigh;
            public uint Offset, OffsetHigh;
            public IntPtr Event;
        }
    }
}
