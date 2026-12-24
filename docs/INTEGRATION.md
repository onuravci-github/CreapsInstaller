# Moving an app to the Creaps Installer

Every Creaps app ships with the same installer: one `<Name>-<version>-Setup.exe`, built by `creaps-pack` from the app's
publish folder and a small `manifest.json`. This replaces the Inno Setup script (`Installer\<Name>.iss`) and makes
`Package.cmd` a few lines long.

What the installer does for every app, with nothing to write in the app:

- machine-wide install to `C:\Program Files\Creaps\<Name>` after one UAC prompt (setup, update and uninstall elevate
  themselves; the app always starts as the normal user, also from "Open <App>" and after an update); "Change" opens the
  installer's own folder picker (same design and language, warns about folders it can't write to)
- moving from 0.0.1: a per-user install (`%LOCALAPPDATA%\Programs\Creaps\<Name>` + HKCU uninstall entry) is closed and
  removed with its shortcuts after the new install succeeds; the user's settings and data stay
- Start menu shortcut for all users with AppUserModelID `Creaps.<Name>`; "Create desktop shortcut" is on by default, and an update keeps
  the user's earlier choice (a desktop shortcut the user deleted is not brought back)
- "Apps & features" entry for all users (`HKLM\...\Uninstall\Creaps.<Name>`): publisher Creaps, icon, size, version;
  the uninstaller is `<install folder>\CreapsSetup.exe --uninstall` (the same small program also applies updates)
- upgrade over an existing install: closes the running app (also from the tray) politely, then by force;
  if anything fails, the previous version is put back
- .NET 10 Desktop Runtime: downloaded from Microsoft (signature checked) and installed if missing (one UAC prompt);
  .NET Framework 4.7.2 check for Bridge
- uninstall: files, shortcuts, uninstall entry, the registry keys/values and Run values listed in the manifest;
  the user's data only when the user ticks "Also delete my settings and data"
- English/Turkish from the Windows display language, switchable on the first screen
- the Setup.exe gets the app's icon and version info (Explorer, Task Manager), and creaps-pack writes `<Setup.exe>.sha256` next to it
- in-app updates from GitHub Releases (section 6)

## 1. Get creaps-pack

Build it once: double-click `CreapsInstaller\Package.cmd`. It writes `CreapsInstaller\Dist\creaps-pack.exe`
(the installer program is built into it, so this single file is all an app needs).

If the repos are cloned side by side, an app finds it at `..\CreapsInstaller\Dist\creaps-pack.exe`.
Otherwise set the environment variable `CREAPS_PACK` to its full path.

## 2. Add `Installer\manifest.json`

```json
{
  "id": "Creaps.Scrapbook",
  "name": "Scrapbook",
  "version": "0.0.1",
  "exe": "Scrapbook.exe",
  "description": {
    "en": "An infinite-canvas notebook for notes, photos and reminders.",
    "tr": "<the same line in Turkish>"
  },
  "icon": "../app.ico",
  "runtime": "net10-desktop",
  "source": "../Dist/publish",
  "quitArgs": "--quit",
  "runValues": [ "Creaps.Scrapbook" ],
  "updateRepo": "onuravci-github/Scrapbook",
  "dataFolders": [ "%APPDATA%\\Creaps\\Scrapbook", "%LOCALAPPDATA%\\Creaps\\Scrapbook" ]
}
```

Paths are relative to `manifest.json`. JSON needs `\\` for a backslash. Lines starting with `//` are allowed as comments.

### Fields

