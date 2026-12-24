# Creaps Installer

**English** · [Türkçe](README.tr.md)

The shared, branded installer of the Creaps apps (Scrapbook, Painter, Tidy, Alchemy, Cutline, Capture, Bridge).
Each app ships as one small `<Name>-<version>-Setup.exe` with the same dark look (Painter's dark theme), the Creaps flame and the app's own icon:
one big Install button, the flame filling up while it installs, and an Open button at the end. Uninstalling uses the same design.

![Creaps Installer](docs/screens-en.png)

![Folder picker and update window](docs/picker-update-en.png)

## Features

- **Installs for all users:** asks once for administrator approval (UAC) and installs to `C:\Program Files\Creaps\<Name>` (another folder can be chosen). The app itself always runs as the normal user, also when opened from the installer. An older per-user install (0.0.1, `%LOCALAPPDATA%\Programs\Creaps`) is replaced cleanly; settings and data stay.
- **Start menu shortcut** (AppUserModelID `Creaps.<Name>`), desktop shortcut (on by default, your choice is kept on updates), "Apps & features" entry.
- **Own folder picker** in the same design and language when you change the install location; it warns about folders it can't write to.
- **Safe updates:** closes the running app (also from the tray), replaces the files and puts the previous version back if anything fails.
- **Runtime included:** downloads the .NET 10 Desktop Runtime from Microsoft when it is missing (the download's signature is checked).
- **Updates from GitHub:** the apps check their GitHub Releases (at most once a day, nothing but the request is sent); the installer downloads the new version, checks its SHA-256 and updates in place.
- **Clean uninstall:** removes files, shortcuts and the app's registry entries; your settings and data only if you ask.
- **English and Turkish**, picked from the Windows display language.
- **Small:** the app's files are packed as one LZMA stream with a 64 MB dictionary. Alchemy (232 MB installed) becomes a 58 MB setup (Inno Setup: 73 MB) and installs in about 5 seconds.
- **No raw Windows error dialogs:** problems are shown on a clear error screen with "Try again" and "Copy details", and written to a log.

## Installing an app

Download `<Name>-<version>-Setup.exe` from the app's release page and run it.

The setup files are not code-signed, so Windows SmartScreen may say "Windows protected your PC".
Click **More info → Run anyway**.

Requirements: Windows 10 or 11, 64-bit. The installer runs on .NET Framework 4.8, which is part of Windows 10 (1903+) and 11.

To uninstall, use **Settings → Apps** (or "Add or remove programs").

## Creaps Hub

`CreapsHub.exe` installs, updates, opens and removes all Creaps apps from one window. It is one portable file: download it from this repository's
latest release and run it. No installation is needed.

![Creaps Hub](docs/hub-en.png)

- **Apps:** every app as a card, showing its installed version and the latest release. **Install all** and **Update all** download every setup,
  check each one's SHA-256, then install them all after a single administrator prompt.
- **App page:** click a card. It shows the poster, the app's screenshots (click one to enlarge it; ←/→ to browse, Esc to close),
  its features and the release notes ("What's new"). The ⋯ menu has the install folder, repair and uninstall.
- **Where the data comes from:** the list of apps is `catalog.json` in this repository (the Hub has a copy built in for when it is offline).
  Versions and release notes come from each app's GitHub releases, and screenshots from each app's `docs/` folder (cached).
  The Hub reads what is installed from the apps' uninstall entries.
- **Waiting updates:** a red badge with their number on the taskbar button and the tray icon (on a Mac: Dock and menu bar), a red dot on the app in the tray panel.
  The Hub looks at the start and every three hours, also in the tray, and tries again after ten minutes when there was no connection.
- **Updates itself:** its version stands beside the logo. A click shows whether it is the latest, checks again, or offers the new version with its notes.
  **Update all** updates the apps first and the Hub last.
- **Opened from an app:** the Hub shows that app's update, or its own.
- The Hub sends nothing but its requests to GitHub. Its log and cache are in `%LOCALAPPDATA%\Creaps\Hub`.

### Creaps Hub on a Mac

Download `CreapsHub-<version>-Mac-arm64.dmg` (Apple Silicon) or `-x64.dmg` (Intel) from the latest release, open it and drag **Creaps Hub** to Applications.
Needs macOS 14 or later.

- It shows the same apps and pages. An app whose release has no Mac package yet says **Not on Mac yet**.
- **Installing:** the Hub downloads `<App>-<version>-Mac-<arm64|x64>.zip`, checks its SHA-256, unpacks it into a temporary folder, checks that it is the expected app,
  and moves it into `/Applications` (or `~/Applications` for a user without administrator rights). An open app is asked to quit first and is never forced;
  the old version stays until the new one is in place.
- **Apple Silicon or Intel:** the Hub looks at the Mac itself and takes the right package, for the apps and for its own updates. An Intel version found on Apple Silicon
  is replaced at its next update. If a release only has the other kind, the Hub says so and doesn't install it.
- **Removing** moves the app to the Trash; its settings and saved data only if you ask.
- **The first opening:** Creaps apps don't have a paid Apple certificate yet, so macOS stops the Hub, and each new version of an app, the first time.
  Choose **Done** in the warning, then **System Settings → Privacy & Security → Open Anyway**. The Hub marks its downloads the way a browser does,
  so this check also covers the apps it installs, and it shows these steps when they are needed.
- **Menu bar:** in the settings, "Keep in the menu bar when closed" gives a small panel with the installed apps; "Start at login" is there too.
- Settings and log: `~/Library/Application Support/Creaps/Hub`, cache: `~/Library/Caches/Creaps.Hub`. To remove the Hub, turn off "Start at login" and drag it to the Trash.

## For app developers

`creaps-pack` turns an app's publish folder and a `manifest.json` into the setup:

```
creaps-pack Installer\manifest.json --out Dist
```

It also writes `<Setup.exe>.sha256` for the GitHub release.
See **[docs/INTEGRATION.md](docs/INTEGRATION.md)** for the manifest fields, the new `Package.cmd`, per-app notes and
how an app uses updates (`shared/UpdateCheck.cs`, a C# 5 file the apps copy).

### Command line of a Setup.exe

| Switch | Meaning |
|---|---|
| `/silent` | No window. Exit code 0 = done, 1 = failed, 2 = cancelled. |
| `/dir=<folder>` | Install folder. |
| `/desktop`, `/nodesktop` | Desktop shortcut on/off (default: on for a new install, the earlier choice on an update). |
| `/lang=en` or `/lang=tr` | Language. |
| `/sandbox=<folder>` | Tests: install folder, shortcuts, data folders and registry are redirected under the folder and `HKCU\Software\Creaps\InstallerTest`. Nothing real is touched. |
| `--uninstall` | Uninstall (`CreapsSetup.exe` in the app folder). With `/silent`, add `/deletedata` to delete the user's data too. |
| `--update --repo <owner/repo> --version <v> [--relaunch]` | Used by the app: download that GitHub release, verify, update, restart the app. |

Log file: `%TEMP%\Creaps\<Name>-setup.log`.

## Building from source

Needs the .NET SDK (8 or newer); the .NET Framework 4.8 reference assemblies come from NuGet.

- `Build.cmd`: builds `CreapsSetup.exe` (the installer program) and `creaps-pack.exe` into `App\`. Output: `build.log`.
- `Build.cmd test`: a test build into `Tests\bin\` (not in git) whose setups accept `CREAPS_GITHUB_API`, for update tests against a local fake GitHub. Never publish setups made with it.
- `Package.cmd`: release build into `Dist\creaps-pack.exe`. Drop a `manifest.json` on it to build that app's setup right away.

Layout:

```
src\Setup     the installer (WPF, .NET Framework 4.8): window, install/upgrade/rollback, uninstall, runtime download
src\Pack      creaps-pack: packs the payload, sets the setup's icon and version info
src\Shared    manifest and payload format, used by both
src\Lzma      LZMA SDK by Igor Pavlov (public domain), unchanged
shared        UpdateCheck.cs: the update check every app copies
docs          integration guide and screenshots
```

The Mac Hub is in `Mac\` (Avalonia, .NET 10) and compiles the catalog, release check, download and app list code from `src\Hub\Core`.
`Mac/package.sh` builds the packages on a Mac; `.github/workflows/mac.yml` builds and tests it on GitHub. Self-tests: `dotnet build Mac/CreapsHub.Mac.csproj -p:SelfTest=true`,
then `--enginetest=<folder>` and `--shots=<folder>` (they also run on Windows; set `CREAPS_DATA_DIR`). `Mac/catalog.mac.json` holds the texts that differ on a Mac.
The installer (`Setup.exe`) and `creaps-pack` are for Windows only.

A packed setup is the installer program, then a small zip with the manifest, icon and file list, then all of the app's files
as one solid LZMA stream, and a 32-byte trailer that points to it. Packing a big app takes a couple of minutes and about 1 GB of RAM.
The app folder keeps a copy of the same program with only the manifest and the file list attached (`CreapsSetup.exe`, about 250 KB):
it uninstalls the app and applies updates.

## Third-party code

- **LZMA SDK** by Igor Pavlov (`src/Lzma`, from https://www.7-zip.org/sdk.html): placed in the public domain.

## License

© 2026 Onur AVCI. All rights reserved. See [LICENSE](LICENSE).
