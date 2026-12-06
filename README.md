<div align="center">

# SysPulse // PC Telemetry Matrix

**A 100% offline, bilingual (Arabic & English) native Windows desktop telemetry matrix built in C# / .NET 8 WPF — zero NuGet packages, zero CDNs, zero outbound network access.**

![Version](https://img.shields.io/badge/Version-v2.6.0-06b6d4?style=for-the-badge)
![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0ea5e9?style=for-the-badge&logo=windows)
![Runtime](https://img.shields.io/badge/Runtime-.NET%208%20Native%20WPF-8b5cf6?style=for-the-badge)
![Languages](https://img.shields.io/badge/Languages-Arabic%20RTL%20%2B%20English-ec4899?style=for-the-badge)
![Security](https://img.shields.io/badge/Network-100%25%20Offline%20Local-10b981?style=for-the-badge)
![Audit](https://img.shields.io/badge/Internet%20Audit-Kernel%20ETW%20%2B%20CSV-f59e0b?style=for-the-badge)
![License](https://img.shields.io/badge/License-MIT-38bdf8?style=for-the-badge)

[**العربية (دليل بسيط بالعربية الفصحى)**](./README.ar.md) &nbsp;•&nbsp; [**View One-Page Showcase (`index.html`)**](./index.html) &nbsp;•&nbsp; [**Inside the App**](#inside-the-application) &nbsp;•&nbsp; [**Offline Security**](#100-offline-security-guarantee) &nbsp;•&nbsp; [**Build & Run**](#quick-start--offline-build)

<br />

<img src="docs/images/dashboard-overview.png" alt="SysPulse PC Telemetry Matrix v2.6 — Full Desktop Dashboard" width="100%" />

</div>

---

## What SysPulse Does

**SysPulse** turns your Windows PC's built-in telemetry into a sleek, real-time **Obsidian Bento** desktop command center — with instant **Modern Standard Arabic (RTL) & English (LTR)** switching, an in-app **Quick Guide**, **24h / 7-Day / Month visual internet usage charts**, **Top Internet Apps & Games tracking**, **100% Kernel-Exact ETW monitoring**, and **permanent Excel-ready CSV audit logs** — all with **zero internet permissions**.

| Module | What It Monitors Locally |
|---|---|
| **Power & Session Lifecycle** | Real **Last PC Open (Boot)** and **Last PC Close (Shutdown)** timestamps, off-duration, boot type (`Cold Boot` / `Fast Startup` / `Warm Reboot`), and clean vs. unexpected power status via Windows Event Logs (`wevtapi.dll`) with local `SessionEnding` fallback. |
| **Active Session Uptime & Idle** | Live 1-second ticking uptime clock, current Windows user, and real keyboard/mouse idle duration via Win32 `GetLastInputInfo`. |
| **Last 5 Games Executed** | Auto-discovers installed **Steam** and **Epic Games** libraries locally, tracks **55+ popular PC games** live (Riot, Battle.net, Xbox, EA, GOG, Rockstar), totals weekly hours, and supports registering any custom `.exe`. |
| **Network Sessions (Last 3 Logins)** | Detects your primary physical NIC (Ethernet / Wi-Fi), measures read-only local **IPv4 + IPv6** Download/Upload totals and peak Mbps, and compares your last 3 Windows login sessions. |
| **24h / 7d / Month Analytics & Top Apps** | Visual stacked Download/Upload bar chart across **Last 24 Hours**, **Last 7 Days**, and **Month (30d)** paired with **Top Internet Apps, Games & Streaming** (`Google Chrome`, `Fortnite`, `Streaming`, `Steam`, `Discord`, `Windows System`, etc.). |
| **100% Kernel-Exact ETW + CSV Audit Logs** | Uses built-in Windows `Microsoft-Windows-Kernel-Network` ETW (`advapi32.dll`, TCP + UDP, IPv4 + IPv6) for exact per-process byte measurement when run as Administrator (with seamless standard-user fallback and one-click elevation), and writes permanent Excel-ready logs (`internet_apps_audit.csv` & `internet_daily_report.csv`) plus high-usage surge alerts (`NET_SURGE`). |
| **Last Active Browser** | Detects running browsers (**Brave, Chrome, Edge, Firefox, Arc, Opera, Vivaldi, Zen, LibreWolf, Floorp**) with foreground/background state, cached version, active window title, process count, RAM usage, and Main PID. |
| **Extended Activity Log (500 Events)** | Scrollable real-time stream of foreground window switches, app/game launches & exits, high internet surges, workstation lock/unlock, power plan transitions, and Windows System Event Logs — with **`ALL` / `WINDOW` / `PROC` / `POWER` / `SYSTEM` filter pills** and instant search. |
| **Bilingual Arabic (RTL) & English (LTR)** | One-click live switching between clean **Modern Standard Arabic (العربية الفصحى المبسّطة)** and **English** with zero layout conflicts, plus a built-in **Quick Guide (`شرح بسيط`)** modal. |

---

## Inside the Application

### 24h / 7d / Month Network Usage Charts, Top Internet Apps & Kernel-Exact Mode

<p align="center">
  <img src="docs/images/network-analytics-focus.png" alt="SysPulse 24h / 7d / Month Network Usage Chart, Top Internet Apps, 100% Kernel Exact Badge, and CSV Audit Log Button" width="100%" />
  <br />
  <sub><b>Network Usage Analytics &amp; Top Apps</b> — Stacked Download/Upload bar chart across 24 Hours, 7 Days, and Month (30d), ranked top consumers (Google Chrome, Streaming, Fortnite, Steam), <code>100% Kernel Exact</code> badge, and one-click <code>Audit Log (CSV)</code> button.</sub>
</p>

### Full Clean Arabic (RTL) Interface & Built-In Simple Guide (`شرح بسيط`)

<table>
  <tr>
    <td width="54%" valign="top">
      <img src="docs/images/network-analytics-focus-ar.png" alt="SysPulse Arabic RTL Network Analytics and Top Internet Apps" width="100%" />
      <p align="center"><sub><b>Arabic RTL Network Analytics</b> — Clean Modern Standard Arabic with zero BiDi or number conflicts.</sub></p>
    </td>
    <td width="46%" valign="top">
      <img src="docs/images/guide-modal-ar.png" alt="SysPulse Built-in Simple Arabic Quick Guide Modal" width="100%" />
      <p align="center"><sub><b>Built-in Simple Guide (<code>شرح بسيط</code>)</b> — Clear explanation of every dashboard card in plain Arabic &amp; English.</sub></p>
    </td>
  </tr>
</table>

### Games & Multi-Session Telemetry &nbsp;|&nbsp; Active Browser & Extended 500-Log Stream

<table>
  <tr>
    <td width="55%" valign="top">
      <img src="docs/images/games-network-focus.png" alt="Last 5 Games Executed and Network Telemetry across Last 3 Login Sessions" width="100%" />
      <p align="center"><sub><b>Games &amp; Network Sessions</b> — Live RUNNING game status, ranked playtime history, and stacked Download/Upload session bars.</sub></p>
    </td>
    <td width="45%" valign="top">
      <img src="docs/images/browser-activity-focus.png" alt="Last Active Browser and Extended 500-Event Activity Timeline" width="100%" />
      <p align="center"><sub><b>Browser &amp; Extended Activity Timeline</b> — Foreground browser metrics plus searchable 500-event chronological history.</sub></p>
    </td>
  </tr>
</table>

### Settings, Language Switcher, Custom Game Registration & Offline Tools

<p align="center">
  <img src="docs/images/settings-modal.png" alt="SysPulse Settings, Language Switcher, Custom Game Tracker, and Offline Tools Modal" width="90%" />
  <br />
  <sub><b>Settings &amp; Offline Tools</b> — Switch Arabic/English, start silently with Windows, minimize to System Tray, register custom <code>.exe</code> games, export local JSON snapshots, and inspect your local data directory.</sub>
</p>

---

## 100% Offline Security Guarantee

SysPulse is engineered from the ground up for **air-gapped privacy**:

* **Zero Outbound Traffic:** No `HttpClient`, `WebClient`, `Socket`, telemetry beacons, update checks, or external URLs anywhere in the codebase.
* **Zero External Packages:** Compiles with **zero NuGet dependencies** (`NuGet.Config` explicitly clears all remote sources) using only built-in `.NET 8` Windows Desktop APIs and Win32 P/Invoke (`wevtapi.dll`, `iphlpapi.dll`, `advapi32.dll`, `dwmapi.dll`).
* **Crash-Safe Local Storage & Permanent CSV Audit Logs:** Saves dashboard history atomically to `%LocalAppData%\SysPulse\telemetry.json` (with `.bak` recovery) and permanent Excel-ready internet audit logs to `%LocalAppData%\SysPulse\UsageLogs\internet_apps_audit.csv` and `internet_daily_report.csv`.
* **Single-Instance & Silent Tray Mode:** Closing the window minimizes to the Windows System Tray so background tracking continues quietly (~25–40 MB RAM).

---

## Architecture Overview

```mermaid
flowchart LR
    UI["MainWindow (Obsidian Bento WPF • AR/EN)"] <--> ORCH["TelemetryOrchestrator (2.5s Engine)"]
    TRAY["App Shell (Single-Instance, Tray & UAC Takeover)"] --> UI
    TRAY --> ORCH
    UI --> L10N["LocalizationService (Arabic RTL / English LTR)"]
    ORCH --> PWR["PowerEventService (wevtapi.dll)"]
    ORCH --> NET["NetworkTelemetryService (Sessions + 24h/7d/30d)"]
    NET --> ETW["KernelNetworkMonitor (Built-In ETW TCP/UDP)"]
    ORCH --> AUDIT["UsageAuditLogger (Permanent CSV Audit Logs)"]
    ORCH --> GAME["GameTrackerService (Steam/Epic + 55+ Games)"]
    ORCH --> BRW["BrowserTrackerService (10 Browsers)"]
    ORCH --> STORE["StorageService (Atomic JSON + .bak)"]
```

---

## Quick Start & Offline Build

### Option 1 — Run the Unified Standalone Executable
Launch directly from the single clean output folder:
```text
SysPulse-App\SysPulse.exe
```
Optional startup flag for silent tray launch:
```powershell
.\SysPulse-App\SysPulse.exe --minimized
```

### Option 2 — Build & Publish 100% Offline to `SysPulse-App`
Requires only the **.NET 8 Desktop SDK** on Windows 10/11 (zero internet required):
```powershell
dotnet publish ".\SysPulse\SysPulse.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:RestoreConfigFile=".\SysPulse\NuGet.Config" -o ".\SysPulse-App"
```

---

## Repository Structure

```text
├── index.html                  # UI/UX One-Page GitHub Pages Showcase Site
├── README.md                   # English GitHub Landing Page (this file)
├── README.ar.md                # Clean Modern Standard Arabic Guide (دليل عربي مبسّط)
├── docs/images/                # Real rendered PNG screenshots from SysPulse.exe (EN & AR)
├── SysPulse/                   # Complete 100% Offline .NET 8 WPF Source Code
│   ├── Models/                 # Telemetry DTOs, Time Buckets & PersistedState schema
│   ├── Services/               # Win32, EventLog, Kernel ETW, NIC, CSV Audit, Game, Browser, L10n & Storage
│   ├── Assets/syspulse.ico     # Custom multi-res vector desktop icon
│   ├── MainWindow.xaml(.cs)    # Obsidian Bento RTL/LTR UI, Charts & Frozen Brush Cache
│   └── App.xaml(.cs)           # Single-instance mutex, UAC takeover & Windows System Tray
└── syspulse_dashboard.html     # Original HTML/Tailwind UI concept prototype
```

---

<div align="center">

**Copyright © 2026 [@AliElbakly](mailto:alialbaqly@gmail.com)** &nbsp;•&nbsp; `alialbaqly@gmail.com`  
*Licensed under the [MIT License](./LICENSE).*

</div>