| Field | Required | What it does |
|---|---|---|
| `id` | yes | `Creaps.<Name>`. Uninstall entry name and the shortcut's AppUserModelID. Never change it after release. |
| `name` | yes | Display name and install folder name. |
| `version` | yes | Shown on the welcome screen and in "Apps & features"; decides Install / Update / Reinstall. |
| `exe` | yes | Main executable, relative to the install folder. The shortcut and "Open <App>" start it. |
| `description` | yes | One line per language (`en`, `tr`), shown under the app name. Keep it under ~60 characters. |
| `icon` | yes | The app's `.ico` (256 px frame recommended). Shown on the welcome screen and used as Setup.exe's icon. |
| `runtime` | yes | `net10-desktop` (framework-dependent .NET 10 WPF/WinForms), `netfx472` (Bridge) or `none` (self-contained). |
| `source` | yes* | The publish folder. *Or pass `--source` to creaps-pack. |
| `exclude` | no | Wildcards left out of the payload, e.g. `["*.lib", "DirectML.Debug.dll"]`. `*.pdb`, `*.log`, `*.old` are always left out. |
| `include` | no | More folders to ship: `[{ "source": "../deps/ffmpeg", "target": "ffmpeg" }]`. |
| `quitArgs` | no | Arguments that make a running instance exit cleanly (saving its work), e.g. `--quit`. Used only when the app is running. Without it the installer sends WM_CLOSE to the app's windows, then ends the process. |
| `processes` | no | Not needed in most cases: everything running from the install folder is closed anyway. |
| `conflicts` | no | Programs that must not run at the same time; the welcome screen shows the message, the program is never closed. `[{ "process": "Kopru.exe", "message": { "en": "...", "tr": "..." } }]` (`Kopru.exe` is the legacy process name of Bridge's predecessor). |
| `afterInstall` | no | Arguments the installer runs the installed exe with, e.g. `--register` (right-click menus, file types). |
| `beforeUninstall` | no | Arguments run before removing files, e.g. `--unregister`. |
| `runValues` | no | Value names under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` the app creates ("start with Windows"); removed on uninstall. |
| `registryKeys` | no | Whole keys the app creates, e.g. `"HKCU\\Software\\Classes\\Creaps.Painter.Image"`; deleted on uninstall. HKCU only. |
| `registryValues` | no | Single values under shared keys: `[{ "key": "HKCU\\Software\\Classes\\.png\\OpenWithProgids", "name": "Creaps.Painter.Image" }]`. |
| `dataFolders` | no | The user's settings/data. Listed on the uninstall screen and deleted only if the user asks. |
| `updateRepo` | no | `owner/repo` whose GitHub Releases carry the app's updates: `onuravci-github/<Name>`. Without it the app gets no updates. |
| `accent` | no | Not used (every app uses the same Creaps colors). |

The installer itself never writes the app's own registry entries. Right-click menus, file types and "start with Windows"
belong to the app (`afterInstall` / settings); the manifest only tells the uninstaller what to clean up.

## 3. Replace `Package.cmd`

```bat
@echo off
rem Release build without test code, then Dist\<Name>-<version>-Setup.exe with the Creaps Installer.
setlocal
cd /d "%~dp0"
dotnet publish -c Release -o Dist\publish -p:NoTests=true > package.log 2>&1 || goto failed
set PACK=%CREAPS_PACK%
if "%PACK%"=="" set PACK=%~dp0..\CreapsInstaller\Dist\creaps-pack.exe
if not exist "%PACK%" (echo creaps-pack.exe not found. Run CreapsInstaller\Package.cmd first. & goto failed)
"%PACK%" Installer\manifest.json --out Dist >> package.log 2>&1 || goto failed
echo OK: Dist folder
goto end
:failed
echo FAILED - see package.log
:end
if "%~1"=="" pause
```

Then delete `Installer\<Name>.iss` (and `Strings.tr.iss`, if any). Inno Setup is no longer needed.

## 4. Test without touching the real install

```bat
Dist\Scrapbook-0.0.1-Setup.exe /silent /sandbox=%TEMP%\setup-test
%TEMP%\setup-test\Programs\Creaps\Scrapbook\CreapsSetup.exe --uninstall /silent /sandbox=%TEMP%\setup-test
```

A sandbox run never asks for administrator rights. With `/sandbox` the install folder, shortcuts, data folders and registry entries all go under that folder and a registry
key of its own below `HKCU\Software\Creaps\InstallerTest` (named after the sandbox folder, so test runs with different
sandbox folders never touch each other; all processes of one test use the same key). To choose the key yourself, set
`CREAPS_SANDBOX_KEY`, e.g. `Software\Creaps\InstallerTest\scrapbook-tests` (it must be below that key). A sandbox
uninstall removes its registry key again. `afterInstall`/`beforeUninstall` are skipped and the app is started with
`CREAPS_DATA_DIR` pointing into the sandbox. Exit code: 0 done, 1 failed, 2 cancelled. The log is
`%TEMP%\Creaps\<Name>-setup.log` (sandboxed: `<sandbox>\Temp\Creaps\`).

Other switches: `/dir=<folder>`, `/desktop` or `/nodesktop`, `/lang=en|tr`, `/deletedata` (with silent uninstall).

## 5. Per app

What each app's current Inno script does, translated to manifest fields. Check against the app before switching.
Every app also gets `"updateRepo": "onuravci-github/<Name>"`.

| App | Fields to fill |
|---|---|
| **Scrapbook** | `quitArgs: "--quit"`, `runValues: ["Creaps.Scrapbook"]`, data `%APPDATA%\Creaps\Scrapbook` + `%LOCALAPPDATA%\Creaps\Scrapbook` |
| **Painter** | `afterInstall: "--register"`, `beforeUninstall: "--unregister"`, `exclude: ["*.lib", "DirectML.Debug.dll"]`; `registryKeys`: `Creaps.Painter.Image`, `Creaps.Painter.Project`, `Applications\Painter.exe` and every `SystemFileAssociations\.<ext>\shell\Creaps.Painter.Edit` / `.Resize` under `HKCU\Software\Classes` (copy the full list from `Painter.iss [Registry]`); `registryValues`: each `.<ext>\OpenWithProgids` → `Creaps.Painter.Image` / `Creaps.Painter.Project`; data `%APPDATA%\Creaps\Painter` + `%LOCALAPPDATA%\Creaps\Painter` (models). `/NOSHELLREG` is no longer needed for tests: the sandbox skips `--register`. |
| **Tidy** | `runValues: ["Creaps.Tidy"]`, data and cache folders as in `Tidy.iss` (`DataDir`, `CacheDir`). Add `quitArgs` if Tidy has a quit switch (it runs in the tray). |
| **Alchemy** | The right-click "Convert with Alchemy" entry is written by Inno today (optional task). Move it into the app (`--register` / `--unregister`, or a setting) and list `registryKeys`: `HKCU\Software\Classes\*\shell\Creaps.Alchemy`, `HKCU\Software\Classes\Directory\shell\Creaps.Alchemy`. `Software\Creaps\Alchemy` (SetupLanguage) is no longer needed. If ffmpeg ships in the setup: `include: [{ "source": "../deps/ffmpeg", "target": "ffmpeg" }]`. Data `%APPDATA%\Creaps\Alchemy` + `%LOCALAPPDATA%\Creaps\Alchemy`; the shared `%LOCALAPPDATA%\Creaps\ffmpeg` is never listed (other apps use it). |
| **Cutline** | `include`: `../deps/ffmpeg` → `ffmpeg`, `../deps/ai` → `ai`; `cutline-cli.exe` comes with the publish folder. Data `%APPDATA%\Creaps\Cutline` + `%LOCALAPPDATA%\Creaps\Cutline`. |
| **Capture** | `quitArgs: "--quit"`, `runValues: ["Creaps.Capture"]`, `include: [{ "source": "../deps/ffmpeg", "target": "ffmpeg" }]`, data `%APPDATA%\Creaps\Capture` + `%LOCALAPPDATA%\Creaps\Capture`. |
| **Bridge** | `runtime: "netfx472"`, `runValues: ["Creaps.Bridge"]`, data `%LOCALAPPDATA%\Creaps\Bridge`, `conflicts: [{ "process": "Kopru.exe", ... }]` (`Kopru.exe` is the legacy process name of Bridge's predecessor; text as in `Bridge.iss`). Bridge has no quit switch: it is closed with WM_CLOSE, then ended. |

## 6. How to use updates in an app

The app only checks and asks; downloading, verifying and installing is done by the Creaps Installer.

**Publishing a version** (every app the same way):

- Repo `https://github.com/onuravci-github/<Name>`, tag `v<version>` (e.g. `v0.0.2`), release title `<Name> <version>`.
- Release notes: English first, then a `## Türkçe` section (the app shows the part in its UI language).
- Assets: `<Name>-<version>-Setup.exe` and `<Name>-<version>-Setup.exe.sha256` (both made by `Package.cmd`).
  Drafts and pre-releases are never offered.

**In the app:**

1. Copy `CreapsInstaller\shared\UpdateCheck.cs` into the project unchanged (C# 5, BCL only: builds in Bridge's csc build
   and in the .NET 10 apps). Namespace `Creaps.Updates`.
2. At start-up: `var app = UpdateCheck.FindInstalled(AppDomain.CurrentDomain.BaseDirectory);`
   It returns `null` for a dev build (no `CreapsSetup.exe` next to the exe): hide the "Check for updates" button.
3. Automatic check: a few seconds after start, on a background thread, when
   `UpdateCheck.ShouldCheckAutomatically(settings.LastUpdateCheckUtc, settings.CheckForUpdatesAutomatically)` is true
   (setting on by default; at most once per 24 hours). Save `DateTime.UtcNow` as the last check time afterwards.
4. `var info = UpdateCheck.CheckLatest(app);` then:

   | `info.Status` | Automatic check | "Check for updates" button |
   |---|---|---|
   | `Available` | Notification "<Name> <version> is ready": What's new (`info.Notes(lang)`), Update, Later, Skip this version (skip only if `info.Version` != the skipped version) | Same notification |
   | `UpToDate` | nothing | "You're up to date" |
   | `NotFound`, `RateLimited`, `Offline`, `Failed` | nothing | A short, calm message (e.g. "Couldn't check for updates. Try again later.") |

   `info.Message` is an English diagnostic line for the app's log, never for the UI.
5. "Update": `UpdateCheck.LaunchUpdate(app, info.Version, true)` starts
   `CreapsSetup.exe --update --repo <updateRepo> --version <v> --relaunch` and returns at once. The app may stay open: the
   installer closes it gently (`quitArgs`, then WM_CLOSE), updates, and starts it again. Settings and data are kept.

The request to GitHub is `GET https://api.github.com/repos/<owner>/<repo>/releases/latest` with only
`Accept: application/vnd.github+json` and `User-Agent: Creaps-<Name>/<version>`. No IDs, no telemetry.

**What the installer does with `--update`:** runs from a temp copy; small progress window in the installer's design;
asks GitHub for that tag; the assets must be release downloads of exactly that repo (HTTPS); downloads Setup.exe and
`.sha256` into a fresh temp folder; refuses and deletes the download when the SHA-256 doesn't match or the package is not
the same app id and version; then the normal upgrade with rollback; relaunches the app; deletes everything it downloaded.
The repo must match the installed manifest's `updateRepo`. Errors appear on the same branded error screen
("Try again", "Copy details", "Close") and in the log; `/silent` gives exit code 0/1 only.

**Testing updates without GitHub:**

- In the app: set `UpdateCheck.ApiBase` and `UpdateCheck.DownloadBase` to a local server (`http://localhost:<port>`;
  plain HTTP is accepted only from localhost).
- The installer side: setups made with the normal `Dist\creaps-pack.exe` always talk to the real GitHub. For tests, run
  `CreapsInstaller\Build.cmd test`: it writes a test build of `creaps-pack.exe` and `CreapsSetup.exe` to
  `CreapsInstaller\Tests\bin\` (not in git). Setups packed with that `creaps-pack.exe` read `CREAPS_GITHUB_API`
  (e.g. `http://localhost:49601`) and use it for both the API and the downloads. Never publish those setups.
- A fake GitHub server for local tests: `CreapsInstaller\Tests\UpdateTests` (`UpdateTests.exe serve <port> <folder>`;
  local only, not in git). The folder holds `<owner>/<repo>/release.json` (GitHub's release JSON, `{BASE}` is replaced by
  the server address) and `<owner>/<repo>/download/v<version>/<files>`.
- An update leaves nothing behind: the previous version's folder (`.<Name>.old-*`, still held by the `CreapsSetup.exe`
  that waits for a silent update) is removed a few seconds after the update ends, and any such leftover is also removed
  by the next install, update or uninstall.

