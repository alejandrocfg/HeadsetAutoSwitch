# Publishing Headset AutoSwitch

The local project has build/release automation ready, but creating a repository,
uploading source, changing visibility, and publishing a release are separate,
explicit actions. None of those happen when you run a local build.

## 1. Prepare the public source

The project uses the GNU General Public License version 3 only (`GPL-3.0-only`)
in `LICENSE`, with project copyright attributed to `alejandrocfg`. Keep the license and
copyright notices with source and binary distributions; both release packages
include the license automatically.

When distributing binaries, provide complete corresponding source under GPLv3,
including your modifications and the build/install scripts, as described in the
license. The Release workflow links to the exact tag's source archive on GitHub.
Keep that source available alongside the binary downloads. If you share binaries
elsewhere, supply equivalent access to their matching source there too. Private
changes you do not distribute do not need to be published.

If you previously shared a copy under MIT, the MIT permissions already granted
for that copy remain valid; changing the current license does not revoke them.

Review the source and default profiles for anything you do not want public.
`config\learned-profiles.json` intentionally contains portable HID report data,
not personal paths, audio endpoint IDs, or user preferences. Do not copy
`%LOCALAPPDATA%\HeadsetAutoSwitch\settings.json` or diagnostic logs into this repository.

`.gitignore` excludes `dist`, generated binaries/packages there, editor state,
logs, and local `settings.json` files. Keep source, assets, the installer script,
the default JSON, tests, and `.github\workflows` in Git.

Exit the running tray app, then verify the release locally:

```powershell
.\build-release.ps1 -ExpectedTag v1.0.0
```

Inno Setup 6 is the only additional packaging dependency (see the README).
This command runs tests and builds:

| Asset | Purpose |
| --- | --- |
| `dist\HeadsetAutoSwitch-Setup-x64.exe` | Per-user Windows installer |
| `dist\HeadsetAutoSwitch-win-x64.zip` | Portable app, separate default JSON, and documentation |
| `dist\SHA256SUMS.txt` | SHA-256 integrity hashes for both downloads |

Both the portable package and installer include `LICENSE`. The
separate default JSON remains editable; users must restart after editing it.
AppData overrides take precedence.

## 2. Create and push a private staging repository

Install Git and GitHub CLI if needed, and open PowerShell in this project folder.
Authenticate GitHub CLI under the account that should own the repository:

```powershell
gh auth login
git init -b main
git add .
git diff --cached --stat
git diff --cached --check
```

Review the staged files, particularly configuration and logs, before continuing.
Only run the following once you are satisfied with what will be uploaded:

```powershell
git commit -m "Prepare Headset AutoSwitch for public releases"
gh repo create HeadsetAutoSwitch --private --source=. --remote=origin --push
```

Choose another repository name if that name is already in use under your account.
Do not initialize the GitHub repository with another README when uploading this
existing project. Creating it privately first lets you check CI and repository
contents before making them public.

## 3. Check GitHub Actions

Open the repository's **Actions** tab and allow workflows if GitHub asks.
The **CI** workflow runs for pushes to `main`, pull requests, and manual
**Run workflow** requests. On a GitHub-hosted Windows runner it:

1. Uses the Windows .NET Framework compiler and locates Inno Setup, downloading a
   checksum-verified compiler installer only if missing.
2. Builds the application and runs hardware-independent tests.
3. Builds the installer, portable ZIP, and checksums, and validates the package contents.
4. Uploads a `headset-autoswitch-windows-x64` workflow artifact, retained for 14 days.

The headsets are not required on the runner. Live power switching, interactive UI
smoke checks, and the installer lifecycle test remain local/manual checks, not
claims made by CI. Workflow artifacts are for testing; use Releases for public downloads.

Actions are pinned to immutable commit SHAs. Pull requests use read-only repository
permissions and receive no publishing secrets. The release job requests
`contents: write` for GitHub's built-in `GITHUB_TOKEN`; no personal access token or
signing certificate is needed for unsigned releases. Organization policies may
require an administrator to allow the workflow/actions or release permission.

In repository **Settings > Rules > Rulesets**, consider protecting `main` and
requiring the **Build and test** check before merging. Restrict creation of `v*`
tags to trusted maintainers: pushing such a tag authorizes automatic publication.

## 4. Make it public

After checking the staged license, source, and a successful CI run, open
**Settings > General > Danger Zone > Change repository visibility > Public**.
Read GitHub's visibility warning before confirming.

The equivalent CLI command, run from this repository, is:

```powershell
gh repo edit --visibility public --accept-visibility-change-consequences
```

Add a short repository description, Windows/audio/headset topics, and enable
Issues if you want users to report problems. The README explains installation
and known limitations; the source does not promise universal receiver support.

## 5. Publish the first release

The current application version is `1.0.0.0`, corresponding to tag `v1.0.0`.
Make sure the versioned source and chosen license are committed and pushed, then:

```powershell
git tag -a v1.0.0 -m "Headset AutoSwitch 1.0.0"
git push origin v1.0.0
```

The **Release** workflow builds/tests the exact tagged commit, checks the tag
against `AssemblyFileVersion`, then creates a published GitHub Release with
generated notes and the three download assets. A failed build never reaches
the publishing job. You can edit the release notes afterward to explain changes,
supported/learned models, and any limitations.

Share your repository's **Releases** page, or its `/releases/latest` URL, rather
than a temporary Actions artifact. After the first release, you can add a
README download link using the actual repository URL.

## 6. Publish later versions

Update both version attributes in `src\AssemblyInfo.cs`, keeping the fourth
component zero. For example, `1.0.1.0` corresponds to `v1.0.1`. Update default
profiles and documentation as needed, and check a real headset locally if
power-report behavior changed.

```powershell
.\build-release.ps1 -ExpectedTag v1.0.1
git add .
git commit -m "Release 1.0.1"
git push origin main
```

Wait for CI, then tag the tested commit:

```powershell
git tag -a v1.0.1 -m "Headset AutoSwitch 1.0.1"
git push origin v1.0.1
```

Tags with a version different from the source fail before packaging. Do not
move a published tag or silently replace a published installer. Use a new version
for fixes. If a publishing step fails, inspect the Releases page before retrying,
because an existing release is not overwritten automatically.

## Trust and signing

Current EXE/installer downloads are unsigned. Windows SmartScreen may warn, even
when the files came from GitHub. State this plainly in release notes. SHA-256
checksums help detect a changed/corrupt download but do not replace code signing.

Code signing is a separate future setup requiring a signing identity or service.
Never commit private keys, certificate passwords, access tokens, or signing secrets.
