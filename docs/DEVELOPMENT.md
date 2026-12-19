# Developing ResourceLens

ResourceLens is a .NET 10 Windows Forms tray app. Its dashboard is a local HTML/CSS/JS page (`ui/`) hosted in
WebView2, and its history is a SQLite database. The installer (`setup/`) is a small .NET Framework 4.8 app that
carries the main program compressed inside it.

## Build

Requirements: Windows 10/11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
build-setup.cmd
```

This runs `build-setup.ps1`, which:

1. publishes a trimmed, self-contained, single-file `publish\ResourceLens.exe` (about 47 MB; unused parts of .NET are removed);
2. gzips it into `dist\payload`;
3. builds `dist\ResourceLens-Setup.exe` (about 19 MB). .NET Framework 4.8 ships with Windows, so the installer needs nothing installed.

For day-to-day work, `dotnet build` produces a Debug build in `bin\Debug`.

## ARM64 (untested)

`build-setup-arm64.ps1` publishes `win-arm64` into `publish-arm64\` and puts it in the same installer project, giving
`dist\ResourceLens-Setup-arm64.exe`. It checks that the published exe is an ARM64 image. It was compiled and published on an
x64 PC; **nothing has been run on ARM64**. AMD ADL (an x64 driver library) is skipped by an architecture check
(`Sensors.Adl.Supported`). Native libraries: `e_sqlite3.dll` (SQLitePCLRaw lib 2.x/3.x) and `WebView2Loader.dll` both ship a
`win-arm64` build in their NuGet packages (machine type 0xAA64 verified); the other packages are managed. The installer still
requires Windows 11 on ARM.

## CI and releases (not verified until its first run)

`.github/workflows/build.yml` builds with `build-setup.ps1` on `windows-latest` for every push and pull request, runs
`--selftest` (`.github/scripts/run-selftest.ps1`; `--check` is not run on the runner: it needs a desktop and a real WebView2
window) and uploads the report and the installer. Pushing a tag `vX.Y.Z` (equal to `<Version>` in `ResourceLens.csproj`) also
makes a **draft** GitHub release with `ResourceLens-Setup.exe` and `ResourceLens-Setup.exe.sha256`; publishing it is a manual step.
Actions are pinned to commit SHAs; the token is read-only except in the release job. A self-test line that a runner genuinely cannot
pass goes into `.github/selftest-runner-allow.txt` (empty for now) with a comment saying why.

Signing (SignPath Foundation) is wired in but dormant: the release job signs only when the repository secret `SIGNPATH_API_TOKEN`
and the variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG`,
`SIGNPATH_APP_ARTIFACT_CONFIGURATION_SLUG` and `SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` exist (optional: `SIGNPATH_EXPECTED_SIGNER`, default
`SignPath Foundation`). It signs **both** files in two stages, in the same job: publish and sign `ResourceLens.exe`
(`build-setup.ps1 -PublishOnly`), then build the installer around the signed file (`build-setup.ps1 -AppExe <signed exe>`) and sign it;
each request waits for a manual approval. Steps for the owner: apply to SignPath Foundation (OSS), enable MFA on GitHub and SignPath,
create the project with **two** artifact configurations (a zip holding `ResourceLens.exe`, and a zip holding `ResourceLens-Setup.exe`;
examples in `CODE_SIGNING_POLICY.md`), set the origin to this repository and the release signing policy to require manual approval,
add the secret and variables, then approve both requests of each release in SignPath. The two DLLs the program unpacks to
`%TEMP%` (`e_sqlite3.dll`, `WebView2Loader.dll`) are not signed by the project. See `CODE_SIGNING_POLICY.md`. Every part of this is untested.

## Update notice

Off by default (`UpdateCheck`). With the switch on, `src/UpdateChecker.cs` is the only code that makes the one HTTPS request
(`GET https://api.github.com/repos/AL-Bassam/ResourceLens/releases/latest`, at most every 7 days, 10 s timeout, 256 KB cap, no
redirect off that host, generic `ResourceLens/<version>` agent). It only compares versions and can open a release page of this
repository in the browser; it never downloads or runs anything. `--selftest` covers it with fixed JSON samples and a fake sender
(no network). A test data folder (`RESOURCELENS_DATADIR`) never reaches GitHub unless `RESOURCELENS_UPDATE_LIVE=1` is set; with it,
`--check` makes exactly one real request when it exercises "Check now".

