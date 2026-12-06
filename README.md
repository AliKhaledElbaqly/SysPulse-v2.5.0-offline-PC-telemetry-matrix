<div align="center">

# SysPulse // PC Telemetry Matrix

**A 100% offline, native Windows desktop telemetry matrix built in C# / .NET 8 WPF — zero NuGet packages, zero CDNs, zero outbound network access.**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-06b6d4?style=for-the-badge&logo=windows)
![Runtime](https://img.shields.io/badge/Runtime-.NET%208%20Native%20WPF-8b5cf6?style=for-the-badge)
![Security](https://img.shields.io/badge/Network-100%25%20Offline%20Local-10b981?style=for-the-badge)
![Logs](https://img.shields.io/badge/Log%20History-Up%20to%20500%20Events-f59e0b?style=for-the-badge)
![License](https://img.shields.io/badge/License-MIT-38bdf8?style=for-the-badge)

[**View One-Page Showcase (`index.html`)**](./index.html) &nbsp;•&nbsp; [**Inside the App**](#inside-the-application) &nbsp;•&nbsp; [**Offline Security**](#100-offline-security-guarantee) &nbsp;•&nbsp; [**Build & Run**](#quick-start--offline-build)

<br />

<img src="docs/images/dashboard-overview.png" alt="SysPulse PC Telemetry Matrix — Full Desktop Dashboard" width="100%" />

</div>

---

## What SysPulse Does

**SysPulse** turns your Windows PC's built-in telemetry into a sleek, real-time **Obsidian Bento** desktop command center — running silently in your System Tray with minimal RAM and **zero internet permissions**.

| Module | What It Monitors Locally |
|---|---|
| **Power & Session Lifecycle** | Real **Last PC Open (Boot)** and **Last PC Close (Shutdown)** timestamps, off-duration, boot type (`Cold Boot` / `Fast Startup` / `Warm Reboot`), and clean vs. unexpected power status via Windows Event Logs (`wevtapi.dll`) with local `SessionEnding` fallback. |
| **Active Session Uptime & Idle** | Live 1-second ticking uptime clock, current Windows user, and real keyboard/mouse idle duration via Win32 `GetLastInputInfo`. |
| **Last 5 Games Executed** | Auto-discovers installed **Steam** and **Epic Games** libraries locally, tracks **55+ popular PC games** live (Riot, Battle.net, Xbox, EA, GOG, Rockstar), totals weekly hours, and supports registering any custom `.exe`. |
| **Network Telemetry (Last 3 Login Sessions)** | Detects your primary physical NIC (Ethernet / Wi-Fi), measures read-only local **IPv4 + IPv6** Download/Upload totals and peak Mbps, and persists session comparisons across reboots. |
| **Last Active Browser** | Detects running browsers (**Brave, Chrome, Edge, Firefox, Arc, Opera, Vivaldi, Zen, LibreWolf, Floorp**) with foreground/background state, cached version, active window title, process count, RAM usage, and Main PID. |
| **Extended Activity Log (500 Events)** | Scrollable real-time stream of foreground window switches, app/game launches & exits, workstation lock/unlock, power plan transitions, and Windows System Event Logs — with **`ALL` / `WINDOW` / `PROC` / `POWER` / `SYSTEM` filter pills** and instant search. |

---

## Inside the Application

### Games & Multi-Session Network Telemetry &nbsp;|&nbsp; Active Browser & Extended 500-Log Stream

<table>
  <tr>
    <td width="55%" valign="top">
      <img src="docs/images/games-network-focus.png" alt="Last 5 Games Executed and Network Telemetry across Last 3 Login Sessions" width="100%" />
      <p align="center"><sub><b>Games &amp; Network Telemetry</b> — Live RUNNING game status, ranked playtime history, and stacked Download/Upload session bars.</sub></p>
    </td>
    <td width="45%" valign="top">
      <img src="docs/images/browser-activity-focus.png" alt="Last Active Browser and Extended 500-Event Activity Timeline" width="100%" />
      <p align="center"><sub><b>Browser &amp; Extended Activity Timeline</b> — Foreground browser metrics plus searchable 500-event chronological history.</sub></p>
    </td>
  </tr>
</table>

### Settings, Custom Game Registration & Offline Tools

<p align="center">
  <img src="docs/images/settings-modal.png" alt="SysPulse Settings, Custom Game Tracker, and Offline Tools Modal" width="92%" />
  <br />
  <sub><b>Settings &amp; Offline Tools</b> — Start silently with Windows, minimize to System Tray, register custom <code>.exe</code> games, export local JSON snapshots, and inspect your local data directory.</sub>
</p>

---

## 100% Offline Security Guarantee

SysPulse is engineered from the ground up for **air-gapped privacy**:

* **Zero Outbound Traffic:** No `HttpClient`, `WebClient`, `Socket`, telemetry beacons, update checks, or external URLs anywhere in the codebase.
* **Zero External Packages:** Compiles with **zero NuGet dependencies** (`NuGet.Config` explicitly clears all remote sources) using only built-in `.NET 8` Windows Desktop APIs and Win32 P/Invoke.
* **Crash-Safe Local Storage:** Saves history atomically to `%LocalAppData%\SysPulse\telemetry.json` with automatic `telemetry.json.bak` backup recovery.
* **Single-Instance & Silent Tray Mode:** Closing the window minimizes to the Windows System Tray so background tracking continues quietly (~25–40 MB RAM).

---

## Architecture Overview

```mermaid
flowchart LR
    UI["MainWindow (Obsidian Bento WPF UI)"] <--> ORCH["TelemetryOrchestrator (2.5s Engine)"]
    TRAY["App Shell (Single-Instance & System Tray)"] --> UI
    TRAY --> ORCH
    ORCH --> PWR["PowerEventService (wevtapi.dll)"]
    ORCH --> NET["NetworkTelemetryService (Local NIC IPv4+IPv6)"]
    ORCH --> GAME["GameTrackerService (Steam/Epic + 55+ Games)"]
    ORCH --> BRW["BrowserTrackerService (10 Browsers)"]
    ORCH --> STORE["StorageService (Atomic JSON + .bak)"]
```

---

## Quick Start & Offline Build

### Option 1 — Run the Compiled Executable
Launch directly from:
```text
SysPulse\bin\Release\net8.0-windows\SysPulse.exe
```
Optional startup flag for silent tray launch:
```powershell
SysPulse.exe --minimized
```

### Option 2 — Build 100% Offline from Source
Requires only the **.NET 8 Desktop SDK** on Windows 10/11 (zero internet required):
```powershell
dotnet build ".\SysPulse\SysPulse.csproj" -c Release -p:RestoreConfigFile=".\SysPulse\NuGet.Config"
```

---

## Repository Structure

```text
├── index.html                  # UI/UX One-Page GitHub Pages Showcase Site
├── README.md                   # GitHub Repository Landing Page (this file)
├── docs/images/                # Real rendered PNG screenshots from SysPulse.exe
├── SysPulse/                   # Complete 100% Offline .NET 8 WPF Source Code
│   ├── Models/                 # Telemetry DTOs & PersistedState schema
│   ├── Services/               # Win32, EventLog, NIC, Game, Browser & Storage engines
│   ├── Assets/syspulse.ico     # Custom multi-res vector desktop icon
│   ├── MainWindow.xaml(.cs)    # Obsidian Bento desktop UI & frozen brush cache
│   └── App.xaml(.cs)           # Single-instance mutex & Windows System Tray
└── syspulse_dashboard.html     # Original HTML/Tailwind UI concept prototype
```

---

<div align="center">

**Copyright © 2026 [@AliElbakly](mailto:alialbaqly@gmail.com)** &nbsp;•&nbsp; `alialbaqly@gmail.com`  
*Licensed under the [MIT License](./LICENSE).*

</div>
