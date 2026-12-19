# Changelog

Arabic: [CHANGELOG.ar.md](CHANGELOG.ar.md)

## 1.7.0 (unreleased)

Distribution.

New-version notice
- Settings → Privacy has a new switch, "New-version notice", **off by default**. When you turn it on, ResourceLens asks GitHub (`api.github.com`, one HTTPS request) for the latest release at start and then at most once every 7 days, and shows a tray notice if a newer release exists; clicking it opens the release page in your browser. "Check now" does the same on request and works only while the switch is on and saved. GitHub learns your IP address and that the app checked; nothing else is sent (no identifier, no cookies). Nothing is ever downloaded or run, and a failed check is silent.

Build and release
- The project now builds on GitHub Actions on every push and pull request, and a version tag makes a **draft** release with the installer and a SHA-256 file. Releases are not signed yet; `CODE_SIGNING_POLICY.md` describes the signing arrangement planned with SignPath Foundation, in which both `ResourceLens.exe` and the installer are signed, in two stages: the program is signed first, then the installer is built around the signed program and signed too, each with its own manual approval. `build-setup.ps1` gained `-PublishOnly` and `-AppExe` for this. The signing path has never run.
- An ARM64 build script (`build-setup-arm64.ps1`) for Windows 11 on ARM. **Untested**: it was built on an x64 PC and has never been run on ARM. AMD ADL sensors are disabled in it.

Security (final security review)
- When ResourceLens runs as administrator, "End process", "End process tree" and "End task" in the main table, and the rules' "Disallowed" and instance limit, now end only your own processes: never another user's, a system account's, a session-0 or a critical process. Before, Windows let the elevated app end almost any process.
- The same rule now covers every change to a process: priority and efficiency mode in the main table, and everything rules and ProBalance do (priority, CPU cores, efficiency mode, I/O priority). A skipped process shows as "skipped" in the rule's result, the rules table, the Activity log and the ProBalance panel, and is noted once in `errors.log`.
- Blocking an app's network refuses security programs, with a clear reason: Microsoft Defender and Defender for Endpoint, Windows Security, SmartScreen, Sysmon, and any antivirus or firewall registered in Windows Security. The elevated helper refuses them itself.
- Deleting and restoring your own startup items is refused while ResourceLens runs as administrator (they never need it; open it normally). Only shortcut, program and script files that belong in the Startup folder (.lnk, .url, .exe, .bat, .cmd, .vbs) are deleted or restored, and only in the real Startup folder inside your profile: not one redirected elsewhere or reached through a link.
- Startup items, process icons and descriptions, and service descriptions whose file is on a network share or a mapped network drive are no longer opened: listing them no longer connects to the server. Such items are shown without publisher and description.

## 1.6.0

Disk health, a read-only MCP server, and services, startup and network management.

Disk health
- A new "Disks" page, after Performance, shows each physical disk with its model, size, bus and the Windows driver that runs it. Press "Read health" to see the disk's own health report: an overall state (healthy, warning, critical), its critical warnings spelled out, temperature, life used, available spare, power-on hours, power cycles, data read and written, unsafe shutdowns, media errors and error-log entries, with every value in a folded table. SATA disks show their SMART attributes instead.
- The health is read only when you press the button, once, and is never repeated on its own, saved to the history or written anywhere. Nothing is written to the disk: only read commands are sent (the NVMe health log, and for SATA the identify, SMART data and SMART thresholds pages).
- Only disks run by a Microsoft driver built into Windows (stornvme for NVMe, storahci or atapi for SATA) are ever asked. A disk behind any other driver — Intel RST, AMD RAID, a manufacturer's NVMe driver, a USB enclosure, Storage Spaces, a virtual disk — gets no query at all, and the page says so. The driver is checked again at the moment of each read. A disk with a filter driver from another vendor on it (disk encryption, caching or backup software) is not asked either.
- NVMe health needs no administrator rights. SATA health needs the app to run as administrator (it does not ask for it for this reading); SATA reading is not yet tested on a real SATA disk.
- The page has its own CSV export.