## Test switches

| Switch | What it does |
|---|---|
| `--check=report.txt` | Full release check: calls every API method the window uses and serializes it the same way, writes both exports, opens every page in the real window, records JavaScript errors and takes pictures. It also checks that bad input is refused, that a paused recorder writes nothing while the modules keep running, and that the page cannot leave the app (`leave the app:` line). Run it with `RESOURCELENS_DATADIR` pointing at a copy of the data. |
| `--check=… --shots --check-size=1440x900` | Same, plus a picture of every page at a fixed window size. The README screenshots are made this way. |
| `--selftest` | Compares the native readers (processes, memory, CPU) with .NET's own APIs; checks input validation, the recording pause, the elevated helper without elevation (refusals and dry runs only, nothing is started or stopped) and the history backup before a schema change (on a made-up database in `%TEMP%`). |
| `--bench` | Measures the cost of each sampling component. |
| `--probe-sensors [--acpi=on\|off]` | Lists the sensor sources and GPU adapters found, with three readings, in `%TEMP%\resourcelens-sensors.txt`. Says whether the PC has a battery and whether the ACPI thermal zone is read. |
| `--selftest-admin [--test-service=<name>]` | Tests per-process network (ETW) and the elevated helper; needs administrator rights. A real service is started or stopped, and its startup type changed and restored, only when one is named. The phase 5 operations run for real on targets the test makes itself (a made-up HKLM Run value and all-users shortcut, a firewall rule for finger/tracert/pathping, a loopback connection of its own) and everything is put back. It never creates or removes a logon task: an old elevated logon task left by 1.4.x is only read, and its removal is run as a dry run. The report goes to `%TEMP%\resourcelens-selftest-admin.txt` only, as a new file (not through a link or junction). |
| `--startup-trace=<file>` | Writes when each startup step finished (milliseconds since the process started). |
| `--mcp` | A read-only [MCP](https://modelcontextprotocol.io) server over stdin/stdout, for an AI client that starts it as a child process, see "MCP server" below. Must be the first argument. Off until *Settings → Privacy → MCP server* is switched on (else it prints one line on stderr, answers the first request with one JSON-RPC error and exits with code 3). It runs next to the normal app, opens `history.db` read-only and never creates or changes a file. Test it with `RESOURCELENS_DATADIR` set to a copy of the data. |
| `--exit` | Asks the running copy to shut down cleanly (used by the installer). Waits for every `ResourceLens` process to end, including ones in other data folders. |
| `--uninstall [--quiet]` | What *Installed apps* runs. |
| `--devserver` (Debug only) | Serves the UI from `ui/` on disk at `http://localhost:5178` (or `RESOURCELENS_DEVPORT`) for fast UI work. |

Not a test switch: `--elevated-op <op> [arg]` is the short-lived elevated helper (one action from a fixed list, then it
exits; the result is its exit code). It must be the first argument. See `ARCHITECTURE.md` section 9.

An elevated process refuses `--check`, `--check-size`, `--shots`, `--startup-trace`, `--selftest`, `--bench`,
`--probe-sensors`, `--acpi` and `--devserver` (exit code 2, one line in `errors.log`): they write to a path from the
command line or load the UI from disk. Run them from a normal, unelevated prompt. A new switch that writes a file or
loads anything from a path belongs in `ElevatedStart.RefusedSwitch`.

Reports are written to `%TEMP%`.

`RESOURCELENS_DATADIR=<folder>` makes a run use its own data folder and its own single-instance scope. Such a test run
never touches the installed copy's autostart entry.

`RESOURCELENS_TEST_SENSORS` (Debug builds only) simulates other hardware: `basic` skips the vendor libraries (AMD ADL,
Lenovo WMI), which is what a typical Intel or NVIDIA PC has; `none` disables sensors entirely, as in a virtual machine.
Combine it with `--check` to see how every page behaves without those readings.

## Hardware notes

- Usage data comes from documented Windows interfaces (`NtQuerySystemInformation`, PDH counters with English names,
  ETW), so it does not depend on the hardware vendor or the Windows display language.
- GPUs are enumerated through D3DKMT, which gives each adapter's LUID; the PDH `GPU Engine` and `GPU Adapter Memory`
  instances carry the same LUID, which is how utilization, memory and temperature are matched per GPU. Compute-only
  adapters (NPUs), virtual displays and the Basic Render Driver are skipped.
- Temperatures: AMD ADL (Radeon GPUs and Ryzen APUs), D3DKMT adapter performance data (any GPU whose WDDM 2.4+ driver
  reports it), Lenovo GameZone WMI (administrator), and ACPI thermal zones as the last resort for the CPU. Accurate
  per-core CPU temperatures would need a kernel driver, which the project deliberately avoids.
- NVIDIA's NVML is not used: polling it keeps a laptop's discrete GPU awake, and D3DKMT already provides its
  temperature and clocks.
- The main build is x64. On Windows 11 on ARM it runs under emulation (untested); the installer refuses Windows 10 on ARM. An ARM64 build exists (`build-setup-arm64.ps1`, see "ARM64" above): untested.

> **Running from inside another app:** an app packaged with MSIX (for example the Claude desktop app, or a Store
> messaging app) redirects `%LOCALAPPDATA%` writes from programs it starts into its own private storage. ResourceLens
> detects this at startup (`src/Sandbox.cs`) and relaunches itself outside the container through WMI. Test runs with
> `RESOURCELENS_DATADIR` are left where they are.

## Layout

| File | Role |
|---|---|
| `src/Program.cs` | Entry point, single instance, command-line modes |
| `src/TrayApp.cs` | Tray icon, window, overlay, recorder watchdog, restarts |
| `src/Collector.cs` | Sampling: per app and per process, the active window, alerts |
| `src/ProcessScanner.cs` | All processes in one `NtQuerySystemInformation` call |
| `src/ProcessDetails.cs` | What each process is, from its command line (tab, GPU process, service, script…), with secrets hidden |
| `src/PdhCounters.cs` | Disk, network and GPU through PDH counters (independent of the Windows language) |
| `src/NetworkEtw.cs` | Per-process network through ETW (administrator) |
| `src/Sensors.cs`, `src/SensorHub.cs` | Temperatures, clocks and power (AMD ADL, D3DKMT, Lenovo WMI, ACPI), read on one shared thread |
| `src/Store.cs`, `src/StoreRepair.cs` | SQLite storage, rollups and retention; integrity checks and automatic repair |
| `src/Queries.cs`, `src/QueriesDetail.cs` | Time series, moments, per-process detail, insights |
| `src/McpServer.cs`, `src/McpTools.cs`, `ui/mcp.js` | The MCP server (JSON-RPC over stdio, protocol `2025-06-18`) and its six read-only tools (`overview`, `processes`, `history`, `events`, `services`, `startup`); the Settings row |
| `src/Exporter.cs`, `src/SystemInfo.cs` | The AI-ready JSON report and CSV |
| `src/PerfMonitor.cs`, `src/HardwareInfo.cs` | The Performance page: 1-second samples, hardware details |
| `src/TaskManager.cs` | End task, priority, startup apps, services |
| `src/ModSys*.cs`, `src/TcpClose.cs`, `ui/startup.js`, `ui/services.js`, `ui/sys.css` | Services, startup and network management: deleting and restoring the user's own startup items, scheduled tasks (read-only), service start types, closing a TCP connection |
| `src/ModDisk*.cs`, `ui/disk.*` | Disk health (on request only): the driver rule (`DiskDriverFilter`), the one class that queries a disk (`DiskIo`, read-only NVMe log 02h / ATA SMART), the parsers, and the Disks page |
| `src/Features.cs` | Add-on modules: each one registers itself, receives every sample and keeps its data in `features.db` |
| `src/ModNet*.cs`, `ui/network.*` | Network monitor: live connections, usage, first-connection alerts, firewall blocking |
| `src/ModRules*.cs`, `ui/rules.*` | Process control: rules, ProBalance, power plans |
| `src/ModCounters*.cs`, `ui/counters.*` | Performance counters: browser, live chart, recording |
| `src/OverlayWindow.cs`, `src/HotkeyWindow.cs` | The gaming overlay and its hotkey |
| `src/MainForm.cs`, `src/Api.cs` | The WebView2 window and its bridge to the page |
| `src/Autostart.cs`, `src/Uninstaller.cs`, `src/Sandbox.cs` | Autostart (the Run key only; finds and, on the user's click, removes the elevated logon task 1.4.x left), uninstall, container detection |
| `src/ElevatedStart.cs` | What an elevated start refuses, and the fixed-path report write of `--selftest-admin` |
| `src/ElevatedHelper.cs`, `src/ElevatedClient.cs` | The short-lived elevated helper (`--elevated-op`): its fixed list of operations, and how the app starts it |
| `src/UpdateChecker.cs`, `src/TrayUpdate.cs`, `ui/update.js` | The optional update notice (off by default; the only code allowed to make an HTTP request) and its Settings row |
| `src/ModProcPolicy.cs` | The process policy: which processes ResourceLens may end or change (your own, never critical, session 0 or another user's), also when it runs as administrator |
| `src/ServiceControl.cs` | Which services may be started or stopped, and doing it through the Service Control Manager |
| `src/StoreBackup.cs` | Schema version, and a checked backup of `history.db` before any schema change |
| `src/RecordingPause.cs` | Pausing the recording (15 minutes, 1 hour, until restart, until resumed) |
| `src/StartupTrace.cs` | Startup timing marks (`--startup-trace`) |
| `ui/safety.*` | Pause control, privacy card, ACPI choice and notice, history backups, protected services |
| `src/AppCheck.cs`, `src/AppCheckMcp.cs`, `src/AppCheckDisk.cs` | The `--check` release check |
| `src/SelfTest.cs`, `src/SelfTestSafety.cs`, `src/SelfTestMcp.cs`, `src/SelfTestDisk.cs`, `src/SelfTestSecurity.cs`, `src/SelfTestUpdate.cs` | `--selftest` (the MCP part starts `--mcp` as a child on a copy of `history.db` and runs the leak check; the disk part tests the driver rule and the parsers on made-up values and reads the health of the disks the rule allows), `--selftest-admin`, `--bench`, `--probe-sensors` |
| `setup/` | The installer |
| `ui/` | The dashboard: HTML/CSS/JS, ECharts and the IBM Plex Sans Arabic font, all local |

## MCP server

`ResourceLens.exe --mcp` lets an AI client (started by you, such as Claude) ask about the recorded history. It is off
until *Settings → Privacy → Read-only MCP server* is switched on and saved. A client config looks like this (the exact
file and keys depend on the client; **tested here only with the test client in `--selftest`, not with a real client**):

```json
{ "mcpServers": { "resourcelens": { "command": "C:\\Program Files\\ResourceLens\\ResourceLens.exe", "args": ["--mcp"] } } }
```

Use the path shown in the Settings row. The server speaks JSON-RPC 2.0, one JSON message per line on stdin and stdout
(protocol revision `2025-06-18`; `2025-03-26` and `2024-11-05` are also accepted), and exits when stdin closes. It
listens on no port and makes no request. It runs next to the normal app, reads `history.db` read-only
(`features.db` is not opened) and never creates, migrates or writes a file in the data folder (`RESOURCELENS_DATADIR`
is honoured, as in the app).

| Tool | Gives | Bounds |
|---|---|---|
| `overview` | Newest sample; summary of a range (averages, peaks, byte totals) | range ≤ 31 days |
| `processes` | Top applications by memory, CPU, GPU, disk or network; memory growth trend | ≤ 50 rows, range ≤ 31 days |
| `history` | System metrics as 10–200 evenly spaced points | range ≤ 31 days |
| `events` | Alerts (memory, CPU, temperature) with the top applications at that moment | ≤ 100 rows, range ≤ 31 days |
| `services` | Listing of Windows services (name, display name, description, state, start type) | ≤ 500 rows |
| `startup` | Startup items (name, description, publisher, file name, where registered, enabled) | — |

Every field of every answer is named in `src/McpTools.cs`; nothing else is passed through. Never in an answer: window
titles, command lines, network addresses (no tool reads connections), anything from the `strings` table, full file
paths (file names only), the data folder or exe path. `--selftest` checks this on a copy of your history with planted
canary rows and every title and command line in the file.

## Data

`%LOCALAPPDATA%\ResourceLens`:

| File | Contents |
|---|---|
| `history.db` | The recorder's database. Tables: `sys` (one row per snapshot), `proc` (per app), `inst` and `iproc` (per process), `names`, `strings`, `events`. |
| `features.db` | The add-on modules' data. |
| `settings.json` | Settings. |
| `errors.log` | Errors, if any. |
| `history.backup-v<N>-<yyyyMMdd-HHmmss>.db` | A copy of `history.db` taken before a schema change (the two newest are kept). Can be deleted from Settings → Data. |
| `elevated.log` (`elevated.old.log`) | Every request the app made to the elevated helper and its result. |
