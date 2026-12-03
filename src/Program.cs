using System;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace HeadsetAutoSwitch
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--diagnostics") return Diagnostics(args[1]);
            bool smoke = args.Length == 1 && args[0] == "--smoke-test";
            bool tray = args.Length == 1 && args[0] == "--tray";
            if (args.Length > 0 && !smoke && !tray)
            {
                MessageBox.Show("Usage: HeadsetAutoSwitch.exe [--tray | --smoke-test | --diagnostics <output-file>]");
                return 2;
            }
            string user = WindowsIdentity.GetCurrent().User.Value;
            bool created;
            using (var mutex = new Mutex(true, @"Local\HeadsetAutoSwitch-" + user, out created))
            {
                if (!created)
                {
                    MessageBox.Show("Headset AutoSwitch is already running. Open Settings from its tray icon.", "Headset AutoSwitch");
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                try
                {
                    Application.Run(new TrayApplication(tray, smoke));
                    return 0;
                }
                catch (Exception ex)
                {
                    Log.Write("Fatal error: " + ex);
                    Exception error = ex;
                    while (error is TypeInitializationException && error.InnerException != null) error = error.InnerException;
                    MessageBox.Show("Headset AutoSwitch must close: " + error.Message + "\n\nLog: " + Log.FilePath,
                        "Headset AutoSwitch", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static int Diagnostics(string output)
        {
            try
            {
                using (var writer = new StreamWriter(output))
                {
                    writer.WriteLine("Read-only diagnostics - no HID input opened; no settings, startup or audio defaults changed.");
                    AudioDevices.ProbeSwitchingApi();
                    writer.WriteLine("Windows output switching COM interface: available (not invoked).");
                    writer.WriteLine("Playback endpoints:");
                    foreach (AudioEndpoint endpoint in AudioDevices.Enumerate())
                        writer.WriteLine(endpoint.Name + "\n  " + endpoint.Id);
                    for (int role = 0; role < 3; role++)
                    {
                        try { writer.WriteLine("Default role " + role + ": " + AudioDevices.DefaultId(role)); }
                        catch (System.Runtime.InteropServices.COMException ex) { writer.WriteLine("Default role " + role + ": unavailable (" + ex.Message + ")"); }
                    }
                    writer.WriteLine("Logitech vendor HID interfaces:");
                    foreach (HidDevice device in HidDevices.Enumerate()) writer.WriteLine(device + "\n  " + device.Path);
                }
                return 0;
            }
            catch (Exception ex)
            {
                Log.Write("Diagnostics failed: " + ex);
                return 1;
            }
        }
    }
}
