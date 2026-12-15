using System;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Threading;
using System.Collections.Generic;
using System.Windows.Forms;

namespace HeadsetAutoSwitch
{
    internal static class Tests
    {
        private static int assertions;

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception("FAIL: " + message);
            assertions++;
        }

        private static void Expect<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { assertions++; return; }
            throw new Exception("FAIL: " + message);
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--receiver-diagnostics")
            {
                var devices = HidDevices.Enumerate(true);
                var audio = ReceiverCatalog.AudioContainers();
                Console.WriteLine("Raw candidate HID interfaces: " + devices.Count);
                Console.WriteLine("Present audio device containers: " + audio.Count);
                foreach (ReceiverGroup group in ReceiverCatalog.Group(devices, audio, null))
                {
                    Console.WriteLine("Audio receiver: " + group.Name + " (" + group.Id + ")");
                    foreach (HidDevice device in group.Interfaces) Console.WriteLine("  " + device.Description);
                }
                return 0;
            }
            if (args.Length == 1 && args[0] == "--discovery-smoke-test")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new DiscoveryForm(new AppSettings(), true))
                using (var timer = new System.Windows.Forms.Timer { Interval = 5000 })
                {
                    timer.Tick += (sender, eventArgs) => form.Close();
                    timer.Start();
                    Application.Run(form);
                }
                return 0;
            }
            try
            {
                Console.WriteLine("Testing report decoding...");
                ProtocolTests();
                Console.WriteLine("Testing bundled defaults and user overrides...");
                DefaultProfileTests();
                Console.WriteLine("Testing separate default JSON...");
                ExternalDefaultFileTests();
                Console.WriteLine("Testing settings persistence...");
                SettingsTests();
                Console.WriteLine("Testing instant-save settings...");
                InstantSaveTests();
                Console.WriteLine("Testing native read cancellation...");
                ReadCancellationTests();
                Console.WriteLine("Testing embedded branding...");
                BrandingTests();
                Console.WriteLine("Testing guided profile learning...");
                LearningTests();
                Console.WriteLine("Testing audio receiver filtering...");
                ReceiverFilteringTests();
                Console.WriteLine("PASS: " + assertions + " assertions (protocol, persistence, native reads, branding, learning, receiver filtering).");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        private static void ReceiverFilteringTests()
        {
            Guid headset = Guid.NewGuid(), mouse = Guid.NewGuid(), second = Guid.NewGuid();
            var good = new HidDevice { Path = "receiver&mi_05#power", Product = "A20 X", VendorId = 0x046D,
                ProductId = 0x0B35, UsagePage = 0xFFA0, Usage = 1, ContainerId = headset };
            var sibling = new HidDevice { Path = "receiver&mi_05#other", Product = "A20 X", VendorId = 0x046D,
                ProductId = 0x0B35, UsagePage = 0xFF13, Usage = 1, ContainerId = headset };
            var unrelated = new HidDevice { Path = "mouse", Product = "USB receiver", ContainerId = mouse };
            var audio = new HashSet<Guid> { headset, second };
            var devices = new List<HidDevice> { sibling, unrelated, good };
            var knownProfile = new List<LearnedProfile> { new LearnedProfile { ReceiverPath = good.Path, VendorId = 0x046D, ProductId = 0x0B35, UsagePage = 0xFFA0, Usage = 1 } };
            var groups = ReceiverCatalog.Group(devices, audio, knownProfile);
            Assert(groups.Count == 1, "non-audio receiver hidden");
            Assert(groups[0].Interfaces.Count == 1 && groups[0].Interfaces[0] == good,
                "known headset selects only verified power interface");
            Assert(ReceiverCatalog.Group(devices, new HashSet<Guid>(), knownProfile).Count == 1,
                "verified protocol retained when Windows audio association missing");
            Assert(ReceiverCatalog.Group(devices, audio, knownProfile, true).Count == 2,
                "advanced mode includes unmatched devices");
            var first = new HidDevice { Path = "new#one", Product = "Same headset", ContainerId = second };
            var other = new HidDevice { Path = "new#two", Product = "Same headset", ContainerId = second };
            devices = new List<HidDevice> { first, other };
            groups = ReceiverCatalog.Group(devices, audio, null);
            Assert(groups.Count == 1 && groups[0].Interfaces.Count == 2, "unknown audio receiver grouped without guessing power collection");
            var separate = new HidDevice { Path = "separate", Product = "Same headset", ContainerId = headset };
            devices.Add(separate);
            groups = ReceiverCatalog.Group(devices, audio, null);
            Assert(groups.Count == 2 && groups[0].Name != groups[1].Name, "same model separate physical receivers remain distinct");
            var notAudio = new HidDevice { Path = "fake", Product = "Gaming Headset Audio" };
            Assert(ReceiverCatalog.Group(new List<HidDevice> { notAudio }, audio, null).Count == 0,
                "product name alone never establishes audio association");
            Guid computer = new Guid("00000000-0000-0000-ffff-ffffffffffff");
            notAudio.ContainerId = computer;
            audio.Add(computer);
            Assert(ReceiverCatalog.Group(new List<HidDevice> { notAudio }, audio, null).Count == 0,
                "shared computer container does not associate mouse with internal audio");
            var learnedDevice = new HidDevice { Path = "learned", Product = "Learned", UsagePage = 0xFFA0, Usage = 1,
                ContainerId = second, VendorId = 2, ProductId = 3 };
            var learned = new LearnedProfile { ReceiverPath = learnedDevice.Path, VendorId = 2, ProductId = 3, UsagePage = 0xFFA0, Usage = 1 };
            devices = new List<HidDevice> { learnedDevice, first, other };
            groups = ReceiverCatalog.Group(devices, audio, new List<LearnedProfile> { learned });
            Assert(groups.Count == 1 && groups[0].Interfaces.Count == 1 && groups[0].Interfaces[0] == learnedDevice,
                "learned interface preferred over sibling collections");
        }

        private static T FormField<T>(SettingsForm form, string name)
        {
            return (T)typeof(SettingsForm).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(form);
        }

        private static void FillChoices(ComboBox selector, params string[] ids)
        {
            Type type = typeof(SettingsForm).GetNestedType("Choice", System.Reflection.BindingFlags.NonPublic);
            selector.Items.Clear();
            foreach (string id in ids)
            {
                object choice = Activator.CreateInstance(type, true);
                type.GetField("Id").SetValue(choice, id);
                type.GetField("Label").SetValue(choice, id);
                selector.Items.Add(choice);
            }
            selector.SelectedIndex = 0;
        }

        private static void InstantSaveTests()
        {
            string directory = Path.Combine(Path.GetTempPath(), "HeadsetAutoSwitch-instant-" + Guid.NewGuid().ToString("N"));
            var store = new SettingsStore(directory);
            int saves = 0;
            bool fail = false, login = false;
            SettingsForm form = null;
            var initial = new AppSettings { ReceiverPath = "receiver-a", OnEndpointId = "on-a", OffEndpointId = "off-a" };
            try
            {
                using (form = new SettingsForm(initial, Application.ExecutablePath, (next, startup) =>
                {
                    if (fail) throw new IOException("Test save failure");
                    store.Save(next);
                    saves++;
                    login = startup;
                    // The live controller reports status synchronously during a save.
                    form.UpdateStatus("Applied", next.Enabled);
                }, false, owner => null, () => new List<HidDevice>(), () => new List<AudioEndpoint>()))
                {
                    Assert(saves == 0 && !File.Exists(store.FilePath), "opening settings never autosaves");
                    var refreshing = typeof(SettingsForm).GetField("refreshing",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    refreshing.SetValue(form, true);
                    ComboBox receiver = FormField<ComboBox>(form, "receiver");
                    ComboBox on = FormField<ComboBox>(form, "onOutput");
                    ComboBox off = FormField<ComboBox>(form, "offOutput");
                    FillChoices(receiver, "receiver-a", "receiver-b");
                    FillChoices(on, "on-a", "on-b", "off-a");
                    FillChoices(off, "off-a", "off-b");
                    refreshing.SetValue(form, false);
                    Assert(saves == 0, "device population never autosaves partial selections");
                    receiver.SelectedIndex = 1;
                    Assert(saves == 1 && store.Load().ReceiverPath == "receiver-b", "receiver selection immediately persists");
                    on.SelectedIndex = 1;
                    off.SelectedIndex = 1;
                    Assert(saves == 3 && store.Load().OnEndpointId == "on-b" && store.Load().OffEndpointId == "off-b",
                        "both output selectors immediately persist");
                    CheckBox enabled = FormField<CheckBox>(form, "enabled");
                    enabled.Checked = true;
                    Assert(saves == 4 && store.Load().Enabled, "enable checkbox persists without recursive status saves");
                    // Selecting the current OFF endpoint for ON is invalid while enabled.
                    off.SelectedIndex = 0;
                    int beforeInvalid = saves;
                    on.SelectedIndex = 2;
                    Assert(saves == beforeInvalid && on.SelectedIndex == 1 && store.Load().OnEndpointId == "on-b",
                        "invalid instant change restores last selection without writing");
                    CheckBox startup = FormField<CheckBox>(form, "startup");
                    bool newStartup = !startup.Checked;
                    startup.Checked = newStartup;
                    Assert(saves == beforeInvalid + 1 && login == newStartup, "startup checkbox immediately reaches save handler");
                    fail = true;
                    receiver.SelectedIndex = 0;
                    Assert(receiver.SelectedIndex == 1 && store.Load().ReceiverPath == "receiver-b" &&
                        FormField<Label>(form, "saveStatus").Text.Contains("Test save failure"),
                        "save failure is visible and restores persisted selection");
                    fail = false;
                    int beforeStatus = saves;
                    form.UpdateStatus("Tray disabled", false);
                    Assert(!enabled.Checked && saves == beforeStatus, "tray status synchronization never triggers autosave");
                    enabled.Checked = true;
                    Assert(saves == beforeStatus + 1, "editing still works after failure and external status update");
                    int beforeDiscovery = saves;
                    form.ShowDiscovery();
                    Assert(saves == beforeDiscovery, "canceling discovery never autosaves");
                }
                Assert(saves > 0 && store.Load().ReceiverPath == "receiver-b", "instant changes survive settings window close");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
            }
        }

        private static void ExternalDefaultFileTests()
        {
            string directory = Path.Combine(Path.GetTempPath(), "HeadsetAutoSwitch-external-" + Guid.NewGuid().ToString("N"));
            string config = Path.Combine(directory, "config");
            string path = Path.Combine(config, "learned-profiles.json");
            Directory.CreateDirectory(config);
            try
            {
                Expect<FileNotFoundException>(() => DefaultProfiles.Load(directory),
                    "missing external catalog reports error instead of using embedded fallback");
                var catalog = new DefaultProfiles { Version = 1, Profiles = DefaultProfiles.Load() };
                using (var stream = File.Create(path))
                    new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DefaultProfiles)).WriteObject(stream, catalog);
                var initial = DefaultProfiles.Load(directory);
                catalog.Profiles[0].DisplayName = "Edited without rebuilding";
                using (var stream = File.Create(path))
                    new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DefaultProfiles)).WriteObject(stream, catalog);
                Assert(DefaultProfiles.Load(directory)[0].DisplayName == "Edited without rebuilding" &&
                    initial[0].DisplayName != "Edited without rebuilding", "separate file edits are read without rebuilding executable");
                File.WriteAllText(path, "{ invalid JSON");
                Expect<InvalidDataException>(() => DefaultProfiles.Load(directory),
                    "malformed external catalog fails explicitly");
                File.WriteAllText(path, "{\"Version\":99,\"Profiles\":[]}");
                Expect<InvalidDataException>(() => DefaultProfiles.Load(directory),
                    "unsupported external catalog version fails explicitly");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                Directory.Delete(config);
                Directory.Delete(directory);
            }
        }

        private static byte[] Report(byte code, byte value)
        {
            return new byte[] { 0x50, 0x23, code, 0, 3, 0, 0, value };
        }

        private static List<byte[]> Reports(params byte[][] reports) { return new List<byte[]>(reports); }

        private static void LearningTests()
        {
            var device = new HidDevice { Path = @"\\?\hid#vid_1234&pid_5678&mi_05#receiver", Product = "Test headset",
                VendorId = 0x1234, ProductId = 0x5678, UsagePage = 0xFFA0, Usage = 1 };
            byte[] baseline = Report(1, 7), on = Report(5, 1), off = Report(5, 0);
            LearnedProfile profile = ProfileLearner.Train(device, " My headset ", Reports(baseline),
                Reports(baseline, off, Report(8, 1)), Reports(baseline, on, Report(8, 2)),
                Reports(baseline, off, Report(8, 3)), Reports(baseline, on, Report(8, 4)));
            Assert(profile.DisplayName == "My headset", "learned name trimmed");
            Assert(profile.OnReports.Count == 1 && profile.OffReports.Count == 1, "only repeated exclusive event reports learned");
            Assert(profile.Decode(on, on.Length) == PowerState.On && profile.Decode(off, off.Length) == PowerState.Off,
                "learned on/off signals decoded");
            Assert(profile.Decode(baseline, baseline.Length) == PowerState.Unknown, "background not a power event");
            Assert(profile.Decode(Report(8, 2), 8) == PowerState.Unknown, "transient reports not generalized");
            Assert(profile.Decode(on, 7) == PowerState.Unknown && profile.Decode(on, 9) == PowerState.Unknown,
                "incomplete and invalid report lengths ignored");
            var extended = new byte[on.Length + 1];
            Array.Copy(on, extended, on.Length);
            Assert(profile.Decode(extended, extended.Length) == PowerState.Unknown, "learned report must match full length, not only prefix");
            Assert(profile.Decode(Report(5, 2), 8) == PowerState.Unknown, "new changing fields are not guessed");
            Assert(Protocols.Find(device, new List<LearnedProfile> { profile }) == profile, "learned protocol selected for receiver");
            device.Path += "-other";
            Assert(!profile.Supports(device), "learned profile scoped to exact receiver path");
            device.Path = profile.ReceiverPath;
            device.Usage++;
            Assert(!profile.Supports(device), "learned profile scoped to HID collection usage");
            device.Usage--;
            device.ProductId++;
            Assert(!profile.Supports(device), "learned profile scoped to hardware identity");
            device.ProductId--;
            ProfileLearner.Verify(profile, Reports(off, baseline), PowerState.Off);
            ProfileLearner.Verify(profile, Reports(on, baseline), PowerState.On);
            Expect<InvalidOperationException>(() => ProfileLearner.Verify(profile, Reports(baseline), PowerState.On),
                "silence or unrelated reports cannot verify");
            Expect<InvalidOperationException>(() => ProfileLearner.Verify(profile, Reports(on, off), PowerState.On),
                "opposite state during verification rejects profile");
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "test", Reports(),
                Reports(off), Reports(on), Reports(Report(5, 3)), Reports(on)), "changing off report cannot be learned");
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "test", Reports(on),
                Reports(off), Reports(on), Reports(off), Reports(on)), "background candidate cannot become on signal");
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "test", Reports(),
                Reports(off, on), Reports(on), Reports(off), Reports(on)), "cross-state report excluded");
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "test", Reports(),
                Reports(), Reports(), Reports(), Reports()), "device without reports not supported");
            var manyOn = new List<byte[]>();
            var manyOff = new List<byte[]>();
            for (byte code = 20; code < 29; code++) { manyOn.Add(Report(code, 1)); manyOff.Add(Report(code, 0)); }
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "test", Reports(), manyOff, manyOn, manyOff, manyOn),
                "too many apparent signals rejected rather than guessing");
            var powerOn = new byte[64];
            var powerOff = new byte[64];
            Array.Copy(on, powerOn, on.Length);
            Array.Copy(off, powerOff, off.Length);
            var secondOn = new byte[64];
            Array.Copy(new byte[] { 0x50, 0x23, 4, 0, 5, 0x10, 1 }, secondOn, 7);
            var secondOff = (byte[])secondOn.Clone();
            secondOff[6] = 0;
            var startup = Reports(powerOn, secondOn);
            for (int i = 0; i < 110; i++)
            {
                var status = new byte[64];
                Array.Copy(new byte[] { 0x50, 0x23, 0x0B, 0, 3, 0x10, 0, 6 }, status, 8);
                status[12] = (byte)i;
                startup.Add(status);
            }
            var powerOffs = Reports(powerOff, secondOff);
            LearnedProfile busy = ProfileLearner.Train(device, "Startup traffic", Reports(baseline),
                powerOffs, startup, powerOffs, startup);
            Assert(busy.OnReports.Count == 2 && busy.OffReports.Count == 2,
                "A20-shaped startup burst retains exact power counterparts, not 110 status reports");
            ProfileLearner.Verify(busy, powerOffs, PowerState.Off);
            ProfileLearner.Verify(busy, Reports(powerOn, secondOn), PowerState.On);
            Assert(busy.Decode(startup[2], 64) == PowerState.Unknown, "startup/status traffic remains unknown");
            var changedPower = (byte[])powerOn.Clone();
            changedPower[63] = 1;
            Assert(busy.Decode(changedPower, 64) == PowerState.Unknown, "pair selection never masks changing bytes");
            Expect<InvalidOperationException>(() => ProfileLearner.Verify(busy, Reports(powerOn), PowerState.On),
                "paired startup signals still require full held-out verification");
            Expect<InvalidOperationException>(() => ProfileLearner.Verify(busy, Reports(powerOn, secondOn, powerOff), PowerState.On),
                "paired startup signals still reject opposite-state events");
            var unrelatedStartup = startup.GetRange(2, 110);
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "No counterparts", Reports(),
                powerOffs, unrelatedStartup, powerOffs, unrelatedStartup),
                "large unpaired startup bursts rejected instead of arbitrary truncation");
            var wrongReportIds = new List<byte[]>();
            foreach (byte[] packet in startup)
            {
                var otherId = (byte[])packet.Clone();
                otherId[0] = 0x51;
                wrongReportIds.Add(otherId);
            }
            Expect<InvalidOperationException>(() => ProfileLearner.Train(device, "Other report IDs", Reports(),
                Reports(powerOn, secondOn), wrongReportIds, Reports(powerOn, secondOn), wrongReportIds),
                "different HID report IDs cannot become state counterparts");
            LearnedProfile corroborated = ProfileLearner.Train(device, "test", Reports(), Reports(off, Report(4, 0)),
                Reports(on, Report(4, 1)), Reports(off, Report(4, 0)), Reports(on, Report(4, 1)));
            Expect<InvalidOperationException>(() => ProfileLearner.Verify(corroborated, Reports(on), PowerState.On),
                "all candidate signals must repeat in held-out cycle");
            ProfileLearner.Verify(corroborated, Reports(on, Report(4, 1)), PowerState.On);
            profile.OnReports.Add(off);
            Assert(profile.Validate() != null, "overlapping meanings rejected");
            profile.OnReports.Remove(off);
            profile.OnReports.Add(new byte[4097]);
            Assert(profile.Validate() != null, "oversized stored patterns rejected");
            profile.OnReports.RemoveAt(1);
            profile.UsagePage = 1;
            Assert(profile.Validate() != null, "keyboard/mouse usage page not learnable");
            profile.UsagePage = 0x000C;
            Assert(profile.Validate() == null, "consumer control interfaces supported");
            var vendorA = new LearnedProfile { UsagePage = 0xFFA0, OnReports = Reports(new byte[] { 1, 1 }, new byte[] { 1, 2 }), OffReports = Reports(new byte[] { 2, 1 }) };
            var vendorB = new LearnedProfile { UsagePage = 0xFF13, OnReports = Reports(new byte[] { 3, 1 }), OffReports = Reports(new byte[] { 4, 1 }) };
            var consumer = new LearnedProfile { UsagePage = 0x000C, OnReports = Reports(new byte[] { 5, 1 }), OffReports = Reports(new byte[] { 6, 1 }) };
            Assert(ProfileLearner.Best(new List<LearnedProfile> { consumer, vendorA, vendorB }) == vendorB,
                "best channel prefers vendor collection with fewest signals");
            Assert(ProfileLearner.Best(new List<LearnedProfile> { consumer }) == consumer, "consumer channel used when only one");
            profile.UsagePage = device.UsagePage;

            string directory = Path.Combine(Path.GetTempPath(), "HeadsetAutoSwitch-learned-" + Guid.NewGuid().ToString("N"));
            var store = new SettingsStore(directory);
            try
            {
                var settings = new AppSettings { LearnedProfiles = new List<LearnedProfile> { profile } };
                store.Save(settings);
                AppSettings restored = store.Load();
                Assert(!restored.Enabled, "adding a profile need not enable switching");
                Assert(restored.LearnedProfiles.Count == 1 &&
                    Protocols.Find(device, restored.LearnedProfiles).Decode(on, on.Length) == PowerState.On,
                    "learned pattern and receiver metadata persist and decode after restart");
                restored.LearnedProfiles.Add(profile);
                Assert(restored.Validate() != null, "duplicate receiver profiles rejected");
                restored.LearnedProfiles = new List<LearnedProfile> { null };
                Assert(restored.Validate() != null, "null stored profile rejected");
                restored.LearnedProfiles = new List<LearnedProfile> { profile };
                profile.OffReports.Clear();
                Expect<ArgumentException>(() => store.Save(restored), "invalid learned configuration never saved");
                Assert(store.Load().LearnedProfiles[0].OffReports.Count == 1, "failed save preserves last valid learned configuration");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
            }
        }

        private static void BrandingTests()
        {
            foreach (int size in new int[] { 16, 20, 24, 32, 40, 48, 64, 128 })
            {
                using (Icon enabled = Branding.LoadIcon(true, size))
                using (Icon disabled = Branding.LoadIcon(false, size))
                using (Bitmap on = enabled.ToBitmap())
                using (Bitmap off = disabled.ToBitmap())
                {
                    Assert(enabled.Width == size && disabled.Width == size, "native icon resolution " + size);
                    bool different = false;
                    for (int y = 0; y < size && !different; y++)
                        for (int x = 0; x < size && !different; x++)
                            different = on.GetPixel(x, y) != off.GetPixel(x, y);
                    Assert(different, "enabled and disabled artwork distinct at " + size);
                }
            }
            // Windows Shell uses the 256px PNG frame; Framework's Icon selector only selects through 128px.
            foreach (string name in new string[] { "Icon", "DisabledIcon" })
            {
                using (Stream stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("HeadsetAutoSwitch." + name))
                using (var reader = new BinaryReader(stream))
                {
                    stream.Position = 4;
                    int count = reader.ReadUInt16();
                    bool found = false;
                    for (int i = 0; i < count; i++)
                    {
                        int width = reader.ReadByte();
                        int height = reader.ReadByte();
                        stream.Position += 6;
                        int length = reader.ReadInt32();
                        int offset = reader.ReadInt32();
                        if (width != 0 || height != 0) continue;
                        stream.Position = offset;
                        using (var png = new MemoryStream(reader.ReadBytes(length)))
                        using (Image image = Image.FromStream(png))
                            Assert(image.Width == 256 && image.Height == 256, "Shell high-resolution frame decodes: " + name);
                        found = true;
                        break;
                    }
                    Assert(found, "Shell high-resolution frame included: " + name);
                }
            }
            using (Image mark = Branding.LoadMark())
            using (var canvas = new Bitmap(60, 60))
            using (Graphics graphics = Graphics.FromImage(canvas))
            {
                graphics.DrawImage(mark, 0, 0, 60, 60);
                Assert(canvas.GetPixel(30, 30).A > 0, "logo usable after resource stream is closed");
            }
        }

        private static void ProtocolTests()
        {
            var device = new HidDevice { Path = @"\\?\hid#vid_046d&pid_0b35&mi_05#sample", VendorId = 0x046D, ProductId = 0x0B35, UsagePage = 0xFFA0 };
            Assert(Protocols.Find(device) == null, "hardware without a matching catalog interface remains unconfigured");
        }

        private static List<LearnedProfile> ReadCatalog(DefaultProfiles catalog)
        {
            using (var stream = new MemoryStream())
            {
                new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DefaultProfiles)).WriteObject(stream, catalog);
                stream.Position = 0;
                return DefaultProfiles.Read(stream);
            }
        }

        private static void DefaultProfileTests()
        {
            List<LearnedProfile> bundled = DefaultProfiles.Load();
            var device = new HidDevice { Product = "A20 X", VendorId = 0x046D, ProductId = 0x0B35, UsagePage = 0xFFA0, Usage = 1,
                Path = @"\\?\hid#vid_046d&pid_0b35&mi_05&col03#different-motherboard-and-port#{interface}" };
            IHeadsetProtocol protocol = Protocols.Find(device);
            Assert(protocol != null && protocol.Name.Contains("default learned"), "fresh PC can find portable A20 X default without AppData");
            var a20 = (LearnedProfile)protocol;
            Assert(String.IsNullOrEmpty(a20.ReceiverPath) && a20.UsbInterface == "mi_05&col03",
                "bundled model contains no computer-specific path");
            foreach (LearnedProfile profile in bundled)
            {
                Assert(profile.Validate() == null && String.IsNullOrEmpty(profile.ReceiverPath), "bundled profile validates without machine identifiers");
                var matching = new HidDevice { VendorId = profile.VendorId, ProductId = profile.ProductId, UsagePage = profile.UsagePage,
                    Usage = profile.Usage, Path = @"\\?\hid#vid_test&" + profile.UsbInterface + "#new-computer#{interface}" };
                IHeadsetProtocol selected = Protocols.Find(matching);
                Assert(selected != null && selected.Decode(profile.OnReports[0], profile.OnReports[0].Length) == PowerState.On &&
                    selected.Decode(profile.OffReports[0], profile.OffReports[0].Length) == PowerState.Off,
                    "each bundled model resolves and decodes on an unrelated PC path");
            }
            device.Path = device.Path.ToUpperInvariant().Replace("DIFFERENT-MOTHERBOARD-AND-PORT", "ANOTHER-PC");
            Assert(Protocols.Find(device) == protocol, "matching is case-insensitive and ignores PC and USB port identity");
            Assert(protocol.Decode(a20.OnReports[0], a20.OnReports[0].Length) == PowerState.On &&
                protocol.Decode(a20.OffReports[0], a20.OffReports[0].Length) == PowerState.Off,
                "bundled learned reports decode both states");
            var user = new LearnedProfile { DisplayName = "User override", ReceiverPath = device.Path,
                VendorId = device.VendorId, ProductId = device.ProductId, UsagePage = device.UsagePage, Usage = device.Usage,
                OnReports = Reports(Report(7, 1)), OffReports = Reports(Report(7, 0)) };
            Assert(Protocols.Find(device, new List<LearnedProfile> { user }) == user, "user profile overrides bundled signals");
            Assert(Protocols.Find(device, new List<LearnedProfile> { a20, user }) == user,
                "receiver-specific user profile takes precedence over portable user entries");
            device.Path = device.Path.Replace("COL03", "COL02");
            Assert(Protocols.Find(device) == null, "bundled profile never matches another HID collection");
            device.Path = device.Path.Replace("COL02", "COL03");
            device.Usage++;
            Assert(Protocols.Find(device) == null, "bundled profile requires exact usage");
            device.Usage--;
            device.UsagePage++;
            Assert(Protocols.Find(device) == null, "bundled profile requires exact usage page");
            device.UsagePage--;
            device.ProductId++;
            Assert(Protocols.Find(device) == null, "bundled profile requires exact product");
            device.ProductId--;
            device.VendorId++;
            Assert(Protocols.Find(device) == null, "bundled profile requires exact vendor");
            device.VendorId--;
            var sibling = new HidDevice { Product = "A20 X", Path = device.Path.Replace("COL03", "COL02"), VendorId = device.VendorId,
                ProductId = device.ProductId, UsagePage = 0xFF13, Usage = 1 };
            Guid container = Guid.NewGuid();
            device.ContainerId = sibling.ContainerId = container;
            var devices = new List<HidDevice> { device, sibling };
            var audio = new HashSet<Guid> { container };
            Assert(ReceiverCatalog.Group(devices, audio, null)[0].Interfaces.Count == 1,
                "settings can select bundled power interface without discovery");
            Assert(ReceiverCatalog.Group(devices, audio, null, false, true)[0].Interfaces.Count == 2,
                "relearning records every channel even for a bundled model");
            var catalog = new DefaultProfiles { Version = 1, Profiles = bundled };
            Assert(ReadCatalog(catalog).Count == bundled.Count, "source catalog serialization roundtrip");
            catalog.Version = 99;
            Expect<SerializationException>(() => ReadCatalog(catalog), "unsupported catalog version is explicit");
            catalog.Version = 1;
            catalog.Profiles = new List<LearnedProfile> { a20, a20 };
            Expect<SerializationException>(() => ReadCatalog(catalog), "duplicate hardware defaults rejected");
            catalog.Profiles = new List<LearnedProfile> { user };
            Expect<SerializationException>(() => ReadCatalog(catalog), "machine-specific default rejected");
            catalog.Profiles = new List<LearnedProfile> { new LearnedProfile { DisplayName = "Bad", UsbInterface = "*",
                OnReports = user.OnReports, OffReports = user.OffReports, UsagePage = 0xFFA0 } };
            Expect<SerializationException>(() => ReadCatalog(catalog), "wildcard interface default rejected");
            string directory = Path.Combine(Path.GetTempPath(), "HeadsetAutoSwitch-defaults-" + Guid.NewGuid().ToString("N"));
            var store = new SettingsStore(directory);
            try
            {
                AppSettings fresh = store.Load();
                Assert(!fresh.Enabled && String.IsNullOrEmpty(fresh.OnEndpointId) && !File.Exists(store.FilePath),
                    "defaults do not create user settings or enable switching");
                Assert(Protocols.Find(device, fresh.LearnedProfiles) != null, "empty user settings fall back to bundled default");
                fresh.LearnedProfiles = new List<LearnedProfile> { user };
                store.Save(fresh);
                var restored = store.Load();
                Assert(Protocols.Find(device, restored.LearnedProfiles).Name == user.Name,
                    "AppData overrides survive reload and take priority");
                Assert(!File.ReadAllText(store.FilePath).Contains("default learned") && restored.LearnedProfiles.Count == 1,
                    "saving user changes never copies or overwrites bundled catalog");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
            }
        }

        private static void SettingsTests()
        {
            string directory = Path.Combine(Path.GetTempPath(), "HeadsetAutoSwitch-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var store = new SettingsStore(directory);
            try
            {
                Assert(!store.Load().Enabled, "first run disabled");
                Assert(!File.Exists(store.FilePath), "load does not write settings");
                var settings = new AppSettings { Enabled = true };
                Assert(settings.Validate() != null, "enabled without receiver rejected");
                settings.ReceiverPath = @"\\?\hid#receiver";
                Assert(settings.Validate() != null, "enabled without outputs rejected");
                settings.OnEndpointId = settings.OffEndpointId = "endpoint";
                Assert(settings.Validate() != null, "same outputs rejected");
                settings.OffEndpointId = "{0.0.0.00000000}.{speaker-id}";
                settings.OnEndpointId = "{0.0.0.00000000}.{headset-id}";
                Assert(settings.Validate() == null, "complete configuration accepted");
                store.Save(settings);
                var loaded = store.Load();
                Assert(loaded.Enabled && loaded.ReceiverPath == settings.ReceiverPath, "receiver and enabled round trip");
                Assert(loaded.OnEndpointId == settings.OnEndpointId && loaded.OffEndpointId == settings.OffEndpointId,
                    "stable endpoint IDs round trip");
                Assert(loaded.ChargingEndpointId == "", "charging output optional and absent by default");
                settings.ChargingEndpointId = settings.OnEndpointId;
                Assert(settings.Validate() != null, "charging output equal to ON output rejected");
                settings.ChargingEndpointId = "{0.0.0.00000000}.{charging-id}";
                Assert(settings.Validate() == null, "distinct charging output accepted");
                store.Save(settings);
                Assert(store.Load().ChargingEndpointId == settings.ChargingEndpointId, "charging endpoint ID round trips");
                var active = new List<string> { settings.OnEndpointId, settings.OffEndpointId };
                Assert(OutputPolicy.Choose(PowerState.Unknown, settings, active) == null, "unknown power, not charging: no switch");
                Assert(OutputPolicy.Choose(PowerState.On, settings, active).Key == "on", "on selects ON output");
                Assert(OutputPolicy.Choose(PowerState.Off, settings, active).Key == "off", "off selects OFF output");
                active.Add(settings.ChargingEndpointId);
                OutputChoice charging = OutputPolicy.Choose(PowerState.Off, settings, active);
                Assert(charging.Key == "charging" && charging.EndpointId == settings.ChargingEndpointId, "active charging output wins");
                Assert(OutputPolicy.Choose(PowerState.Unknown, settings, active).Key == "charging", "charging works with unknown power");
                settings.ChargingEndpointId = "";
                Assert(OutputPolicy.Choose(PowerState.On, settings, active).Key == "on", "no charging output configured: normal switching");
                settings.Enabled = false;
                store.Save(settings);
                Assert(!store.Load().Enabled, "disable persisted");
                Assert(File.Exists(store.FilePath + ".bak"), "atomic replacement keeps previous backup");
                Assert(!File.Exists(store.FilePath + ".tmp"), "temporary file cleaned");
                File.WriteAllText(store.FilePath, "{not valid json");
                Expect<SerializationException>(() => store.Load(), "corruption surfaced instead of enabling");
                Assert(File.ReadAllText(store.FilePath) == "{not valid json", "bad settings preserved on load failure");
                File.WriteAllText(store.FilePath, "{\"Version\":99,\"Enabled\":false}");
                Expect<SerializationException>(() => store.Load(), "future version rejected");
                Assert(StartupRegistration.Command(@"C:\Some Folder\App.exe") == "\"C:\\Some Folder\\App.exe\" --tray",
                    "startup path correctly quoted");
            }
            finally
            {
                foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
        }

        private static void ReadCancellationTests()
        {
            string name = "HeadsetAutoSwitch-" + Guid.NewGuid().ToString("N");
            using (var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            using (var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.Asynchronous))
            using (var stop = new ManualResetEvent(false))
            {
                IAsyncResult connection = server.BeginWaitForConnection(null, null);
                client.Connect(3000);
                Assert(connection.AsyncWaitHandle.WaitOne(3000), "test pipe connects");
                server.EndWaitForConnection(connection);
                int count = 0;
                Exception failure = null;
                var reader = new Thread(() =>
                {
                    try { count = HeadsetMonitor.Read(server.SafePipeHandleAsFile(), new byte[64], stop); }
                    catch (Exception ex) { failure = ex; }
                }) { IsBackground = true };
                reader.Start();
                Thread.Sleep(100);
                stop.Set();
                Assert(reader.Join(3000), "idle native read cancels without a headset event");
                if (failure != null) throw failure;
                Assert(count == -1, "cancellation is distinct from receiver EOF");
            }
            name = "HeadsetAutoSwitch-" + Guid.NewGuid().ToString("N");
            Console.WriteLine("Testing native report read...");
            using (var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            using (var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.Asynchronous))
            using (var stop = new ManualResetEvent(false))
            {
                IAsyncResult connection = server.BeginWaitForConnection(null, null);
                client.Connect(3000);
                Assert(connection.AsyncWaitHandle.WaitOne(3000), "report test pipe connects");
                server.EndWaitForConnection(connection);
                byte[] expected = { 0x50, 0x23, 0x05, 0, 3, 0, 0, 1 };
                IAsyncResult write = client.BeginWrite(expected, 0, expected.Length, null, null);
                var buffer = new byte[64];
                int count = 0;
                Exception failure = null;
                var reader = new Thread(() =>
                {
                    try { count = HeadsetMonitor.Read(server.SafePipeHandleAsFile(), buffer, stop); }
                    catch (Exception ex) { failure = ex; }
                }) { IsBackground = true };
                reader.Start();
                bool finished = reader.Join(3000);
                if (!finished) { stop.Set(); reader.Join(3000); }
                Assert(finished, "native read completes with report bytes");
                if (failure != null) throw failure;
                Assert(write.AsyncWaitHandle.WaitOne(3000), "report write completes");
                client.EndWrite(write);
                Assert(count == expected.Length && buffer[7] == 1 && buffer[0] == 0x50, "native overlapped read preserves protocol bytes");
            }
        }

        private static Microsoft.Win32.SafeHandles.SafeFileHandle SafePipeHandleAsFile(this NamedPipeServerStream pipe)
        {
            // The pipe owns the native handle; the borrowed wrapper must not close it.
            return new Microsoft.Win32.SafeHandles.SafeFileHandle(pipe.SafePipeHandle.DangerousGetHandle(), false);
        }
    }
}
