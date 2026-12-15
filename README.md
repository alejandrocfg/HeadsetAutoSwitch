# Headset AutoSwitch

A portable, per-user Windows tray application. It listens passively for
headset power reports and selects your chosen Windows playback outputs.
The app includes data-driven learned defaults for the Logitech / ASTRO **A20 X**
and **G533**, and a guided wizard can learn additional receivers from repeatable
HID power events. No Python,
PowerShell module, administrator rights, installer, or G Hub log parsing is
needed at runtime.

## The problem

Many wireless headsets connect through a USB receiver that stays plugged in. When
you switch the headset off, Windows still reports its audio device as active
because the receiver is still there. Sound keeps going to the powered-off
headset and your speakers go silent, and you have to change the output by hand.
The same happens in reverse when you switch the headset back on.

Headset AutoSwitch solves this by passively listening for the headset's own power
reports from the receiver. When it sees them, it switches Windows to the output
you chose for that state: your headset when it's on, and your speakers when it's off.

![Headset AutoSwitch settings window: choose the receiver, the output for headset ON and OFF, and enable switching](docs/images/settings.png)

### Works with other headsets: learn them in one click

Headset AutoSwitch ships with learned power signals for the Logitech / ASTRO
A20 X and G533, and its **Discover / add a headset** wizard can learn others.
Pick the receiver and your ON/OFF outputs, click **Begin setup** once, then turn
the headset off and on when prompted. The app records the receiver's passive
reports, finds the ones that repeat on power changes, and verifies them on a
final independent cycle before saving. See
[Discover and add another headset](#discover-and-add-another-headset) for details.

![Discovery wizard recording a headset power-off event](docs/images/discovery.png)

For public repository setup and automated GitHub Releases, see
[Publishing and CI/CD](docs/PUBLISHING.md).

## Download

Get the latest installer (`HeadsetAutoSwitch-Setup-x64.exe`) or the portable ZIP
from the repository's **Releases** page. Requires Windows 10 or later (x64) and
.NET Framework 4.8. The EXE and installer are not code-signed, so Windows
SmartScreen may show a warning. To verify a download, compare its SHA-256 hash
with `SHA256SUMS.txt` on the release.

## Compatibility and privacy

- Tested only on the Logitech/ASTRO A20 X and G533 receivers. Other headsets must
  be learned with the setup wizard and may not work. Compatibility can depend on
  firmware.
- Power detection is passive, so the headset state is unknown until the first
  power event after the app starts. Operation with G Hub closed is not verified.
- The app only reads HID input from your receiver. It sends no commands to the
  headset, makes no network connections, and does not use Logitech G HUB. Settings
  and logs are stored in `%LOCALAPPDATA%\HeadsetAutoSwitch`.

## Reporting bugs and sharing profiles

Open an issue and include your Windows version, headset model, what you expected,
and the relevant log lines. To share a learned headset profile, send its entry
from your learned profiles. Remove personal paths and use only reports learned
from real power events.

## AI assistance

This project was built with substantial AI assistance. The author directed the
design and tested it on real hardware. Please review the code before trusting it,
and report issues.

## Trademarks

Logitech, ASTRO and G HUB are trademarks of their respective owners. This project
is independent and not affiliated with or endorsed by them.

## License

Copyright (c) 2026 alejandrocfg. This program is free software: you can redistribute it
and/or modify it under the [GNU General Public License, version 3](LICENSE)
(`GPL-3.0-only`). It is distributed without any warranty; see `LICENSE` for details.

When distributing binaries or modified versions, provide the corresponding source
and preserve the required notices under GPLv3. GitHub Releases link to the source
for their exact tagged version.

## Install

Run `dist\HeadsetAutoSwitch-Setup-x64.exe` for a per-user installation on
64-bit Windows 10/11 with .NET Framework 4.8. No administrator rights are needed.
This is an unsigned local installer, so Windows may show an unknown-publisher
warning. Setup checks for .NET Framework 4.8 but does not download it.

The default location is `%LOCALAPPDATA%\Programs\Headset AutoSwitch`. Setup adds
a Start menu shortcut, offers an optional desktop shortcut, and registers the
app in Windows **Installed apps** for uninstallation. Opening the app after setup
is optional; setup does not enable switching or create a new login-startup preference.
Exit a running portable copy before opening the installed copy.

Existing AppData profiles and settings are reused, not replaced. If login startup
already points to Headset AutoSwitch, setup moves that entry to the installed
executable. Upgrades/reinstallation preserve an existing
`config\learned-profiles.json` in the installation directory, including manual edits.
To adopt a newer shipped catalog, back up your edits and replace that file explicitly.

Uninstall through Windows Installed apps. Uninstallation removes installed program
files and shortcuts, and removes login startup only if it still points at this
installation. Your `%LOCALAPPDATA%\HeadsetAutoSwitch` settings and logs are retained.
The portable ZIP remains available and does not require installation.

## Run

On 64-bit Windows 10/11 with .NET Framework 4.8, open
`dist\HeadsetAutoSwitch.exe`. Keep `HeadsetAutoSwitch.exe.config` and the
`config` subfolder beside it.
This is an unsigned local build; Windows may display an unknown-publisher warning.
Automatic switching and login startup are **off by default**.

1. Select your headset. The selector includes connected receivers recognized by
   the bundled defaults or your local learned profiles. Use **Discover / add a
   headset...** (see below) for another device or to replace its learned signals.
2. Select your desired playback outputs for headset **ON** and **OFF**.
   Names are displayed, but settings store Windows endpoint IDs, not indexes or
   name matches. The game/headphones output and Chat output are separate choices.
   Optionally also choose an output for **USB charging**: plug the headset in by
   USB, click **Refresh devices**, and select its wired output. While that
   output is active it takes priority over ON/OFF, even if power is unknown; when
   it disappears the app returns to the output for the last known power state.
   Windows may give the wired output a different ID on another USB port, so
   reselect it if you change ports.
3. Stop any previous switcher before enabling this one. Check **Enable automatic
   switching**, and optionally check **Start at Windows login**. Every option is
   saved and applied immediately; no Save button is needed. Invalid changes are
   rejected with an explanation and the last saved selection is restored.
4. Turn the headset off/on. Its initial power state is **unknown** until a valid
   event is received. Startup, silence, or an Active audio endpoint is not proof
   that a headset is on or off.

Closing the settings window leaves the app in the tray, including when switching
is disabled. Double-click its icon to reopen Settings; right-click for
enable/disable, status, diagnostic log, and **Exit**. Disabled means no HID
monitoring and no audio switching. Exit does not change the selected audio output
or remove your login preference.

Enabling switching does not show a legacy Python-script confirmation dialog.

Refresh devices after adding or removing sound devices. Saved unavailable outputs
remain visible rather than being silently replaced. If a known power event cannot
be applied, the app shows an error and retries every five seconds until the output
returns, switching is disabled, or the power state becomes unknown.

## Discover and add another headset

Open **Discover / add a headset...** in Settings or the tray menu.

1. Choose the receiver. The default list links HID interfaces to present Windows
   audio devices using their physical device container, not names or vendor
   guesses, and shows one entry per receiver. If its name is unclear, unplug the USB
   receiver, click **Scan with receiver unplugged**, reconnect it, then click
   **Find reconnected receiver**. A receiver often exposes several HID channels; Windows
   cannot say which carries power events, so the wizard listens to all of them at
   once and keeps the one whose reports verify. If audio linkage is unavailable,
   **Advanced: include devices not linked to audio** exposes unmatched devices;
   this may include keyboards/mice. Do not select those.
2. Name the headset and choose different playback outputs for ON and OFF.
   Click **Begin setup**.
3. Leave the headset ON and ready. After one click on **Begin setup**, the wizard
   runs by itself: an eight-second quiet baseline, then prompts (with a sound) to
   turn the headset OFF or ON, each within a twelve-second window. Do not touch
   volume, mute or other controls. Two off/on cycles find candidate event reports;
   a third independent cycle verifies every learned signal.
4. If verification succeeds, click **Add headset**. This saves the local profile,
   selects its receiver and outputs, and leaves automatic switching **OFF**.
   Enable switching in Settings when ready; then generate a fresh power
   event. Login startup is not changed by the wizard.

Switching is temporarily paused throughout discovery, even if it was enabled
before opening the wizard. Discovery never changes playback defaults. Cancel
discards the setup and resumes the previous saved mode with power unknown.
Start over discards all captured samples and permits another attempt.
Settings changes are already saved before starting discovery: Add uses the wizard's
receiver/outputs and preserves the login preference.

Learning is deliberately conservative, not universal compatibility:

- It reads only the receiver's vendor and consumer-control HID channels and sends
  no output/feature commands. Bluetooth/audio-only devices without accessible HID
  power events, inaccessible receivers, and changing/encrypted report formats
  may not be learnable.
- Exact complete event reports must repeat in both training cycles, be absent
  from the opposite-state windows and quiet baseline, and repeat again without
  contradiction in the held-out verification cycle. No battery counters, byte
  masks, undocumented queries or off-from-silence guesses are invented.
  If startup traffic produces more than eight candidates per state, only exact
  ON/OFF counterparts with the same report ID and length and one differing byte
  are retained. The eight-report limit and independent verification still apply;
  unmatched startup/status packets are not treated as power signals.
- Empty, ambiguous, noisy or inconsistent captures produce an explicit failure
  and save nothing. Some devices
  require a separately implemented protocol instead.
- Learned profiles are labeled **learned**, not manufacturer-verified. They are
  locally scoped to the selected receiver path, VID/PID and HID usage. A USB-port or
  firmware change can require rediscovery for a local-only device. Bundled defaults
  use portable hardware/interface matching instead (see below). Adding the same receiver replaces
  only that receiver's previous learned profile; up to 32 can be retained.
- Raw samples stay in bounded memory during setup and are discarded on close or
  restart. Only the matching on/off reports and receiver identity are saved in
  your local settings; raw packets are not written to diagnostic logs or uploaded.

## Other audio switchers

Disable or exit any other automatic audio switcher before enabling this app,
otherwise the programs may change Windows defaults back and forth. This app does
not stop other switchers, remove their startup entries, or migrate their settings.

## Behavior and limitations

- Protocols come from bundled learned data or your local discovery results;
  branding alone does not imply compatibility. The bundled reports were learned
  on the original receivers, not verified on every unit or firmware version.
  Relearn if a device's exact reports differ. A receiver without either profile
  does nothing until added via Discover. `IHeadsetProtocol` /
  `Protocols` in `src\HeadsetProtocol.cs` remain the extension point.
- Reads HID input only; sends no HID output or feature requests. Only
  exact reports learned and verified for your headset change state; everything
  else is ignored.
- Receiver removal or a read error resets state to unknown, without guessing an
  off-state output. The selected receiver is retried every two seconds; reconnect
  needs a fresh power event. Moving the receiver to a different USB port may
  change its Windows HID path; refresh and reselect it.
- All three Windows default playback roles are changed, including communications.
  Capture devices are not touched. Applications pinned to a device or using
  exclusive audio may need their own output setting changed.
- Endpoint IDs survive renaming and reordering, but driver reinstallation or
  changing USB ports can create new IDs. Reselect outputs in that case.
- Windows' default-output setter is an undocumented COM API. Failures are surfaced
  and default IDs are checked after each switch. A Windows update could affect it.
- The prototype's power reports were verified with G Hub running. This app does
  not use G Hub APIs or logs; operation with G Hub stopped has **not** been verified.
- One instance per Windows user/session. A second launch tells you to use the
  existing tray icon.

## Files and login startup

### Bundled defaults and per-user changes

`config\learned-profiles.json` is the source-controlled default catalog. The build
copies it to `dist\config\learned-profiles.json`; it is **not embedded** in the
executable. The app reads the JSON from the `config` subfolder beside its executable,
regardless of the working directory. Keep this folder when copying or extracting
the app. It currently contains the actual learned A20 X and G533 reports, not a
hard-coded model-specific decoder.

Edit `dist\config\learned-profiles.json` and restart the app to change its defaults
without rebuilding. Update the source copy at `config\learned-profiles.json` as well
if you want those edits retained in future builds; building replaces the dist copy
with the source copy. A missing or invalid runtime catalog produces a startup error,
not a silent fallback, and does not overwrite your AppData settings.

Each entry matches VID, PID, HID usage page/usage, and `UsbInterface` (for example
`mi_05&col03`). It deliberately excludes `ReceiverPath`, device-container IDs,
audio-output IDs, startup preferences, and enabled state. This lets a matching
receiver use the default on a different PC or USB port without retraining.
Choose that PC's receiver and audio outputs in Settings; switching remains off
until explicitly enabled.

The app first checks user profiles in AppData, then falls back to the separate JSON
catalog. Relearning saves a receiver-specific override in AppData; it never
modifies the source catalog or executable. New devices remain local unless you
explicitly promote their learned report data into `config\learned-profiles.json`.
To promote a profile, copy its name, VID/PID, HID usage, and exact ON/OFF arrays,
replace `ReceiverPath` with the `UsbInterface` token from that path. Update the
runtime copy and restart, or rebuild to copy the source catalog into dist.
Do not copy the full user settings file into the default catalog.

### User files

Settings: `%LOCALAPPDATA%\HeadsetAutoSwitch\settings.json`.
User-learned profiles and overrides are included alongside the normal settings;
the bundled catalog is not copied into or merged destructively with this file. Saves use atomic
replacement and keep the previous version as `settings.json.bak`.
Invalid settings produce a visible error and disable switching; the original file
is not overwritten until you change an option.

Log: `%LOCALAPPDATA%\HeadsetAutoSwitch\app.log` (rotated at approximately 1 MB;
one previous log retained). Status also appears in Settings and the tray menu.

Login startup uses only the `HeadsetAutoSwitch` value under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, with a quoted path and
`--tray`. It is independent of the old Python shortcut. If you move the executable,
save the login preference again from its new location. Login starts the saved
enabled/disabled mode; it does not force switching on.

To remove: uncheck login startup, exit, then delete this app folder.
Its per-user settings/log folder can optionally be removed separately.

## Icon and logo

The original headset-and-toggle artwork is embedded in the executable, tray and
settings window; the tray uses a muted, left-position toggle when switching is
disabled. No separate image files are needed to run the app.

Reusable artwork is in `assets`: multi-resolution Windows icons (16 through 256
pixels), a transparent PNG mark, and `HeadsetAutoSwitch.Logo.png` with the wordmark.
To regenerate these assets from the drawing source, run
`.\tools\GenerateBranding.ps1`, then rebuild.

## Build and verification

Building the application needs no SDK downloads or NuGet packages. From Windows PowerShell in this
folder:

```powershell
.\build.ps1 -Test
```

The script uses Windows' 64-bit .NET Framework C# compiler, treats warnings as
errors, builds `dist\HeadsetAutoSwitch.exe`, and runs focused console tests for
report filtering, model restrictions, settings validation/round-trip/atomic saves,
cancellable native input reads using test pipes (not the headset), and learned
profile training, verification, receiver scoping and persistence.

### Build the installer

Install the authoring-only dependency [Inno Setup 6](https://jrsoftware.org/isinfo.php),
then exit the running app before rebuilding:

```powershell
winget install --id JRSoftware.InnoSetup --exact --scope user
.\build-installer.ps1
```

This builds the app and `dist\HeadsetAutoSwitch-Setup-x64.exe` using
`installer\HeadsetAutoSwitch.iss`. Use `-SkipBuild` after an existing app build,
or `-CompilerPath "C:\Path\To\ISCC.exe"` for a custom compiler location.
Product/installer version comes from `src\AssemblyInfo.cs`.

To run tests and build all release downloads, including the portable ZIP and
`SHA256SUMS.txt`, use:

```powershell
.\build-release.ps1
```

An optional `-ExpectedTag v1.0.0` verifies that the version being released matches
the source. GitHub Actions uses this command for CI builds and tagged releases.
See [Publishing and CI/CD](docs/PUBLISHING.md) for initial setup and release steps.

The optional lifecycle test requires no installed copy and no running app:

```powershell
.\tests\InstallerSmokeTest.ps1
```

It installs into a unique temporary directory, tests reinstallation and the
installed UI, then uninstalls. It temporarily exercises the current user's startup
registry entry and restores its original value in cleanup. It refuses to overwrite
an existing installed copy and checks that AppData settings remain unchanged.

Read-only hardware diagnostics:

```powershell
Start-Process .\dist\HeadsetAutoSwitch.exe -Wait -ArgumentList '--diagnostics', '"C:\Temp\headset-diagnostics.txt"'
```

Use an existing output directory. This enumerates playback IDs/default roles and
Logitech vendor HID metadata and checks COM interface availability. It does not
open a HID input stream, invoke audio switching, write settings, or register startup.

`--smoke-test` opens the real settings/tray UI with settings saves, monitoring,
and startup changes disabled, then exits automatically after five seconds.
`--tray` starts without opening Settings.

For an automated settings-window check, use Windows PowerShell:

```powershell
powershell.exe -NoProfile -File .\tests\SmokeTest.ps1
powershell.exe -NoProfile -File .\tests\SmokeTest.ps1 -Discovery
```

The discovery preview requires the test executable built by `-Test`; it cannot
capture HID input or save a profile. An optional `-ScreenshotPath` saves only
the app's window, not your desktop.

Build/tests, read-only enumeration, and UI smoke checks do not prove a live
power-event cutover. Actual headset switching and G Hub independence must be
checked separately after the old switcher is stopped.
