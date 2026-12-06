# SysPulse // PC Telemetry Matrix v2.6.0 (100% Offline)

Native Windows `.NET 8` WPF desktop telemetry program built with **zero NuGet dependencies** and **zero internet access** (both build-time and runtime), featuring full **Modern Standard Arabic (RTL) & English (LTR)** localization.

## Run (Single Unified Output)
Launch directly from:
```text
SysPulse-App\SysPulse.exe
```

Optional CLI flags:
- `--minimized` — Start silently in the Windows System Tray.
- `--self-test --out <path>` — Run a headless local telemetry verification report.

## Features
- **100% Offline & Local:** No HTTP clients, no CDNs, no external NuGet packages, no outbound network traffic.
- **Bilingual Arabic (RTL) & English (LTR):** Instant interface switching with zero BiDi/layout conflicts, plus a built-in Quick Guide (`شرح بسيط`).
- **Boot & Shutdown Lifecycle:** Reads Windows System Event Logs directly via built-in Win32 `wevtapi.dll`.
- **Active Session Uptime & Idle Time:** Live ticking uptime and Win32 `GetLastInputInfo` idle detection.
- **Last 5 Games Executed:** Auto-discovers installed Steam and Epic games locally, detects 55+ built-in PC games live, and lets you register custom `.exe` games.
- **Network Telemetry (Last 3 Sessions + 24h / 7d / Month Visual Charts):** Tracks local NIC Download/Upload totals, peak Mbps, hourly (24h) and daily (7d / 30d) stacked bar charts, and **Top Internet Apps, Games & Streaming** (`Google Chrome`, `Fortnite`, `Streaming`, `Steam`, `Discord`, etc.).
- **100% Kernel-Exact ETW Mode + Permanent CSV Audit Logs:** Uses built-in Windows `Microsoft-Windows-Kernel-Network` ETW (TCP + UDP, IPv4 + IPv6) when elevated (with one-click elevation & automatic standard-user fallback), and writes permanent Excel-ready logs (`internet_apps_audit.csv` & `internet_daily_report.csv`) to `%LocalAppData%\SysPulse\UsageLogs\` plus `NET_SURGE` high-usage alerts.
- **Last Active Browser:** Tracks Chrome, Edge, Brave, Firefox, Opera, Arc, Vivaldi, Zen, LibreWolf, and Floorp (RAM, PID, version, active window title, foreground/background state).
- **Extended Activity Log History (500 Events):** Persists up to 500 chronological events locally in `%LocalAppData%\SysPulse\telemetry.json` with category filter pills (`ALL`, `WINDOW`, `PROC`, `POWER`, `SYSTEM`) and instant search.
- **System Tray & Auto-Start:** Minimize-to-tray background tracking and optional Start-with-Windows toggle.

## Rebuild Offline (Unified `SysPulse-App` Folder)
```powershell
dotnet publish ".\SysPulse\SysPulse.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:RestoreConfigFile=".\SysPulse\NuGet.Config" -o ".\SysPulse-App"
```

## Copyright
Copyright © 2026 **@AliElbakly** (`alialbaqly@gmail.com`). All rights reserved.
