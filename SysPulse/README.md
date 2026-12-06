# SysPulse // PC Telemetry Matrix (100% Offline)

Native Windows `.NET 8` WPF desktop telemetry program built with **zero NuGet dependencies** and **zero internet access** (both build-time and runtime).

## Run
Launch directly from:
```
e:\Project X\SysPulse\bin\Release\net8.0-windows\SysPulse.exe
```

Optional CLI flags:
- `--minimized` — Start silently in the Windows System Tray.

## Features
- **100% Offline & Local:** No HTTP clients, no CDNs, no external NuGet packages, no outbound network traffic.
- **Boot & Shutdown Lifecycle:** Reads Windows System Event Logs directly via built-in Win32 `wevtapi.dll`.
- **Active Session Uptime & Idle Time:** Live ticking uptime and Win32 `GetLastInputInfo` idle detection.
- **Last 5 Games Executed:** Auto-discovers installed Steam and Epic games locally, detects 55+ built-in PC games live, and lets you register custom `.exe` games.
- **Network Telemetry (Last 3 Login Sessions):** Tracks local NIC Download/Upload totals and peak Mbps across reboots.
- **Last Active Browser:** Tracks Chrome, Edge, Brave, Firefox, Opera, Arc, Vivaldi, Zen, LibreWolf, and Floorp (RAM, PID, version, active window title, foreground/background state).
- **Extended Activity Log History (500 Events):** Persists up to 500 chronological events locally in `%LocalAppData%\SysPulse\telemetry.json` with category filter pills (`ALL`, `WINDOW`, `PROC`, `POWER`, `SYSTEM`) and instant search.
- **System Tray & Auto-Start:** Minimize-to-tray background tracking and optional Start-with-Windows toggle.

## Rebuild Offline
```powershell
dotnet build "e:\Project X\SysPulse\SysPulse.csproj" -c Release -p:RestoreConfigFile="e:\Project X\SysPulse\NuGet.Config"
```

## Copyright
Copyright © 2026 **@AliElbakly** (`alialbaqly@gmail.com`). All rights reserved.
