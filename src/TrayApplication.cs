using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace HeadsetAutoSwitch
{
    internal sealed class TrayApplication : ApplicationContext
    {
        private readonly SettingsStore store = new SettingsStore(SettingsStore.DataDirectory);
        private readonly NotifyIcon tray;
        private readonly Icon enabledIcon = Branding.LoadIcon(true, SystemInformation.SmallIconSize.Width);
        private readonly Icon disabledIcon = Branding.LoadIcon(false, SystemInformation.SmallIconSize.Width);
        private readonly ToolStripMenuItem toggle;
        private readonly ToolStripMenuItem statusItem;
        private readonly SynchronizationContext ui;
        private readonly Control dispatcher;
        private readonly bool smokeTest;
        private readonly System.Windows.Forms.Timer retry = new System.Windows.Forms.Timer {         Interval = 2000 };
        private readonly System.Windows.Forms.Timer smokeTimer;
        private AppSettings settings;
        private SettingsForm form;
        private HeadsetMonitor monitor;
        private int generation;
        private bool exiting;
        private bool discovering;
        private PowerState state = PowerState.Unknown;
        private string appliedKey;
        private string currentStatus = "Disabled - no monitoring or audio changes.";
        private string lastSwitchError;

        public TrayApplication(bool startInTray, bool smokeTest)
        {
            Log.Write("Loaded " + Protocols.DefaultCount + " default learned profiles from config\\learned-profiles.json.");
            this.smokeTest = smokeTest;
            dispatcher = new Control();
            dispatcher.CreateControl();
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            string loadError = null;
            try { settings = smokeTest ? new AppSettings() : store.Load(); }
            catch (Exception ex)
            {
                settings = new AppSettings();
                loadError = "Settings could not be loaded. Switching is disabled. The original file is unchanged until you change an option.\n\n" + ex.Message;
                Log.Write(loadError);
            }
            statusItem = new ToolStripMenuItem { Enabled = false };
            toggle = new ToolStripMenuItem();
            toggle.Click += (sender, args) => Toggle();
            var menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Settings...", null, (sender, args) => OpenSettings());
            menu.Items.Add("Discover / add a headset...", null, (sender, args) => { OpenSettings(); form.ShowDiscovery(); });
            menu.Items.Add(toggle);
            menu.Items.Add("Open diagnostic log", null, (sender, args) => OpenLog());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (sender, args) => ExitThread());
            tray = new NotifyIcon { Text = "Headset AutoSwitch", Icon = disabledIcon, ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (sender, args) => OpenSettings();
            retry.Tick += (sender, args) => ApplyState();
            retry.Start();
            ApplySettings(settings);
            if (!startInTray || loadError != null || smokeTest) OpenSettings();
            if (loadError != null) MessageBox.Show(form, loadError, "Headset AutoSwitch", MessageBoxButtons.OK, MessageBoxIcon.Error);
            if (smokeTest)
            {
                smokeTimer = new System.Windows.Forms.Timer { Interval = 5000 };
                smokeTimer.Tick += (sender, args) => ExitThread();
                smokeTimer.Start();
            }
        }

        private void OpenSettings()
        {
            if (form == null || form.IsDisposed)
            {
                form = new SettingsForm(settings, Application.ExecutablePath, Save, smokeTest, Discover);
                form.FormClosed += (sender, args) => { form = null; };
            }
            form.UpdateStatus(currentStatus, settings.Enabled);
            form.Show();
            form.WindowState = FormWindowState.Normal;
            form.Activate();
        }

        private void Save(AppSettings next, bool startAtLogin)
        {
            if (smokeTest || discovering) return;
            bool previousStartup = StartupRegistration.IsEnabled(Application.ExecutablePath);
            if (previousStartup != startAtLogin)
                StartupRegistration.Set(startAtLogin, Application.ExecutablePath);
            try { store.Save(next); }
            catch (Exception saveError)
            {
                if (previousStartup != startAtLogin)
                {
                    try { StartupRegistration.Set(previousStartup, Application.ExecutablePath); }
                    catch (Exception rollbackError)
                    {
                        throw new IOException("Settings could not be saved and Windows login startup could not be restored. " +
                            saveError.Message + " Startup: " + rollbackError.Message, saveError);
                    }
                }
                throw;
            }
            ApplySettings(next);
        }

        private void Toggle()
        {
            if (smokeTest || discovering) return;
            var next = new AppSettings { Enabled = !settings.Enabled, ReceiverPath = settings.ReceiverPath,
                OnEndpointId = settings.OnEndpointId, OffEndpointId = settings.OffEndpointId,
                ChargingEndpointId = settings.ChargingEndpointId, LearnedProfiles = settings.LearnedProfiles };
            string error = next.Validate();
            if (error != null)
            {
                OpenSettings();
                MessageBox.Show(form, error, "Headset AutoSwitch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { store.Save(next); ApplySettings(next); }
            catch (Exception ex)
            {
                Log.Write("Cannot toggle switching: " + ex);
                MessageBox.Show(ex.Message, "Cannot change switching", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private AppSettings Discover(IWin32Window owner)
        {
            if (smokeTest || discovering) return null;
            discovering = true;
            try
            {
                generation++;
                if (monitor != null) { monitor.Dispose(); monitor = null; }
                state = PowerState.Unknown; appliedKey = null;
                SetStatus("Discovery open - automatic switching paused. Audio outputs are unchanged.", false);
                using (var wizard = new DiscoveryForm(settings))
                {
                    if (wizard.ShowDialog(owner) != DialogResult.OK) return null;
                    store.Save(wizard.Result);
                    settings = wizard.Result;
                    Log.Write("Added receiver via discovery; automatic switching left disabled.");
                    return settings;
                }
            }
            finally
            {
                discovering = false;
                ApplySettings(settings);
            }
        }

        private void ApplySettings(AppSettings next)
        {
            generation++;
            if (monitor != null) { monitor.Dispose(); monitor = null; }
            settings = next;
            state = PowerState.Unknown; appliedKey = null;
            lastSwitchError = null;
            if (!settings.Enabled || smokeTest)
            {
                SetStatus(smokeTest ? "UI smoke test - monitoring, switching and settings writes disabled." : "Disabled - no monitoring or audio changes.", false);
                return;
            }
            SetStatus("Enabled - waiting for receiver; power unknown.", false);
            int current = generation;
            monitor = new HeadsetMonitor(settings.ReceiverPath, update =>
                ui.Post(ignored =>
                {
                    if (exiting || generation != current || !settings.Enabled) return;
                    state = update.State;
                    if (state == PowerState.Unknown && appliedKey != "charging") { appliedKey = null; lastSwitchError = null; }
                    SetStatus(update.Message, update.Error);
                    ApplyState();
                }, null), settings.LearnedProfiles);
        }

        private void ApplyState()
        {
            if (exiting || smokeTest || discovering || !settings.Enabled) return;
            OutputChoice choice;
            try
            {
                List<string> active = String.IsNullOrEmpty(settings.ChargingEndpointId) ? null :
                    AudioDevices.Enumerate().ConvertAll(endpoint => endpoint.Id);
                choice = OutputPolicy.Choose(state, settings, active);
            }
            catch (Exception ex)
            {
                Log.Write("Cannot check USB charging output: " + ex.Message);
                choice = OutputPolicy.Choose(state, settings, null);
            }
            if (choice == null) { appliedKey = null; return; }
            if (choice.Key == appliedKey) return;
            string id = choice.EndpointId;
            try
            {
                AudioDevices.SetDefault(id);
                appliedKey = choice.Key;
                lastSwitchError = null;
                string message = choice.Key == "charging" ? "Headset charging over USB - charging output applied." :
                    "Headset " + choice.Key + " - selected output applied.";
                Log.Write(message + " Endpoint: " + id);
                SetStatus(message, false);
            }
            catch (Exception ex)
            {
                string error = "Output switch failed (will retry): " + ex.Message;
                SetStatus(error, false);
                if (error != lastSwitchError)
                {
                    lastSwitchError = error;
                    Log.Write(error);
                    tray.ShowBalloonTip(5000, "Headset AutoSwitch", error, ToolTipIcon.Error);
                }
            }
        }

        private void SetStatus(string message, bool notifyError)
        {
            currentStatus = message;
            statusItem.Text = message;
            toggle.Text = settings.Enabled ? "Turn switching off" : "Turn switching on";
            toggle.Enabled = !smokeTest && !discovering;
            tray.Text = "Headset AutoSwitch - " + (discovering ? "discovery paused" : !settings.Enabled ? "disabled" :
                state == PowerState.Unknown ? "power unknown" : state == PowerState.On ? "on" : "off");
            tray.Icon = settings.Enabled && !discovering ? enabledIcon : disabledIcon;
            if (form != null && !form.IsDisposed) form.UpdateStatus(message + (Log.Failure == null ? "" : "\n" + Log.Failure), settings.Enabled);
            if (notifyError && currentStatus != lastSwitchError)
            {
                lastSwitchError = currentStatus;
                tray.ShowBalloonTip(5000, "Headset AutoSwitch", message, ToolTipIcon.Warning);
            }
        }

        private void OpenLog()
        {
            try
            {
                Log.Write("Diagnostic log opened.");
                if (Log.Failure != null) throw new IOException(Log.Failure);
                System.Diagnostics.Process.Start("notepad.exe", "\"" + Log.FilePath + "\"");
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Cannot open log", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        protected override void ExitThreadCore()
        {
            exiting = true;
            generation++;
            retry.Stop();
            retry.Dispose();
            if (smokeTimer != null) smokeTimer.Dispose();
            if (monitor != null) monitor.Dispose();
            if (form != null) form.Dispose();
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            enabledIcon.Dispose();
            disabledIcon.Dispose();
            dispatcher.Dispose();
            base.ExitThreadCore();
        }
    }
}
