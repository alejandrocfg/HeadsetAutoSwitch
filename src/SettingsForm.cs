using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HeadsetAutoSwitch
{
    internal sealed class SettingsForm : Form
    {
        private readonly ComboBox receiver = Selector();
        private readonly ComboBox onOutput = Selector();
        private readonly ComboBox offOutput = Selector();
        private readonly ComboBox chargingOutput = Selector();
        private readonly CheckBox enabled = new CheckBox { Text = "Enable automatic switching", AutoSize = true };
        private readonly CheckBox startup = new CheckBox { Text = "Start at Windows login (current user)", AutoSize = true };
        private readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(700, 0) };
        private readonly Label deviceIds = new Label { AutoSize = true, MaximumSize = new Size(700, 0), ForeColor = SystemColors.GrayText };
        private readonly Label saveStatus = new Label { Text = "Changes are saved automatically.", AutoSize = true, MaximumSize = new Size(700, 0) };
        private readonly Action<AppSettings, bool> save;
        private readonly Func<IWin32Window, AppSettings> discover;
        private readonly Func<List<HidDevice>> enumerateReceivers;
        private readonly Func<List<AudioEndpoint>> enumerateOutputs;
        private AppSettings saved;
        private readonly string executable;
        private bool refreshing;
        private bool saving;
        private bool savedStartup;
        private readonly bool readOnly;
        private readonly Icon appIcon = Branding.LoadIcon(true);
        private readonly Image brandMark = Branding.LoadMark();

        private sealed class Choice
        {
            public string Id, Label;
            public bool Allowed = true;
            public override string ToString() { return Label; }
        }

        public SettingsForm(AppSettings settings, string executable, Action<AppSettings, bool> save, bool readOnly,
            Func<IWin32Window, AppSettings> discover, Func<List<HidDevice>> enumerateReceivers = null,
            Func<List<AudioEndpoint>> enumerateOutputs = null)
        {
            this.saved = settings;
            this.executable = executable;
            this.save = save;
            this.discover = discover;
            this.enumerateReceivers = enumerateReceivers ?? (() => HidDevices.Enumerate(true));
            this.enumerateOutputs = enumerateOutputs ?? AudioDevices.Enumerate;
            this.readOnly = readOnly;
            Text = "Headset AutoSwitch - Settings";
            Icon = appIcon;
            Font = new Font("Segoe UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(760, 680);
            MinimumSize = new Size(700, 700);
            StartPosition = FormStartPosition.CenterScreen;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 0, AutoScroll = true };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var header = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(new PictureBox { Image = brandMark, SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(60, 60), Margin = new Padding(0, 0, 12, 0), AccessibleName = "Headset and toggle switch logo" }, 0, 0);
            var wordmark = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Margin = new Padding(0, 3, 0, 0) };
            wordmark.Controls.Add(new Label { Text = "Headset AutoSwitch", Font = new Font("Segoe UI", 18F, FontStyle.Bold),
                ForeColor = Color.FromArgb(18, 30, 48), AutoSize = true, Margin = new Padding(0) });
            wordmark.Controls.Add(new Label { Text = "Your headset. The right output.", AutoSize = true,
                ForeColor = SystemColors.GrayText, Margin = new Padding(2, 1, 0, 0) });
            header.Controls.Add(wordmark, 1, 0);
            Add(layout, header);
            Add(layout, status);
            Add(layout, new Label { Text = "Headset / receiver (default or user-learned profile)", AutoSize = true });
            Add(layout, receiver);
            var discovery = new Button { Text = "Discover / add a headset...", AutoSize = true, Enabled = !readOnly };
            discovery.Click += (sender, args) => ShowDiscovery();
            Add(layout, discovery);
            Add(layout, new Label { Text = "Playback output when headset is ON", AutoSize = true });
            Add(layout, onOutput);
            Add(layout, new Label { Text = "Playback output when headset is OFF", AutoSize = true });
            Add(layout, offOutput);
            Add(layout, new Label { Text = "Playback output when headset is charging over USB (optional)", AutoSize = true });
            Add(layout, chargingOutput);
            Add(layout, new Label { AutoSize = true, MaximumSize = new Size(700, 0), ForeColor = SystemColors.GrayText,
                Text = "Plug the headset in by USB, click Refresh devices, then pick its wired output here. While that output is active it takes priority." });
            Add(layout, deviceIds);
            Add(layout, enabled);
            Add(layout, startup);
            Add(layout, saveStatus);
            Add(layout, new Label { AutoSize = true, MaximumSize = new Size(700, 0),
                Text = "Power is unknown until a valid headset event arrives. No output is changed on startup, reconnect or receiver removal. " +
                    "Switching changes all Windows default playback roles, including communications. Apps pinned to a specific output may ignore it." });
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            var refresh = new Button { Text = "Refresh devices", AutoSize = true };
            var close = new Button { Text = "Close to tray", AutoSize = true };
            buttons.Controls.AddRange(new Control[] { refresh, close });
            Add(layout, buttons);
            Controls.Add(layout);
            refresh.Click += (sender, args) => RefreshDevices();
            close.Click += (sender, args) => Close();
            enabled.Checked = settings.Enabled;
            receiver.Enabled = onOutput.Enabled = offOutput.Enabled = chargingOutput.Enabled = enabled.Enabled = startup.Enabled = !readOnly;
            RefreshDevices();
            receiver.SelectedIndexChanged += (sender, args) => SaveSettings();
            onOutput.SelectedIndexChanged += (sender, args) => SaveSettings();
            offOutput.SelectedIndexChanged += (sender, args) => SaveSettings();
            chargingOutput.SelectedIndexChanged += (sender, args) => SaveSettings();
            enabled.CheckedChanged += (sender, args) => SaveSettings();
            startup.CheckedChanged += (sender, args) => SaveSettings();
        }

        private static ComboBox Selector()
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, DropDownWidth = 1000 };
        }

        private static void Add(TableLayoutPanel layout, Control control)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Margin = new Padding(0, 0, 0, 9);
            layout.Controls.Add(control, 0, layout.RowCount++);
        }

        private static string SelectedId(ComboBox selector)
        {
            var choice = selector.SelectedItem as Choice;
            return choice == null ? "" : choice.Id;
        }

        private static void Populate(ComboBox selector, List<Choice> choices, string selected, string missingLabel)
        {
            if (!String.IsNullOrEmpty(selected) && !choices.Exists(c => c.Id == selected))
                choices.Add(new Choice { Id = selected, Label = missingLabel });
            selector.Items.Clear();
            foreach (Choice choice in choices)
            {
                int index = selector.Items.Add(choice);
                if (choice.Id == selected) selector.SelectedIndex = index;
            }
        }

        private void RefreshDevices(bool useSaved = false)
        {
            string receiverId = useSaved || receiver.Items.Count == 0 ? saved.ReceiverPath : SelectedId(receiver);
            string onId = useSaved || onOutput.Items.Count == 0 ? saved.OnEndpointId : SelectedId(onOutput);
            string offId = useSaved || offOutput.Items.Count == 0 ? saved.OffEndpointId : SelectedId(offOutput);
            string chargingId = useSaved || chargingOutput.Items.Count == 0 ? saved.ChargingEndpointId : SelectedId(chargingOutput);
            try
            {
                List<HidDevice> devices = enumerateReceivers();
                List<AudioEndpoint> endpoints = enumerateOutputs();
                // Only configured power interfaces belong in the everyday receiver selector.
                devices.RemoveAll(d => Protocols.Find(d, saved.LearnedProfiles) == null);
                devices.Sort((a, b) => (Protocols.Find(b, saved.LearnedProfiles) != null).CompareTo(
                    Protocols.Find(a, saved.LearnedProfiles) != null));
                var receivers = devices.ConvertAll(d =>
                {
                    IHeadsetProtocol protocol = Protocols.Find(d, saved.LearnedProfiles);
                    return new Choice { Id = d.Path, Label = d.Description + " - " +
                        (protocol == null ? "not configured (use discovery)" : protocol.Name), Allowed = protocol != null };
                });
                var outputs = endpoints.ConvertAll(d => new Choice { Id = d.Id, Label = d.Name });
                refreshing = true;
                Populate(receiver, receivers, receiverId, "Saved receiver (disconnected) - waiting for reconnect");
                Populate(onOutput, new List<Choice>(outputs), onId, "Saved ON output (unavailable)");
                Populate(offOutput, new List<Choice>(outputs), offId, "Saved OFF output (unavailable)");
                var chargingChoices = new List<Choice> { new Choice { Id = "", Label = "Not used" } };
                chargingChoices.AddRange(outputs);
                Populate(chargingOutput, chargingChoices, chargingId ?? "", "Saved charging output (unplugged)");
                startup.Checked = savedStartup = StartupRegistration.IsEnabled(executable);
            }
            catch (Exception ex)
            {
                Log.Write("Device refresh failed: " + ex);
                MessageBox.Show(this, "Cannot refresh devices: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { refreshing = false; ShowIds(); }
        }

        private void ShowIds()
        {
            if (!refreshing)
                deviceIds.Text = "ON ID: " + SelectedId(onOutput) + Environment.NewLine + "OFF ID: " + SelectedId(offOutput) +
                    Environment.NewLine + "Charging ID: " + SelectedId(chargingOutput);
        }

        private void SaveSettings()
        {
            if (readOnly || refreshing || saving) return;
            ShowIds();
            var choice = receiver.SelectedItem as Choice;
            var settings = new AppSettings { Enabled = enabled.Checked, ReceiverPath = SelectedId(receiver),
                OnEndpointId = SelectedId(onOutput), OffEndpointId = SelectedId(offOutput),
                ChargingEndpointId = SelectedId(chargingOutput), LearnedProfiles = saved.LearnedProfiles };
            string error = settings.Validate();
            if (settings.Enabled && choice != null && !choice.Allowed)
                error = "This receiver has no profile. Use Discover / add a headset, or choose an added receiver.";
            if (error != null) { RestoreSelections(error); return; }
            saving = true;
            try
            {
                save(settings, startup.Checked);
                saved = settings;
                savedStartup = startup.Checked;
                saveStatus.ForeColor = SystemColors.ControlText;
                saveStatus.Text = "Changes are saved automatically.";
            }
            catch (Exception ex)
            {
                Log.Write("Settings save failed: " + ex);
                RestoreSelections("Could not save changes: " + ex.Message);
            }
            finally { saving = false; }
        }

        private void RestoreSelections(string error)
        {
            refreshing = true;
            try
            {
                SelectId(receiver, saved.ReceiverPath);
                SelectId(onOutput, saved.OnEndpointId);
                SelectId(offOutput, saved.OffEndpointId);
                SelectId(chargingOutput, saved.ChargingEndpointId ?? "");
                enabled.Checked = saved.Enabled;
                startup.Checked = savedStartup;
            }
            finally { refreshing = false; ShowIds(); }
            saveStatus.ForeColor = Color.Firebrick;
            saveStatus.Text = error + " Selection restored to the last saved settings.";
        }

        private static void SelectId(ComboBox selector, string id)
        {
            selector.SelectedIndex = -1;
            for (int i = 0; i < selector.Items.Count; i++)
                if (((Choice)selector.Items[i]).Id == id) { selector.SelectedIndex = i; break; }
        }

        public void ShowDiscovery()
        {
            if (readOnly) return;
            try
            {
                AppSettings result = discover(this);
                if (result == null) return;
                saved = result;
                refreshing = true;
                try
                {
                    enabled.Checked = result.Enabled;
                    RefreshDevices(true);
                }
                finally { refreshing = false; }
                saveStatus.ForeColor = SystemColors.ControlText;
                saveStatus.Text = "Changes are saved automatically.";
            }
            catch (Exception ex)
            {
                Log.Write("Cannot add headset: " + ex);
                MessageBox.Show(this, "Cannot add headset: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void UpdateStatus(string message, bool isEnabled)
        {
            status.Text = message;
            if (saving || refreshing) return;
            refreshing = true;
            try
            {
                saved.Enabled = isEnabled;
                enabled.Checked = isEnabled;
            }
            finally { refreshing = false; }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { appIcon.Dispose(); brandMark.Dispose(); }
        }
    }
}
