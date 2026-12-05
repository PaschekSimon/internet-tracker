# Taskbar monitor

`RouterTaskbarMonitor` is a Windows tray app that shows live router stats in a small two-line bar
next to the Windows 11 taskbar.

## Build

You need Windows with .NET Framework 4.x, which is preinstalled on Windows 10 and 11.
`build.bat` compiles `Program.cs` with the framework's own `csc.exe`, so you don't need Visual
Studio or the .NET SDK.

```powershell
.\build.bat
```

This produces `RouterTaskbarMonitor.exe`. The `.exe` is git-ignored.

## Use

1. Start `RouterTaskbarMonitor.exe`.
2. Right-click the tray icon, open **Settings…** and enter the router admin password.
   You can also change the router URL (default `http://192.168.0.1`) and the refresh interval
   (1–4 s, default 2 s) there.

The tray menu can:

- show or hide the bar
- choose what the **Top line** and **Bottom line** show
- **Move back to taskbar** after you dragged the bar away
- open **Settings…**, or **Quit**

### Metrics

| Metric | Shows |
| --- | --- |
| Download / Upload / Combined speed | Current throughput |
| RSRP / RSRQ / Combined signal | LTE signal quality |
| RSSI and band | Signal strength and serving band |
| Connected clients | Number of connected devices |
| Router uptime | Time since the mobile connection came up |
| WAN IP | Public IP address |
| Carrier aggregation | Whether CA is active, and which bands |

Defaults: combined speed on top, combined signal below.

## Configuration

Settings are saved to `%APPDATA%\RouterTaskbarMonitor\config.json`. The password is stored there
in plain text. If no config file exists yet, the password comes from the `ROUTER_PASSWORD`
environment variable.

## Code layout

Everything is in `Program.cs`:

| Class | Role |
| --- | --- |
| `AppConfig` | Loads and saves `config.json` |
| `RouterApiClient` | Logs in, keeps the session cookie, fetches metrics |
| `RouterMetrics` | Parsed router values and formatting |
| `TaskbarInfoForm` | The two-line bar |
| `SettingsForm` | Settings dialog |
| `TrayApplicationContext` | Tray icon, menu and the poll timer |

The router API it calls is described in the repository's [`CLAUDE.md`](../CLAUDE.md#router-api-zte-mf282--dreitube).
