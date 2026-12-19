<div align="center">

<img src="assets/app.png" width="80" alt="">

# ResourceLens

Resource usage history for Windows: CPU, memory, disk, network, GPU and temperatures, per application and per process.

[Download](https://github.com/AL-Bassam/ResourceLens/releases/latest) · [العربية](README.md) · [MIT License](LICENSE)

</div>

<img src="docs/screenshots/en/overview.png" alt="ResourceLens overview page">

Task Manager shows what is happening now. ResourceLens records a snapshot of the system every few seconds and keeps the history, so you can return to any point since the PC was started and see what was using the CPU, memory, disk, network or GPU at that time, and which window was in the foreground.

It runs in the notification area. While recording in the background it uses about 0.03% CPU and less than 50 MB of memory.

## Features

- Continuous recording of system-wide and per-application usage: CPU, memory, disk I/O, network, GPU, temperatures and clock speeds.
- Per-process detail within each application, such as individual browser processes, the services hosted by each `svchost.exe` and the script run by `python.exe`.
- A list of every recorded snapshot with its values, the foreground window and the processes responsible.
- Interactive charts with zoom and selectable time ranges.
- Insights: peak periods and their causes, steady memory growth (possible leaks) and alerts.
- Task Manager functions: a real-time Performance page with each GPU listed separately, end task, process priority, startup applications and services.
- Network monitor: data usage per day and per month, active connections per application, an alert when an application connects for the first time, and blocking through Windows Firewall.
- Process rules: priority, CPU affinity, efficiency mode and power plan per application, with optional automatic priority balancing.
- Performance counters: chart any Windows performance counter and optionally record it.
- An in-game overlay showing selected values, toggled with `Ctrl+Shift+O`.
- Export any period (all stored data, since boot, or custom dates) to CSV, or to a self-describing JSON file intended for analysis with an AI assistant, with its approximate size shown beforehand.
- Disk health: the NVMe health log (and SMART attributes for SATA disks when ResourceLens runs as administrator), read only when you ask, and only from disks run by drivers built into Windows.
- A read-only MCP server (`ResourceLens.exe --mcp`, off by default) so an AI app you run can ask about your PC; it never shows window titles, command lines or network addresses.
- An optional new-version notice (off by default, notify only: nothing is downloaded or run).
- Arabic and English interface, light and dark themes.

## Screenshots

| | |
|---|---|
| <img src="docs/screenshots/en/overview-charts.png" alt="Charts"> | <img src="docs/screenshots/en/moments.png" alt="Moments"> |
| Usage since boot. Selecting a point opens that moment. | Recorded snapshots with the foreground window and top processes. |
| <img src="docs/screenshots/en/insights.png" alt="Insights"> | <img src="docs/screenshots/en/processes.png" alt="Process history"> |
| Peak periods and the processes behind them. | Average, peak and growth of each application over a period. |
| <img src="docs/screenshots/en/perf.png" alt="Performance"> | <img src="docs/screenshots/en/live.png" alt="Processes"> |
| CPU cores, memory, disks, network adapters and GPUs, updated every second. | Running processes, with end task and priority. |
| <img src="docs/screenshots/en/network.png" alt="Network"> | <img src="docs/screenshots/en/rules.png" alt="Process control"> |
| Network usage and active connections. | Per-application rules and priority balancing. |
| <img src="docs/screenshots/en/counters.png" alt="Performance counters"> | <img src="docs/screenshots/en/overview-dark.png" alt="Dark theme"> |
| Windows performance counters. | Dark theme. |

<img src="docs/screenshots/en/overlay.png" alt="In-game overlay" width="232">

In-game overlay (`Ctrl+Shift+O`).

## Installation

1. Download `ResourceLens-Setup.exe` (about 19 MB) from the [latest release](https://github.com/AL-Bassam/ResourceLens/releases/latest).
2. Run it and select **Install**. Administrator rights and a separate .NET installation are not required.

ResourceLens starts in the notification area and, by default, starts with Windows. Running a newer setup file updates the installation and keeps the recorded history and settings. To uninstall, open **Settings › Apps › Installed apps**; you can choose whether to keep the history.

The setup file is not code-signed, so Windows SmartScreen may show a warning the first time it runs. Select **More info**, then **Run anyway**. Each release page lists the file's SHA-256 checksum, which you can compare with the output of `Get-FileHash .\ResourceLens-Setup.exe` in PowerShell.

## Requirements

- Windows 10 or Windows 11, 64-bit.
- Microsoft Edge WebView2 Runtime. It is included in Windows 11 and in up-to-date Windows 10 installations; if it is missing, the setup offers the download page.

ResourceLens is developed and tested on Windows 11. The following are not supported:

- macOS and Linux. ResourceLens is built on Windows-specific interfaces. On a Mac it runs only under Windows: Boot Camp on Intel-based Macs, or a Windows 11 virtual machine on Apple silicon (where hardware sensors are not available).
- 32-bit Windows, and Windows 10 on ARM. Windows 11 on ARM runs ResourceLens through x64 emulation; this has not been tested.
- Windows in S mode, and PCs where Smart App Control blocks applications that are not code-signed.

## Hardware support

Usage data (CPU, memory, disk, network, GPU utilization and everything per process) comes from standard Windows interfaces and works on any PC. Temperature, clock and fan readings depend on what the hardware and its drivers report:

| Hardware | Available readings |
|---|---|
| AMD Ryzen processors with integrated Radeon graphics | CPU, GPU and SoC temperature, clock speeds, power (AMD Display Library) |
| AMD Radeon graphics cards | GPU temperature, hotspot, clock speeds, power, fan speed |
| NVIDIA GeForce and other graphics cards | GPU temperature and clock speeds, as reported by the driver to Windows (the values Task Manager shows) |
| Laptops with integrated and discrete graphics | Each GPU is shown separately; the recorded GPU temperature is the discrete GPU's |
| Intel processors, and AMD processors without integrated Radeon graphics | CPU temperature only if the firmware provides ACPI thermal zones. This value is often approximate and many desktop PCs do not provide it |
| Lenovo Legion devices | CPU and GPU temperature and fan speeds from the embedded controller, when running as administrator |
| Virtual machines | Usage data only |

Reading the exact core temperature of every processor requires a kernel-mode driver. ResourceLens does not install one.

## Administrator rights

ResourceLens runs as a standard user. The following features need ResourceLens itself to run with administrator rights, through **Settings › Restart as administrator** (Windows asks every time, and the rights end when ResourceLens closes):

- per-application network usage;
- Lenovo fan and temperature sensors.

The following do not: Windows asks for approval for each action, and only that action runs elevated, with no service or scheduled task left running in the background:

- starting and stopping services, and changing their startup type (except core and security services, which ResourceLens leaves alone);
- blocking and unblocking applications in Windows Firewall;
- enabling or disabling startup items that apply to all users;
- closing a TCP connection of one of your own programs (not of system programs, services or another user).

When ResourceLens itself runs as administrator it applies extra limits, so the higher rights are not used against other users or against protection software:

- Ending tasks and every change to a process (priority and efficiency mode, and everything rules and ProBalance do) are limited to processes of your own account: never another user's, a system account's, session 0 or a critical process. A skipped process is shown as "skipped".
- Blocking an app's network refuses security programs (Microsoft Defender, Windows Security, SmartScreen, Sysmon, and any antivirus or firewall registered in Windows Security); the elevated helper refuses them itself.
- Deleting and restoring your own startup items is refused while ResourceLens runs as administrator (they never need it; open it normally), and covers only the usual file types in the real Startup folder inside your profile.
- Startup items, icons and descriptions whose file is on a network share or mapped network drive are not opened, so ResourceLens does not connect to that server.

ResourceLens starts with Windows as a standard user only. The "start with Windows as administrator" option of the 1.4.x versions has been removed: it started ResourceLens with administrator rights at every sign-in without Windows asking, from a folder the user's own programs can change. If the task that option created is still there, ResourceLens offers to remove it (administrator approval once), and uninstalling removes it too.

## Privacy

- All data is stored on the PC, in `%LOCALAPPDATA%\ResourceLens`. ResourceLens does not send data anywhere and contains no telemetry, except for the connections listed below.
- The title of the foreground window is recorded. This can be turned off in Settings.
- Process command lines are stored to identify processes. Values that look like passwords or access tokens are masked.
- Export files are created only on request and saved where you choose.
- These are all the connections ResourceLens can make, and none of them sends your data:
- **(1) The reverse DNS lookup** on the Network page: it asks the DNS server Windows uses for the name of each remote address in the connections table. It is **on by default** and can be turned off in **Network › Network settings › Show host names**; then no such request is sent and addresses are shown as numbers only.
- **(2) The new-version notice, which is off by default.** When you turn it on in **Settings › Privacy**, ResourceLens sends one HTTPS request to `https://api.github.com/repos/AL-Bassam/ResourceLens/releases/latest` at start and then at most once every 7 days (and when you press "Check now"), and compares the latest release number with yours. GitHub then learns your IP address and that the app checked; no identifier of your PC or account and no cookies are sent (the agent sent is only `ResourceLens/<version>`). **Nothing is downloaded or run**: if a newer release exists a notice appears, and the release page opens in your browser only when you click. Any failure of the check is silent. With the switch off, no such request is ever sent.
- **(3) "Search online"** in the process menu: it does nothing until you click it; then it opens your browser on a Bing search for the process name and description, and ResourceLens itself makes no request.
- Startup items you delete are kept in `startup-deleted.json` in the data folder (the newest 30) so they can be restored.
- The MCP server is off by default and works only over stdin/stdout with the app that starts it; it opens no network port.

## Disk space

The history uses about 4 MB per 1,000 snapshots. At the default interval of 5 seconds, that is about 65 MB per day of use. After the full-resolution period, snapshots are merged into one-minute averages, which take much less space. The interval, the full-resolution period and the retention period can be changed in Settings.

## Building from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and run `build-setup.cmd`. It builds the application and the installer into `dist\ResourceLens-Setup.exe`. See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for the project layout and test options.

**ARM64 (untested):** `build-setup-arm64.ps1` builds `dist\ResourceLens-Setup-arm64.exe` for Windows 11 PCs with ARM processors. It was built on an x64 PC and has never been run on ARM, so there is no guarantee it works; AMD ADL sensors are disabled in it.

**Signing:** current releases are **not signed**, so SmartScreen may warn. See [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md). Each release comes with a SHA-256 file to check the download.

## Feedback

Bug reports and suggestions are welcome in [Issues](https://github.com/AL-Bassam/ResourceLens/issues).

## License

[MIT](LICENSE). Third-party components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