Read-only MCP server
- `ResourceLens.exe --mcp` is a Model Context Protocol server over stdin/stdout, so an AI app you run (such as Claude) can ask ResourceLens about your PC: an overview, the heaviest applications, system history, alert events, the Windows services and the startup items. It is **off by default**; switch it on under Settings → Privacy → "Read-only MCP server" (the row shows what it can and can never show, and the command line to give your AI app).
- It never shows window titles, process command lines, network addresses (IP addresses and host names) or full file paths, and it cannot start, stop or change anything: every tool only reads, with bounded time ranges and row counts.
- It opens the history file read-only and creates or changes nothing in your data folder. It listens on no port and makes no network request, and it runs next to the normal app.

Startup
- Startup items of your own account (the current user's Run entries and your Startup folder) can be deleted. A copy of each deleted item is kept in the data folder (the newest 30), and a "Deleted" tab restores it to the same place. Restoring never replaces an item that exists now.
- All-users startup items can now be switched on and off without restarting the app as administrator: Windows asks for permission for that one change.
- A "Scheduled tasks" tab lists the scheduled tasks that start programs, except Windows' own, with when they run, their last and next run and their last result. It is read-only; changes are made in Windows Task Scheduler.

Services
- Filter services by startup type and by the account they run as, and show the account as a column.
- Change a service's startup type (automatic, automatic delayed, manual, disabled), with one administrator prompt for that change. Disabling names the services that depend on it. Core, security, protected and update services keep their startup type, and services that open the PC to the network or to remote control are never made to start automatically.

Network
- Blocking and unblocking an application in Windows Firewall no longer needs the app restarted as administrator: Windows asks for permission for each change.
- "Close connection" in a connection's menu ends an IPv4 TCP connection of one of your own programs (one administrator prompt). Connections of system programs, services and other users are not offered and are refused.
- A switch in Network settings turns the reverse DNS lookup of remote addresses off. It is on by default, as before; when it is off, no lookup is sent at all.

Internal
- The Startup and Services pages moved out of the main script into their own files.

## 1.5.0

Safety, process management, history and the tray.

Safety and privacy
- The option "Start with Windows as administrator" is removed. It created a scheduled task that ran the program with administrator rights at every sign-in from a folder the user can write to, so any program running under the same account could have gained administrator rights silently. If the task from an earlier version exists, the app explains this once and offers a button to remove it (one administrator prompt). Plain start with Windows is unchanged, and "Restart as administrator" for the current session remains for per-process network usage and Lenovo sensors.
- Starting, stopping and restarting services now goes through a short-lived helper that is started with an administrator prompt for that one action and exits. It accepts only a fixed list of operations, checks every argument itself, and refuses to stop core system and security services or to start remote-access services. The rest of the app stays without administrator rights.
- The installer starts the app at the user's normal level even when the installer itself was run from an administrator window, so the app no longer runs as administrator by accident after installing.
- The window shows only its own pages: navigation to any other address, new windows, downloads and permission requests are blocked, and a content security policy applies to every page.
- The history database is backed up and the backup checked before any change to its structure. If the backup cannot be made, nothing is changed.
- Recording can be paused for 15 minutes, 1 hour, until restart or until resumed. Nothing is written to history while paused; process rules keep working.
- A list of applications whose window titles are never recorded.
- The ACPI thermal-zone reading is off by default on computers with a battery; it can be turned back on in Settings. If it was the only CPU temperature source, the app says so once after the update.
- The tray icon appears without waiting for the history database check at startup.

Processes
- Select several processes and end them, change their priority, or suspend and resume them together.
- A tree view of processes by parent, and grouping by user.
- Suspend and resume your own programs; system and critical processes are refused, and everything suspended is resumed when ResourceLens exits.
- Window actions for a process: bring to front, minimize, maximize, restore, close, always on top. Pick a process by dragging the crosshair onto its window.
- Find which programs are using a file (Restart Manager), and end them.
- Restart Windows Explorer.

History
- A "History and analysis" page: the last 10 minutes at 1-second resolution while the window is open (kept in memory only), a 30-day calendar heatmap with events, and long-term watching of up to 10 programs (50 MB in total) beyond the normal retention.
- Battery charge, state and rate are recorded on computers with a battery.
- One set of colour thresholds for the whole interface: red at the alert level, amber below it.

Tray and desktop
- The tray icon can show the CPU load as a number, with a card of current readings on hover.
- A small desktop widget (off by default), movable, with optional click-through and opacity.
- A global shortcut to show the window (none by default).
- Every page can be exported to CSV (UTF-8 for Excel, protected against formula injection).
- Settings: the two columns are laid out by the page itself, so every switch stays beside its label after the page redraws.

## 1.4.2

- Text in the window can be selected with the mouse and copied with Ctrl+C. Previously nothing could be selected. Live pages hold their refresh for up to 30 seconds while text is selected, so the selection is not lost.
- Right-click menu: Copy for selected text or the text under the pointer, and Copy name, Copy file name and Copy path on process rows. Connection and network usage rows also offer Copy name.

## 1.4.1

- The sidebar scrolls with the mouse wheel or touch when the window is shorter than the page list. Previously the lower items, such as Settings, were cut off and could not be reached.

## 1.4.0

Export period and size.

- Exports have their own period selector in Settings: all stored data (the default), since boot, 24 hours, 7 days, or a custom from–to. Previously they silently used the period chosen on the other pages, which is hidden on Settings and starts at "since boot", so an export made soon after starting the PC covered only a few minutes.
- The JSON export buttons show the approximate file size for the chosen period. A full export larger than 5 MB asks for confirmation first, since a file that size is too large for an AI assistant to read at once.

## 1.3.0

Hardware compatibility.

- The Performance page lists every GPU separately (GPU 0, GPU 1…), each with its own utilization, engines, memory, temperature and clocks. Previously only the first adapter was shown, which on laptops with two GPUs could be the integrated one.
- GPU utilization is calculated per engine and per adapter, as in Task Manager. Previously, engines of the same type were added together across GPUs, which overstated usage on laptops with integrated and discrete graphics.
- On AMD Ryzen laptops with a discrete GPU (for example NVIDIA GeForce), the recorded GPU temperature is now the discrete GPU's instead of the integrated GPU's.
- NPU activity is not counted as GPU utilization, and virtual display adapters (remote desktop, game streaming) are not listed as GPUs.
- The GPU list shows only adapters that are present. Previously, cards removed from the PC could still appear.
- An ACPI thermal zone that reports a fixed value is ignored after the first five minutes. Some desktop boards report a constant temperature, which was recorded as the CPU temperature.
- The note about fan speeds and administrator rights is shown only on Lenovo devices.
- When the WebView2 Runtime is missing, the message is shown in the interface language and offers to open the download page.
- The installer stops with an explanation on Windows 10 on ARM, which cannot run x64 applications.
- Without a saved setting, the interface language follows the Windows display language.

## 1.2.0

First public release.

- Recording since boot of CPU, memory, disk, network, GPU, temperatures and clock speeds, per application and per process.
- Snapshot list, interactive charts with zoom and time ranges, insights, and export to JSON and CSV.
- Task Manager functions: the Performance page, end task, priority, startup applications and services.
- Network monitor: active connections, daily and monthly usage, first-connection alerts and firewall blocking.
- Process rules, automatic priority balancing and power plans.
- Performance counters.
- In-game overlay (`Ctrl+Shift+O`).
- About 25% less disk space per snapshot than 1.1.
- The history database is checked and repaired automatically, and the recorder restarts itself if it stops responding.
- The application and its installer relaunch themselves outside an app container (MSIX), so that their files and registry entries are written to the real locations.
- Installer: per-user, no administrator rights, Arabic and English, in-place updates, uninstall from *Installed apps*.