## 7. The Creaps Hub (`catalog.json`)

The Hub lists the apps in `catalog.json` at the root of this repository. It reads the file from GitHub (`main` branch)
and caches it; a new version takes effect at the Hub's next start. Without a connection the Hub uses its built-in copy,
which is the file as it was when the Hub was built.

Per app:

| Field | Meaning |
|---|---|
| `id` | The uninstall entry name, `Creaps.<Name>` (the manifest's `id`). The Hub reads the installed version and folder from it. |
| `name`, `repo`, `branch` | The release is the latest one of `repo`; its assets must be `<name>-<version>-Setup.exe` and `.sha256`, as for in-app updates. |
| `glow` | The card's glow color. |
| `description`, `about` | Short (card) and long (page) text, `en` and `tr`. |
| `features` | 4-5 items: a Segoe MDL2 `glyph`, plus `title` and `text` in `en` and `tr`. |
| `screenshots` | Paths in the repository (usually `docs/...png`) per language, up to 4. They are shown in this order. |
| `conflicts` | Optional: processes to warn about while they run (Bridge: `Kopru`). |
| `video` | Optional: a repository path or HTTPS URL of a short MP4. Shows the "Watch video" button on the page. |

Icons and posters are built into the Hub (`src/Hub/Assets/<Name>.png`, `<Name>-poster.jpg`, 960×540). An app added later without them
shows its glow in their place (and its icon, once one is added).

Release notes: the release body. Lines starting with `- ` become bullet points, `#` headings are skipped, and a `## Türkçe` section is the Turkish text.

**Opening the Hub from an app** (from Hub 0.1.7 on): the Hub shows the app's page with "What's new" when that app has an update, else its own update.
Windows: nothing to do, `CreapsLinks.OpenHub()` is enough, the Hub sees which program started it (`--show=Creaps.<Name>` says it directly).
Mac: open `creapshub://show/Creaps.<Name>` (`/usr/bin/open` with that address); if that fails (an older Hub), `open -b Creaps.Hub` as before.

The Hub's own update: a release of this repository with the assets `CreapsHub.exe` and `CreapsHub.exe.sha256` (`Package.cmd` puts both in `Dist\`).

## Notes

- Elevation and the app's own registry entries: setup runs elevated as the same user who approved the UAC prompt, so
  `runValues`, `registryKeys`, `registryValues` and `afterInstall`/`beforeUninstall` still act on that user's HKCU. An app
  must not need administrator rights itself.

- In-app updates: the installed `CreapsSetup.exe` downloads and verifies the new setup. If that setup carries a newer
  installer engine (`installerVersion`, written by creaps-pack from 0.0.4), it installs itself, so engine fixes reach
  updates too. Apps installed with 0.0.1 can't update themselves into `Program Files` (that engine never asked for
  administrator rights): update them once with the Creaps Hub or the setup from the release page.
- The install folder belongs to the app: anything in it is replaced on update and removed on uninstall.
  Keep user data in `%APPDATA%\Creaps\<Name>` / `%LOCALAPPDATA%\Creaps\<Name>`.
- An app must not ship its own `CreapsSetup.exe` / `CreapsSetup.json` (creaps-pack refuses).
- Payload compression is one solid LZMA stream (LZMA SDK, 64 MB dictionary), smaller than Inno Setup's:
  Alchemy (232 MB installed) packs to 58.3 MB (Inno: 72.6 MB) in about 2 minutes and installs in about 5 seconds.
  Packing needs about 1 GB of RAM for big apps.
- Setup.exe is not code-signed, like the apps: SmartScreen shows "Windows protected your PC" → **More info → Run anyway**.
