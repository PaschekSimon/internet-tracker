# Display line selection

The user picks which metric each of the bar's two lines shows from the tray menu; the choice is saved and the bar repaints immediately.

## Sub-features

- `lines-line1` changes Line 1 via `Line 1 Display`.
- `lines-line2` changes Line 2 via `Line 2 Display`.
- `lines-persist` writes the choice to `config.json` and marks it checked in the menu.

## How to get to it (user POV)

- Right-click the tray icon → `Line 1 Display` → a metric.
- Right-click the tray icon → `Line 2 Display` → a metric.

## Driving it with verify.ps1

Preconditions:

- Baseline state; computer-use loaded and access granted for the taskbar.

- **Before.** Run `verify capture -Name lines-01-before`. Baseline lines.
- **Line 1 → clients.** Right-click the tray icon (tooltip starts with `Router`), open `Line 1 Display`, choose the clients entry. Wait 2 s, `verify capture -Name lines-02-line1`. Line 1 reads `Clients: 4`.
- **Line 2 → uptime.** Same via `Line 2 Display`, the uptime entry. `verify capture -Name lines-03-line2`. Line 2 reads `Uptime: 01:02:05`.
- **Stored.** `Get-Content $env:APPDATA\RouterTaskbarMonitor\config.json` shows `Line1Metric` = 7 and `Line2Metric` = 8. Re-open the menu: the chosen entries are checked (screenshot via computer-use).

## Gotchas

- The icon may be hidden in the tray overflow (`^`); open it first.
- Expected strings for the other metrics with the fake values: `↓ 8.00 Mb/s`, `↑ 98 KB/s`, `RSRP: -95 dBm`, `RSRQ: -11.0 dB`, `B3 (-67 dBm)`, `WAN: 10.20.30.40`, `CA: Active`.
- The menu is a dark custom `ContextMenuStrip`; it closes if focus moves, so capture it in the same computer-use batch that opens it.
