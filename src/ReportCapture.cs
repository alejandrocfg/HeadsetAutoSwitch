using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace HeadsetAutoSwitch
{
    internal sealed class ReportCapture : IDisposable
    {
        private readonly HidDevice device;
        private readonly object gate = new object();
        private readonly ManualResetEvent stopping = new ManualResetEvent(false);
        private readonly Thread worker;
        private readonly Dictionary<string, byte[]> reports = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private bool recording, ready, disposed;
        private int total;
        private string error;

        public ReportCapture(HidDevice device)
        {
            this.device = device;
            worker = new Thread(Run) { IsBackground = true, Name = "Headset discovery input" };
            worker.Start();
        }

        public bool Ready { get { lock (gate) return ready; } }
        public string Error { get { lock (gate) return error; } }
        public int Count { get { lock (gate) return total; } }

        public void BeginWindow()
        {
            lock (gate)
            {
                if (!ready || error != null) throw new InvalidOperationException(error ?? "Receiver input is not ready.");
                reports.Clear();
                total = 0;
                recording = true;
            }
        }

        public List<byte[]> EndWindow()
        {
            lock (gate)
            {
                recording = false;
                if (error != null) throw new IOException(error);
                return new List<byte[]>(reports.Values);
            }
        }

        private void Run()
        {
            try
            {
                if (device.InputLength < 2 || device.InputLength > 4096)
                    throw new NotSupportedException("This interface has no supported input report size (2-4096 bytes).");
                using (SafeFileHandle handle = HidDevices.Open(device.Path, true))
                {
                    if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                    lock (gate) ready = true;
                    var buffer = new byte[device.InputLength];
                    while (!stopping.WaitOne(0))
                    {
                        int count = HeadsetMonitor.Read(handle, buffer, stopping);
                        if (count < 0) break;
                        if (count == 0) throw new IOException("The receiver closed its input stream.");
                        lock (gate)
                        {
                            if (!recording) continue;
                            if (++total > 20000)
                                throw new IOException("This interface is too busy to learn safely. Try another receiver interface.");
                            string key = Convert.ToBase64String(buffer, 0, count);
                            if (!reports.ContainsKey(key))
                            {
                                if (reports.Count >= 256)
                                    throw new IOException("Too many changing reports to learn safely. Try another receiver interface.");
                                var copy = new byte[count];
                                Array.Copy(buffer, copy, count);
                                reports.Add(key, copy);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (!(ex is Win32Exception || ex is IOException || ex is NotSupportedException || ex is UnauthorizedAccessException))
                    throw;
                if (!stopping.WaitOne(0))
                {
                    lock (gate) { error = ex.Message; recording = false; }
                    Log.Write("Discovery capture failed: " + ex.Message);
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stopping.Set();
            lock (gate) { recording = false; reports.Clear(); }
            if (worker.Join(3000)) stopping.Dispose();
            else Log.Write("Discovery reader did not stop in time; capture results cannot be saved.");
        }
    }
}
