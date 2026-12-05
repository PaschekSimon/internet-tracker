# Pause and resume

The user hides the bar to stop polling the router and shows it again to resume. Hiding drops the router session; showing polls right away.

## Sub-features

- `pause-click` left-click on the tray icon toggles the bar.
- `pause-menu` the `Show Bar` menu item toggles the bar and is checked while shown.
- `pause-quiet` no router requests while hidden.
- `pause-resume` showing again logs in fresh and polls immediately.

## How to get to it (user POV)

- Left-click the tray icon.
- Right-click the tray icon → `Show Bar`.

## Driving it with verify.ps1

Preconditions:

- Baseline state; computer-use loaded and access granted for the taskbar.

- **Hide by click.** Left-click the tray icon. `verify capture -Name pause-01` fails with `bar window not visible`. Hover the icon: tooltip reads `Router Monitor (Paused - Left-click to show)`.
- **Quiet.** Run `verify log`, wait 5 s, run it again. No count changes. `verify doctor` does not report a stall because `ShowTaskbarBar` is false in the config.
- **Show by menu.** Right-click → `Show Bar`. Wait 2 s. `verify log` has a new `login, True, True` row (session was reset); `verify capture -Name pause-02-resumed` shows live metrics.
- **Stored.** `config.json` `ShowTaskbarBar` is `false` after hiding and `true` after showing.

## Gotchas

- `doctor` reads `ShowTaskbarBar` from the config to decide whether silence is a stall; check the config if it disagrees with what you see.
- A click right after a hover can open the tooltip instead of toggling; take a screenshot to confirm the state before asserting.
