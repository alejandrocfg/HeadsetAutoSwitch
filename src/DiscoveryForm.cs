using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace HeadsetAutoSwitch
{
    internal sealed class DiscoveryForm : Form
    {
        private readonly AppSettings original;
        private readonly ComboBox receiver = Selector();
        private readonly CheckBox showUnmatched = new CheckBox { Text = "Advanced: include devices not linked to audio", AutoSize = true };
        private readonly ComboBox onOutput = Selector();
        private readonly ComboBox offOutput = Selector();
        private readonly TextBox profileName = new TextBox { Dock = DockStyle.Fill, MaxLength = 64 };
        private readonly Label instruction = new Label { AutoSize = true, MaximumSize = new Size(690, 0) };
        private readonly Label activity = new Label { AutoSize = true, MaximumSize = new Size(690, 0) };
        private readonly Label step = new Label { AutoSize = true };
        private readonly Button next = new Button { Text = "Begin setup", AutoSize = true };
        private readonly Button locate = new Button { Text = "Scan with receiver unplugged", AutoSize = true };
        private readonly Button refresh = new Button { Text = "Refresh audio receivers", AutoSize = true };
        private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Maximum = 100 };
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 200 };
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly List<List<byte[]>[]> windows = new List<List<byte[]>[]>();
        private readonly Icon appIcon = Branding.LoadIcon(true);
        private HashSet<string> unplugged;
        private List<ReportCapture> captures = new List<ReportCapture>();
        private List<HidDevice> captureDevices = new List<HidDevice>();
        private List<LearnedProfile> candidates;
        private LearnedProfile candidate;
        private int phase = -1;
        private bool recording;
        private DateTime resumeAt;
        private bool failed;
        private readonly bool preview;

        public AppSettings Result { get; private set; }

        public DiscoveryForm(AppSettings settings, bool preview = false)
        {
            original = settings;
            this.preview = preview;
            Text = "Headset AutoSwitch - Discover a headset";
            Icon = appIcon;
            Font = new Font("Segoe UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(740, 670);
            MinimumSize = new Size(700, 650);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0,
                Padding = new Padding(18), AutoScroll = true };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(layout, new Label { Text = "Discover a headset", Font = new Font(Font.FontFamily, 18, FontStyle.Bold), AutoSize = true });
            Add(layout, new Label { AutoSize = true, MaximumSize = new Size(690, 0),
                Text = "Automatic switching is paused while this wizard is open. Only the receiver you choose is read; " +
                    "no commands are sent and no audio outputs are changed. Cancel keeps your existing configuration." });
            Add(layout, new Label { AutoSize = true, MaximumSize = new Size(690, 0),
                Text = "Only receivers linked to a Windows audio device are listed, once per physical device. All of its input channels are listened to together. " +
                    "To find a receiver, unplug it, click Scan, reconnect it, then click Find. Devices without HID power reports cannot be learned." });
            var findButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            findButtons.Controls.AddRange(new Control[] { locate, refresh });
            Add(layout, findButtons);
            Add(layout, showUnmatched);
            Add(layout, receiver);
            Add(layout, new Label { Text = "Headset name", AutoSize = true });
            Add(layout, profileName);
            Add(layout, new Label { Text = "Output when ON", AutoSize = true });
            Add(layout, onOutput);
            Add(layout, new Label { Text = "Output when OFF", AutoSize = true });
            Add(layout, offOutput);
            Add(layout, step);
            Add(layout, instruction);
            Add(layout, progress);
            Add(layout, activity);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            var restart = new Button { Text = "Start over", AutoSize = true };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { next, restart, cancel });
            Add(layout, buttons);
            Controls.Add(layout);
            CancelButton = cancel;
            next.Click += (sender, args) => Advance();
            restart.Click += (sender, args) => { Reset(); LoadDevices(); };
            refresh.Click += (sender, args) => Scan(false);
            showUnmatched.CheckedChanged += (sender, args) => { unplugged = null; Scan(false); };
            locate.Click += (sender, args) => Scan(true);
            receiver.SelectedIndexChanged += (sender, args) =>
            {
                var group = receiver.SelectedItem as ReceiverGroup;
                if (group != null)
                    profileName.Text = group.Interfaces[0].Product.Substring(0, Math.Min(group.Interfaces[0].Product.Length, 64));
            };
            timer.Tick += (sender, args) => TickCapture();
            Reset();
            LoadDevices();
            if (preview) activity.Text = "Discovery preview - no input capture or settings writes.";
            timer.Start();
        }

        private static ComboBox Selector()
        {
            return new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 1100 };
        }

        private static void Add(TableLayoutPanel layout, Control control)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Margin = new Padding(0, 0, 0, 9);
            layout.Controls.Add(control, 0, layout.RowCount++);
        }

        private void LoadDevices()
        {
            Scan(false);
            try
            {
                onOutput.Items.Clear();
                offOutput.Items.Clear();
                foreach (AudioEndpoint endpoint in AudioDevices.Enumerate())
                {
                    int on = onOutput.Items.Add(endpoint);
                    int off = offOutput.Items.Add(endpoint);
                    if (endpoint.Id == original.OnEndpointId) onOutput.SelectedIndex = on;
                    if (endpoint.Id == original.OffEndpointId) offOutput.SelectedIndex = off;
                }
            }
            catch (Exception ex) { Fail("Cannot list playback outputs: " + ex.Message); }
        }

        private void Scan(bool reconnect)
        {
            try
            {
                List<HidDevice> devices = HidDevices.Enumerate(true);
                List<ReceiverGroup> groups = ReceiverCatalog.Group(devices, ReceiverCatalog.AudioContainers(),
                    original.LearnedProfiles, showUnmatched.Checked, true);
                if (reconnect && unplugged == null)
                {
                    unplugged = new HashSet<string>(groups.ConvertAll(g => g.Id), StringComparer.OrdinalIgnoreCase);
                    receiver.Items.Clear();
                    locate.Text = "Find reconnected receiver";
                    activity.Text = "Now reconnect the USB receiver, wait a moment, then click Find reconnected receiver.";
                    return;
                }
                if (reconnect)
                {
                    groups.RemoveAll(g => unplugged.Contains(g.Id));
                    if (groups.Count == 0)
                    {
                        activity.Text = "No new audio receiver found. Wait and click Find again. If Windows cannot link it to audio, use the Advanced option.";
                        return;
                    }
                }
                unplugged = null;
                locate.Text = "Scan with receiver unplugged";
                receiver.Items.Clear();
                foreach (ReceiverGroup group in groups) receiver.Items.Add(group);
                activity.Text = groups.Count + (showUnmatched.Checked ? " receiver/device groups (Advanced: may include non-audio devices)." :
                    " audio receiver(s). Input channels are recorded together automatically.");
                if (groups.Count == 1 || (reconnect && groups.Count > 0)) receiver.SelectedIndex = 0;
                failed = false;
                next.Enabled = !preview;
            }
            catch (Exception ex) { Fail("Cannot scan HID devices: " + ex.Message); }
        }

        private void SetSelectorsEnabled(bool value)
        {
            receiver.Enabled = showUnmatched.Enabled = profileName.Enabled =
                onOutput.Enabled = offOutput.Enabled = locate.Enabled = refresh.Enabled = value;
        }

        private void Reset()
        {
            DisposeCaptures();
            recording = failed = false;
            phase = -1;
            candidate = null;
            candidates = null;
            windows.Clear();
            unplugged = null;
            locate.Text = "Scan with receiver unplugged";
            elapsed.Reset();
            progress.Value = 0;
            SetSelectorsEnabled(true);
            step.Text = "1. Choose the receiver and playback outputs";
            instruction.Text = "Keep the headset ON and ready; " +
                "we will record a quiet baseline, then prompt you through three off/on cycles (about 90 seconds) - just click Begin setup once and follow the on-screen messages. " +
                "All of the receiver's input channels are recorded automatically. " +
                "Do not touch volume, mute or other receiver controls during learning.";
            activity.Text = "";
            next.Text = "Begin setup";
            next.Enabled = !preview;
        }

        private void Advance()
        {
            try
            {
                if (preview || failed || recording) return;
                if (phase == -1)
                {
                    var group = receiver.SelectedItem as ReceiverGroup;
                    var on = onOutput.SelectedItem as AudioEndpoint;
                    var off = offOutput.SelectedItem as AudioEndpoint;
                    if (group == null) throw new InvalidOperationException("Choose your receiver.");
                    if (String.IsNullOrWhiteSpace(profileName.Text)) throw new InvalidOperationException("Enter a headset name.");
                    if (on == null || off == null || on.Id == off.Id) throw new InvalidOperationException("Choose two different playback outputs.");
                    List<HidDevice> learnable = group.Interfaces.FindAll(d => (d.UsagePage >= 0xFF00 || d.UsagePage == 0x000C) &&
                        d.InputLength >= 2 && d.InputLength <= 4096);
                    if (learnable.Count == 0) throw new InvalidOperationException("This receiver has no readable HID input channel that can be learned.");
                    if (original.LearnedProfiles != null && original.LearnedProfiles.Count >= 32 &&
                        !learnable.Exists(d => original.LearnedProfiles.Exists(p => String.Equals(p.ReceiverPath, d.Path, StringComparison.OrdinalIgnoreCase))))
                        throw new InvalidOperationException("The limit of 32 learned profiles has been reached.");
                    SetSelectorsEnabled(false);
                    captureDevices = learnable;
                    captures = learnable.ConvertAll(d => new ReportCapture(d));
                    phase = 0;
                    ShowStage();
                    return;
                }
                if (phase == 7)
                {
                    var profiles = original.LearnedProfiles == null ? new List<LearnedProfile>() :
                        new List<LearnedProfile>(original.LearnedProfiles);
                    profiles.RemoveAll(p => String.Equals(p.ReceiverPath, candidate.ReceiverPath, StringComparison.OrdinalIgnoreCase));
                    profiles.Add(candidate);
                    string onId = ((AudioEndpoint)onOutput.SelectedItem).Id, offId = ((AudioEndpoint)offOutput.SelectedItem).Id;
                    string chargingId = original.ChargingEndpointId == onId || original.ChargingEndpointId == offId ? "" : original.ChargingEndpointId;
                    Result = new AppSettings { Enabled = false, ReceiverPath = candidate.ReceiverPath, LearnedProfiles = profiles,
                        OnEndpointId = onId, OffEndpointId = offId, ChargingEndpointId = chargingId };
                    string error = Result.Validate();
                    if (error != null) throw new InvalidOperationException(error);
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
            }
            catch (Exception ex)
            {
                if (phase == -1)
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else Fail(ex.Message);
            }
        }

        private void StartWindow()
        {
            BeginWindows();
            recording = true;
            elapsed.Restart();
            instruction.Text = phase == 0 ? "Keep the headset ON and leave all controls untouched while we record background reports." :
                "Turn the headset " + (phase % 2 == 1 ? "OFF" : "ON") + " NOW. Do not touch any other controls.";
            if (phase > 0) System.Media.SystemSounds.Asterisk.Play();
        }

        private void ShowStage()
        {
            string[] names = { "Quiet baseline (headset ON)", "First OFF event", "First ON event",
                "Second OFF event", "Second ON event", "Verify OFF", "Verify ON" };
            step.Text = (phase + 2) + ". " + names[phase];
            resumeAt = DateTime.UtcNow.AddSeconds(phase == 0 ? 1 : 3);
            instruction.Text = phase == 0
                ? "Make sure the headset is ON and ready. A quiet baseline starts in a moment - leave it alone for 8 seconds."
                : "Get ready: in a few seconds you will be asked to turn the headset " + (phase % 2 == 1 ? "OFF" : "ON") +
                    ". Setup continues automatically; there is nothing to click.";
            next.Text = "Setup in progress...";
            next.Enabled = false;
            progress.Value = 0;
            activity.Text = AnyReady() ? "Receiver input ready. Nothing is saved yet." : "Opening receiver for passive input...";
        }

        private bool AnyReady()
        {
            return captures.Exists(c => c != null && c.Ready);
        }

        private int TotalCount()
        {
            int sum = 0;
            foreach (ReportCapture c in captures) if (c != null) sum += c.Count;
            return sum;
        }

        private void BeginWindows()
        {
            foreach (ReportCapture c in captures) if (c != null && c.Ready) c.BeginWindow();
        }

        private void DisposeCaptures()
        {
            foreach (ReportCapture c in captures) if (c != null) c.Dispose();
            captures = new List<ReportCapture>();
            captureDevices = new List<HidDevice>();
        }

        // Channels that fail (for example access denied) are dropped; discovery fails only if none remain.
        private void PruneFailedCaptures()
        {
            string firstError = null;
            for (int i = 0; i < captures.Count; i++)
            {
                if (captures[i] == null || captures[i].Error == null) continue;
                if (firstError == null) firstError = captures[i].Error;
                Log.Write("Discovery dropped " + captureDevices[i].Description + ": " + captures[i].Error);
                if (candidates != null)
                    candidates.RemoveAll(p => p.ReceiverPath == captureDevices[i].Path);
                captures[i].Dispose();
                captures[i] = null;
            }
            if (firstError != null && !captures.Exists(c => c != null))
                throw new InvalidOperationException("Receiver input failed: " + firstError);
        }

        private void TickCapture()
        {
            if (captures.Count == 0 || failed) return;
            try { PruneFailedCaptures(); }
            catch (Exception ex) { Fail(ex.Message); return; }
            if (!recording)
            {
                if (phase >= 0 && phase < 7 && AnyReady() && DateTime.UtcNow >= resumeAt) StartWindow();
                return;
            }
            double seconds = phase == 0 ? 8 : 12;
            progress.Value = Math.Min(100, (int)(elapsed.Elapsed.TotalSeconds / seconds * 100));
            activity.Text = Math.Max(0, (int)Math.Ceiling(seconds - elapsed.Elapsed.TotalSeconds)) +
                " seconds remaining; " + TotalCount() + " reports received. Audio switching remains paused.";
            if (elapsed.Elapsed.TotalSeconds < seconds) return;
            try
            {
                recording = false;
                var reports = new List<byte[]>[captures.Count];
                int received = 0;
                for (int i = 0; i < captures.Count; i++)
                {
                    if (captures[i] == null || !captures[i].Ready) continue;
                    reports[i] = captures[i].EndWindow();
                    received += reports[i].Count;
                }
                PruneFailedCaptures();
                if (phase > 0 && received == 0)
                    throw new InvalidOperationException("No HID reports arrived for this power change. " +
                        "A device that sends no accessible HID power events cannot be learned.");
                windows.Add(reports);
                if (phase == 4)
                {
                    candidates = new List<LearnedProfile>();
                    for (int i = 0; i < captures.Count; i++)
                    {
                        bool complete = captures[i] != null;
                        for (int w = 0; w < 5 && complete; w++) complete = windows[w][i] != null;
                        if (complete)
                        {
                            try
                            {
                                candidates.Add(ProfileLearner.Train(captureDevices[i], profileName.Text, windows[0][i],
                                    windows[1][i], windows[2][i], windows[3][i], windows[4][i]));
                                continue;
                            }
                            catch (InvalidOperationException ex)
                            {
                                Log.Write("Discovery training " + captureDevices[i].Description + ": " + ex.Message);
                            }
                        }
                        if (captures[i] != null) { captures[i].Dispose(); captures[i] = null; }
                    }
                    if (candidates.Count == 0)
                        throw new InvalidOperationException("No reliable, repeatable on/off signal was found on any of this receiver's channels. " +
                            "Devices with changing/encrypted reports or no HID power events cannot be learned.");
                }
                if (phase >= 5)
                {
                    PowerState expected = phase == 5 ? PowerState.Off : PowerState.On;
                    for (int i = 0; i < captures.Count; i++)
                    {
                        if (captures[i] == null) continue;
                        LearnedProfile profile = candidates.Find(p => p.ReceiverPath == captureDevices[i].Path);
                        try { ProfileLearner.Verify(profile, reports[i] ?? new List<byte[]>(), expected); }
                        catch (InvalidOperationException)
                        {
                            candidates.Remove(profile);
                            captures[i].Dispose();
                            captures[i] = null;
                        }
                    }
                    if (candidates.Count == 0)
                        throw new InvalidOperationException("The learned signals did not repeat in the verification cycle. " +
                            "Nothing has been saved. Retry setup.");
                }
                if (phase == 6)
                {
                    candidate = ProfileLearner.Best(candidates);
                    DisposeCaptures();
                    FinishInstructions("Learned signals repeated in a separate third off/on cycle. " +
                        "This is a user-learned profile, not manufacturer-verified support. Changing/encrypted report formats are not generalized.");
                    return;
                }
                phase++;
                ShowStage();
            }
            catch (Exception ex) { Fail(ex.Message); }
        }

        private void FinishInstructions(string explanation)
        {
            phase = 7;
            step.Text = "Ready to add " + profileName.Text.Trim();
            instruction.Text = explanation + "\n\nAdd saves this receiver and your two outputs, with automatic switching OFF. " +
                "Then enable switching in Settings when ready. Login startup is unchanged. Power will remain unknown until the next event.";
            progress.Value = 100;
            activity.Text = "No audio changes have been made. Cancel still discards this setup.";
            next.Text = "Add headset";
            next.Enabled = true;
        }

        private void Fail(string message)
        {
            DisposeCaptures();
            recording = false;
            failed = true;
            next.Enabled = false;
            activity.Text = message + "\nNothing has been saved. Click Start over to retry, or Cancel.";
            Log.Write("Discovery: " + message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Stop();
                timer.Dispose();
                DisposeCaptures();
                windows.Clear();
                candidate = null;
            }
            base.Dispose(disposing);
            if (disposing) appIcon.Dispose();
        }
    }
}
